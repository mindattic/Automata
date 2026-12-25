using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Automata.Contract;
using Automata.Core.Automation;
using Automata.Core.Automation.Model;
using Automata.Core.Automation.Storage;
using MindAttic.Components.Electron.Host;

namespace Automata.UiHost;

/// <summary>
/// The controller's panel, as the contract's state paths and events in place of the WPF panel's <c>window.ssPanel</c>
/// handlers. Steps go through <see cref="TaskConverter"/> and every other text through <see cref="MaskedText"/>, so
/// nothing a masked step types is sent.
/// </summary>
public sealed class PanelState(
    IElectronState state, IElectronEvents events, TaskConverter tasks, MaskedText masked,
    AutomataSettingsStore settingsStore, IServiceProvider services) : IPanelSink
{
    /// <summary>How many log lines a window that opens late can still read.</summary>
    public const int LogCapacity = 2000;

    private static readonly JsonSerializerOptions ContractJson = new(JsonSerializerDefaults.Web);

    private readonly Lock gate = new();
    private readonly string logId = Guid.NewGuid().ToString("N");
    private readonly Queue<string> lines = new();
    private long lastSequence;
    private IReadOnlyList<TaskCollection> collections = [];
    private string? demoCollectionId;
    private readonly Dictionary<string, StepRunState> steps = new(StringComparer.Ordinal);
    private bool running;
    private string? pausedStepId;
    private bool recordingActive;
    private readonly AsyncLocal<StrongBox<string?>?> scheduleError = new();

    /// <summary>The paths that have a value before the controller has said anything.</summary>
    public void PublishIdle()
    {
        lock (gate)
        {
            state.Set(AutomataStatePaths.Run, new RunState(false, null, new Dictionary<string, StepRunState>(), null));
            state.Set(AutomataStatePaths.Recording, new RecordingState(false, []));
        }
        state.Set(AutomataStatePaths.Target, new TargetState(false, null));
        state.Set(AutomataStatePaths.Flow, new FlowState(false, null));
    }

    /// <summary>Whether the engine has the target page, or why it can't have it.</summary>
    public void Target(bool attached, string? error = null) =>
        state.Set(AutomataStatePaths.Target, new TargetState(attached, error is null ? null : masked.Redact(error)));

    // ---- the log ----

    public Task Log(string line)
    {
        lock (gate)
        {
            // Redacted whole, since what is masked can hold a line break too.
            string[] stamped = $"[{DateTime.Now:HH:mm:ss}] {masked.Redact(line)}".ReplaceLineEndings("\n").Split('\n');
            foreach (var one in stamped)
            {
                lines.Enqueue(one);
                if (lines.Count > LogCapacity) lines.Dequeue();
            }
            events.Publish(AutomataEventNames.LogLines, new LogLines(logId, lastSequence + 1, stamped));
            lastSequence += stamped.Length;
        }
        return Task.CompletedTask;
    }

    /// <summary>The lines still held that are numbered above <paramref name="after"/>.</summary>
    public LogLines ReadLog(long after)
    {
        lock (gate)
        {
            var first = Math.Max(after, lastSequence - lines.Count) + 1;
            return first > lastSequence
                ? new LogLines(logId, lastSequence + 1, [])
                : new LogLines(logId, first, [.. lines.Skip((int)(first - (lastSequence - lines.Count) - 1))]);
        }
    }

    // ---- runs and recordings ----

    public Task RunState(bool running)
    {
        lock (gate)
        {
            if (running && !this.running) steps.Clear();
            this.running = running;
            if (!running) pausedStepId = null;
            PublishRun();
        }
        return Task.CompletedTask;
    }

    /// <summary>The caller holds <see cref="gate"/>. Every change that locks or frees the address bar is pushed, so
    /// the reason is read afresh with each.</summary>
    private void PublishRun() =>
        state.Set(AutomataStatePaths.Run, new RunState(
            running, pausedStepId, new Dictionary<string, StepRunState>(steps),
            services.GetRequiredService<AiRunService>().NavigationBlockReason));

    public async Task Event(string name, string? json = null)
    {
        switch (name)
        {
            case "onRecordingState":
                lock (gate)
                {
                    recordingActive = json == "true";
                    state.Set(AutomataStatePaths.Recording, new RecordingState(recordingActive, []));
                    PublishRun();
                }
                break;

            case "onStepEvent":
                var step = Read<StepPush>(json);
                lock (gate)
                {
                    steps[step.StepId] = new StepRunState(step.Status, step.Message is { } message ? masked.Redact(message) : null);
                    if (step.Status != StepRunStatus.Paused && pausedStepId == step.StepId) pausedStepId = null;
                    PublishRun();
                }
                break;

            case "onPaused":
                lock (gate)
                {
                    pausedStepId = Read<string>(json);
                    PublishRun();
                }
                break;

            case "onTaskStarted":
                events.Publish(AutomataEventNames.RunTaskStarted, Read<RunTaskStarted>(json));
                break;

            case "onDraftFailed":
                state.Set(AutomataStatePaths.Flow, new FlowState(false, null));
                break;

            default:
                await Result(name, json ?? "null");
                break;
        }
    }

    /// <summary>The LLM has started on a draft; the one before it stays up until it answers. The controller says only
    /// how a draft ended, so whoever asks for one calls this.</summary>
    public void Drafting() =>
        state.Update<FlowState>(AutomataStatePaths.Flow, flow => new FlowState(true, flow?.Draft));

    /// <summary>The draft was saved, so there is none any more; one being written goes on.</summary>
    public void DraftGone() =>
        state.Update<FlowState>(AutomataStatePaths.Flow, flow => new FlowState(flow?.Drafting ?? false, null));

    /// <summary>Why <paramref name="save"/> refused a schedule entry; null when it didn't. The controller says it only
    /// beside the schedule it pushes, and the schedule's state path has no place for it.</summary>
    public async Task<string?> ScheduleErrorOf(Func<Task> save)
    {
        var error = new StrongBox<string?>();
        scheduleError.Value = error;
        await save();
        return error.Value;
    }

    // ---- data ----

    public async Task Result(string name, string json)
    {
        switch (name)
        {
            case "onState":
                var tree = Read<TreePush>(json, AutomataJson.Options);
                var converted = tree.Collections.Select(c => tasks.ToContract(
                    new Collection { Id = c.Id, Name = c.Name, Description = c.Description, Settings = c.Settings }, c.Tasks)).ToList();
                lock (gate)
                {
                    demoCollectionId = tree.DemoCollectionId;
                    PublishCollections(converted);
                }
                break;

            case "onTaskChanged":
                var changed = tasks.ToContract(Read<TaskPush>(json, AutomataJson.Options).Task);
                if (!Splice(changed)) await services.GetRequiredService<AutomationController>().PushStateAsync();
                break;

            case "onRecordedSteps":
                var recorded = tasks.Flatten(Read<List<Step>>(json, AutomataJson.Options));
                lock (gate)
                    state.Set(AutomataStatePaths.Recording, new RecordingState(recordingActive, recordingActive ? recorded : []));
                break;

            case "onGapRecorded":
                var gap = Read<GapPush>(json, AutomataJson.Options);
                events.Publish(AutomataEventNames.RecordingGapRecorded,
                    new GapRecorded(gap.TaskId, gap.ParentStepId, gap.Index, tasks.FlattenAndHold(gap.Steps)));
                break;

            case "onHarvestPick":
                events.Publish(AutomataEventNames.HarvestPicked, Clean<HarvestPicked>(json));
                break;

            case "onFlowDraft":
                state.Set(AutomataStatePaths.Flow, new FlowState(false, Clean<FlowDraftView>(json)));
                break;

            case "onSchedule":
                state.Set(AutomataStatePaths.Schedule, Clean<ScheduleState>(json));
                if (scheduleError.Value is { } error) error.Value = Clean<SchedulePush>(json).Error;
                break;

            case "onRuns":
                state.Set(AutomataStatePaths.Runs, Clean<RunsState>(json));
                break;

            case "onDatasets":
                state.Set(AutomataStatePaths.Datasets, Clean<DatasetsState>(json));
                break;

            case "onDemoSurvey":
                state.Set(AutomataStatePaths.Demos, Clean<DemosState>(json));
                break;

            case "onSettings":
                PublishSettings(Clean<SettingsPush>(json));
                break;

            // onFeatureView is the answer to automata.task.feature, which TaskConverter.Feature writes: the text here
            // still holds what masked steps type. Nothing else has a place in the contract.
            default:
                break;
        }
    }

    /// <summary>Puts one task where it already is in the tree; false when it isn't there, so the tree is needed whole.</summary>
    private bool Splice(AutomationTask changed)
    {
        lock (gate)
        {
            if (collections.FirstOrDefault(c => c.Id == changed.CollectionId) is not { } home
                || home.Tasks.All(t => t.Id != changed.Id)) return false;
            PublishCollections([.. collections.Select(c => c != home
                ? c
                : c with { Tasks = [.. c.Tasks.Select(t => t.Id == changed.Id ? changed : t)] })]);
            return true;
        }
    }

    private void PublishCollections(IReadOnlyList<TaskCollection> next)
    {
        collections = next;
        state.Set(AutomataStatePaths.Collections, new CollectionsState(next, demoCollectionId));
    }

    /// <summary>The controller's settings, with the sidebar's place, which it leaves to whoever has the window.</summary>
    private void PublishSettings(SettingsPush push)
    {
        var saved = settingsStore.Load();
        state.Set(AutomataStatePaths.Settings, new SettingsState(
            push.Provider, push.AnyConfigured, push.Theme, push.BorderRadius, push.EngineFloor,
            double.IsFinite(saved.SidebarWidth) ? saved.SidebarWidth : new AutomataSettings().SidebarWidth,
            push.PanelDetached,
            new SidebarWindowBounds(
                Pixels(saved.PanelWindowWidth), Pixels(saved.PanelWindowHeight),
                saved.PanelWindowLeft is { } left ? Pixels(left) : null,
                saved.PanelWindowTop is { } top ? Pixels(top) : null),
            push.EngineDefaults));
    }

    private static long Pixels(double value) => (long)Math.Round(value);

    private static T Read<T>(string? json, JsonSerializerOptions? options = null) =>
        JsonSerializer.Deserialize<T>(json ?? "null", options ?? ContractJson)
        ?? throw new JsonException($"The panel was sent no {typeof(T).Name}.");

    /// <summary>What the controller sent, already in the contract's shape, with masked text taken out.</summary>
    private T Clean<T>(string json) =>
        masked.Redact(JsonNode.Parse(json)).Deserialize<T>(ContractJson)
        ?? throw new JsonException($"The panel was sent no {typeof(T).Name}.");

    // What the controller sends where it isn't the contract's own shape.
    private sealed record TreePush(List<CollectionPush> Collections, string? DemoCollectionId);
    private sealed record CollectionPush(string Id, string Name, string Description, List<TaskDefinition> Tasks, EngineSettingsOverride? Settings = null);
    private sealed record TaskPush(TaskDefinition Task);
    private sealed record GapPush(string TaskId, string? ParentStepId, int Index, List<Step> Steps);
    private sealed record StepPush(string StepId, StepRunStatus Status, string? Message = null);
    private sealed record SchedulePush(string? Error = null);
    private sealed record SettingsPush(
        string Provider, bool AnyConfigured, AutomataTheme Theme, long BorderRadius, bool PanelDetached,
        EngineFloor EngineFloor, EngineSettings? EngineDefaults = null);
}
