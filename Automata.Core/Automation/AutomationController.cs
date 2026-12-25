using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Automata.Core.Automation.Logging;
using Automata.Core.Automation.Model;
using Automata.Core.Automation.Demos;
using Automata.Core.Automation.Execution;
using Automata.Core.Automation.Flow;
using Automata.Core.Automation.Replay;
using Automata.Core.Automation.Scheduling;
using Automata.Core.Automation.Settings;
using Automata.Core.Automation.Storage;
using Automata.Core.Operator;
using AutoWebNav;

namespace Automata.Core.Automation;

/// <summary>
/// Everything the sidebar's collection/task/step UI can ask for: store CRUD, recording,
/// replay (run / dry run / validate), pause-continue, and zip/JSON import/export. Knows
/// nothing about the app showing the panel: that app supplies an <see cref="AutomationHost"/>.
/// </summary>
public sealed class AutomationController
{
    private readonly CollectionStore store;
    private readonly ArchiveService archive;
    private readonly WorkflowEngine engine;
    private readonly AutomataSettingsStore settingsStore;
    private readonly DatasetStore datasets;
    private readonly RunStore runs;
    private readonly ScheduleStore schedule;
    private readonly ParkedRunStore parkedRuns;
    private readonly DemoSeeder demos;
    private readonly IClock clock;
    private readonly IReadOnlyList<IToolCallingLlm> providers;

    /// <summary>
    /// The run a collection is currently working through, so its tasks land under ONE run record
    /// rather than one each. Null when a single task is being run on its own.
    /// </summary>
    private RunManifest? currentRun;
    private readonly FlowAuthoringService authoring;

    /// <summary>
    /// The last drafted feature, held so Insert saves what the user actually reviewed rather than
    /// asking the model again and getting something subtly different.
    /// </summary>
    private FlowDraft? pendingDraft;
    private readonly Func<IBrowserSurface?> targetSurface;
    private readonly IPanelSink panel;
    private readonly IFilePicker files;
    private readonly IShellActions shell;
    private readonly Func<string, RecorderEvent?> parseRecorderEvent;
    private readonly LegacyImportReport? startupImport;
    private readonly MaskedText masked;

    /// <summary>A step failed, or a run passed or failed. Raised as it happens.</summary>
    public event Action<RunMoment>? MomentReached;

    private bool recording;
    /// <summary>Guarded by <see cref="recordedGate"/>: a host without a UI thread hands recorder messages over while
    /// a preview or a Stop is reading what came before.</summary>
    private readonly List<RecorderEvent> recorded = [];
    private readonly Lock recordedGate = new();

    /// <summary>Far more than a person records. A page can post as many events as it likes.</summary>
    private const int MaxRecordedEvents = 10_000;

    /// <summary>1 while a harvest pick is awaited. The page says when it was made, so one nobody asked for is not
    /// believed.</summary>
    private int pickAwaited;

    /// <summary>1 while a run waits at a pause for Continue. A Continue nobody waits for would be kept, and let the
    /// run through its next pause.</summary>
    private int pauseAwaited;
    private CancellationTokenSource? replayCts;
    private ReplayControl? replayControl;
    private bool runActive;

    /// <summary>True while a recording or a run is active — a manual navigation (address bar
    /// Back/Forward/Reload/typed URL) during either would be captured as a stray step or race a
    /// step in flight, so a host should gate its own navigation UI on this.</summary>
    public bool IsBusy => recording || runActive;

    /// <summary>A draft is waiting to be inserted or edited.</summary>
    public bool HasDraft => pendingDraft != null;

    /// <summary>Set by Cancel while a collection run is in progress — checked between tasks so
    /// Cancel stops the whole collection, not just whichever task happens to be running.</summary>
    private bool collectionCancelRequested;

    /// <summary>Set while a "record at this gap" run is armed and waiting for Stop — where the
    /// captured step(s) should be spliced once recording stops, and whether the underlying run is
    /// still genuinely suspended (mid-tree, parked on <see cref="ReplayControl.WaitAsync"/> and
    /// resumable via Continue) versus already finished (the gap was the last slot — RunCompleted
    /// already fired, so nothing is left running to resume or cancel).</summary>
    private (string TaskId, string? ParentStepId, int Index, bool RunStillSuspended)? pendingGapInsert;

    private readonly record struct GapTarget(string? ParentStepId, int Index, string? PauseBeforeStepId);

    public AutomationController(
        CollectionStore store,
        ArchiveService archive,
        WorkflowEngine engine,
        AutomataSettingsStore settingsStore,
        DatasetStore datasets,
        RunStore runs,
        ScheduleStore schedule,
        ParkedRunStore parkedRuns,
        DemoSeeder demos,
        IClock clock,
        FlowAuthoringService authoring,
        IReadOnlyList<IToolCallingLlm> providers,
        AutomationHost host,
        MaskedText? masked = null)
    {
        this.masked = masked ?? new MaskedText();
        this.store = store;
        this.archive = archive;
        this.engine = engine;
        this.settingsStore = settingsStore;
        this.datasets = datasets;
        this.runs = runs;
        this.schedule = schedule;
        this.parkedRuns = parkedRuns;
        this.demos = demos;
        this.clock = clock;
        this.authoring = authoring;
        this.providers = providers;
        targetSurface = host.TargetSurface;
        panel = host.Panel;
        files = host.Files;
        shell = host.Shell;
        parseRecorderEvent = host.ParseRecorderEvent;
        startupImport = host.StartupImport;
    }

    // ---- panel message dispatch ----------------------------------------------------------------

    /// <summary>Handle one sidebar message. Returns false for actions this controller doesn't own.</summary>
    public async Task<bool> TryHandlePanelMessageAsync(string action, JsonNode msg)
    {
        switch (action)
        {
            case "getState":
                // First load seeds the generated examples, so a new user has something that works
                // to run and read before building anything. It is a no-op on every later launch,
                // and it never overwrites an example somebody has edited.
                await SeedDemosOnceAsync();
                await PushStateAsync();
                return true;

            case "surveyDemos":
                await PushDemoSurveyAsync();
                return true;

            case "pickHarvest":
                await ArmHarvestPickAsync(Str(msg, "mode") ?? "row", Str(msg, "itemSelector") ?? "");
                return true;

            case "cancelHarvestPick":
            {
                pickAwaited = 0;
                var surface = targetSurface();
                if (surface != null)
                    await TryEvalAsync(surface, "window.__automataRecorder && window.__automataRecorder.cancelPick()");
                return true;
            }

            case "regenerateDemos":
            {
                var report = demos.Regenerate();
                await panel.Log(SummariseDemoRegeneration(report));
                await PushStateAsync();
                await PushDemoSurveyAsync();
                return true;
            }

            case "createCollection":
                store.CreateCollection(Str(msg, "name") ?? "New collection");
                await PushStateAsync();
                return true;

            case "renameCollection":
            {
                var collection = store.GetCollection(Str(msg, "id") ?? "");
                if (collection != null)
                {
                    collection.Name = Str(msg, "name") ?? collection.Name;
                    store.SaveCollection(collection);
                }
                await PushStateAsync();
                return true;
            }

            case "deleteCollection":
                store.DeleteCollection(Str(msg, "id") ?? "");
                await PushStateAsync();
                return true;

            case "saveCollectionSettings":
            {
                var scopedId = Str(msg, "id") ?? "";
                var scoped = store.GetCollection(scopedId);
                if (scoped == null)
                {
                    await panel.Log($"⚠ Collection '{scopedId}' not found.");
                    return true;
                }
                scoped.Settings = AutomationControllerRules.ParseOverride(msg["settings"]);
                store.SaveCollection(scoped);
                await PushStateAsync();
                return true;
            }

            case "duplicateCollection":
                store.DuplicateCollection(Str(msg, "id") ?? "");
                await PushStateAsync();
                return true;

            case "createTask":
            {
                var task = new TaskDefinition
                {
                    CollectionId = Str(msg, "collectionId") ?? "",
                    Name = Str(msg, "name") ?? "New task",
                };
                store.SaveTask(task);
                await PushStateAsync();
                return true;
            }

            case "saveTask":
            {
                var taskNode = msg["task"];
                var task = taskNode == null
                    ? null
                    : JsonSerializer.Deserialize<TaskDefinition>(taskNode.ToJsonString(), AutomataJson.Options);
                if (task == null)
                {
                    // Nothing was saved, so nothing is known to have changed — re-send the truth
                    // rather than echo a task that may not be what is on disk.
                    await PushStateAsync();
                    return true;
                }
                store.SaveTask(task);
                await PushTaskAsync(task);
                return true;
            }

            case "renameTask":
            {
                var task = store.GetTask(Str(msg, "id") ?? "");
                if (task == null)
                {
                    await PushStateAsync();
                    return true;
                }
                task.Name = Str(msg, "name") ?? task.Name;
                store.SaveTask(task);
                await PushTaskAsync(task);
                return true;
            }

            case "deleteTask":
                store.DeleteTask(Str(msg, "id") ?? "");
                await PushStateAsync();
                return true;

            case "moveTask":
                try { store.MoveTask(Str(msg, "taskId") ?? "", Str(msg, "toCollectionId") ?? ""); }
                catch (InvalidOperationException ex) { await panel.Log($"⚠ Move failed: {ex.Message}"); }
                await PushStateAsync();
                return true;

            case "duplicateTask":
                try { store.DuplicateTask(Str(msg, "id") ?? ""); }
                catch (InvalidOperationException ex) { await panel.Log($"⚠ Duplicate failed: {ex.Message}"); }
                await PushStateAsync();
                return true;

            case "record":
                await StartRecordingAsync();
                return true;

            case "stopRecord":
                await StopRecordingAsync(msg);
                return true;

            case "runTask":
                _ = RunReplayAsync(Str(msg, "taskId") ?? "", msg["allowRepair"]?.GetValue<bool>() ?? false);
                return true;

            case "runCollection":
                _ = RunCollectionAsync(Str(msg, "collectionId") ?? "", msg["allowRepair"]?.GetValue<bool>() ?? false);
                return true;

            case "recordAtGap":
                _ = RecordAtGapAsync(msg);
                return true;

            case "draftFlow":
                _ = DraftFlowAsync(Str(msg, "description") ?? "");
                return true;

            case "compileFlow":
                await CompileFlowAsync(Str(msg, "featureText") ?? "");
                return true;

            case "insertFlow":
                await InsertDraftAsync();
                return true;

            case "getFeature":
                await PushFeatureAsync(Str(msg, "taskId") ?? "");
                return true;

            case "getRuns":
                await PushRunsAsync();
                return true;

            case "openRuns":
            {
                // Run history lives in the database; what is still a folder is the plain-text run
                // logs, one file per run.
                var logs = RunLogWriter.DefaultRoot;
                Directory.CreateDirectory(logs);
                shell.OpenFolder(logs);
                await panel.Log($"Opened {logs}");
                return true;
            }

            case "getSchedule":
                await PushScheduleAsync();
                return true;

            case "saveScheduleEntry":
                await SaveScheduleEntryAsync(msg);
                return true;

            case "deleteScheduleEntry":
            {
                var entryId = Str(msg, "id") ?? "";
                var doomed = schedule.Get(entryId);
                if (doomed == null)
                {
                    await panel.Log($"⚠ No schedule entry '{entryId}' to remove.");
                }
                else
                {
                    // Anything waiting on this entry would wait forever, so say so rather than
                    // leaving a chain silently broken.
                    var orphaned = schedule.Load()
                        .Where(e => e.Triggers.Any(t => t.AfterEntryId == entryId))
                        .Select(e => e.Name)
                        .ToList();
                    schedule.Remove(entryId);
                    await panel.Log($"Removed schedule '{doomed.Name}'.");
                    if (orphaned.Count > 0)
                        await panel.Log(
                            $"⚠ {string.Join(", ", orphaned)} waited for it and will no longer be started by anything.");
                }
                await PushScheduleAsync();
                return true;
            }

            case "getDatasets":
                await PushDatasetsAsync();
                return true;

            case "importDataset":
                await ImportDatasetAsync();
                return true;

            case "exportDataset":
                await ExportDatasetAsync(Str(msg, "name") ?? "");
                return true;

            case "getSettings":
                await PushSettingsAsync();
                return true;

            // LAMP (AUT-T27): provider, keys, theme, border radius and the global engine defaults are edited in
            // MindAttic.Vault.Desktop; the cog opens it at Automata's tab. Saves there reach the panel live
            // (AutomataSettingsStore.Watch -> PushSettingsAsync).
            case "openVault":
                if (!shell.OpenVault(Str(msg, "setting")))
                    await panel.Log($"⚠ MindAttic Vault isn't installed — edit {settingsStore.Vault.FilePath} instead.");
                return true;

            case "continueRun":
                // Not while recording at a gap: the next step would be performed, and recorded.
                if (!recording && Interlocked.Exchange(ref pauseAwaited, 0) == 1) replayControl?.Continue();
                return true;

            case "cancelRun":
                replayCts?.Cancel();
                collectionCancelRequested = true;
                // Only tear down recording when it's the gap-recording session tied to THIS run —
                // an ordinary whole-task recording (started via the ● Record button, no run behind
                // it) must survive a Cancel meant for an unrelated AI run or replay.
                if (recording && pendingGapInsert != null) _ = CancelGapRecordingAsync();
                return true;

            case "export":
                await ExportAsync(msg);
                return true;

            case "import":
                await ImportAsync();
                return true;

            case "exportWorkspace":
                await ExportWorkspaceAsync();
                return true;

            case "importWorkspace":
                await ImportAsync(workspace: true);
                return true;

            case "openDataFolder":
            {
                // Everything lives in one database file; show it selected in its folder rather than
                // a folder of files nobody should hand-edit any more.
                var dbPath = store.Database.DatabasePath;
                Directory.CreateDirectory(store.Database.DataDirectory);
                if (File.Exists(dbPath)) shell.RevealFile(dbPath);
                else shell.OpenFolder(store.Database.DataDirectory);
                await panel.Log($"Opened {store.Database.DataDirectory}");
                return true;
            }

            default:
                return false;
        }
    }

    // ---- recording -----------------------------------------------------------------------------

    /// <summary>False when it wasn't added: the recording is over, or is full.</summary>
    private bool AddRecorded(RecorderEvent evt)
    {
        lock (recordedGate)
        {
            if (!recording || recorded.Count >= MaxRecordedEvents) return false;
            recorded.Add(evt);
            return true;
        }
    }

    private void ClearRecorded()
    {
        lock (recordedGate) recorded.Clear();
    }

    private List<Step> RecordedSteps()
    {
        lock (recordedGate) return RecordingBuilder.Build(recorded).Select(AutomationControllerRules.ToAutomataStep).ToList();
    }

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private async Task StartRecordingAsync()
    {
        // The panel's button is disabled by then, but a second press can be on its way.
        if (recording || runActive)
        {
            await panel.Log(recording
                ? "⚠ Already recording — press Stop first."
                : "⚠ A run is in progress — wait for it to finish or cancel it first.");
            return;
        }
        var surface = targetSurface();
        if (surface == null)
        {
            await panel.Log("⚠ Target browser isn't ready yet — can't record.");
            return;
        }
        await ArmRecordingCoreAsync(surface, "● Recording — perform the actions to capture, then press Stop.", seedNavigate: true);
    }

    /// <summary>Arms the JS recorder on the given pane. Shared by whole-task recording and
    /// record-at-gap (called once a bounded run has parked at the insertion point).</summary>
    private async Task ArmRecordingCoreAsync(IBrowserSurface surface, string note, bool seedNavigate)
    {
        ClearRecorded();
        recording = true;
        // Whole-task recording starts a brand-new task, so it seeds where the user is starting
        // from, or replaying it later would begin on the wrong page. Record-at-gap has no such
        // need — the preceding bounded replay already left the pane on the right page, and a
        // seeded Navigate step here would splice in as a bogus mid-task step.
        if (seedNavigate && !string.IsNullOrEmpty(surface.CurrentUrl) && surface.CurrentUrl != "about:blank")
            AddRecorded(new RecorderEvent { Kind = "navigate", Url = surface.CurrentUrl, Ts = NowMs() });

        try
        {
            await surface.EvalAsync("window.__automataRecorder && window.__automataRecorder.enable()", CancellationToken.None);
        }
        catch
        {
            // Nothing is recorded, so the panel must not be told, nor the next Record refused.
            recording = false;
            ClearRecorded();
            throw;
        }
        await panel.Event("onRecordingState", "true");
        await PushRecordedPreviewAsync();
        await panel.Log(note);
    }

    private async Task ArmRecordingForInsertAsync(string taskId, string? parentStepId, int index, bool runStillSuspended)
    {
        var surface = targetSurface();
        if (surface == null)
        {
            await panel.Log("⚠ Target browser isn't ready yet — can't record.");
            return;
        }
        await ArmRecordingCoreAsync(surface, "● Recording at the insertion point — perform the action(s), then press Stop.", seedNavigate: false);
        pendingGapInsert = (taskId, parentStepId, index, runStillSuspended);
    }

    private async Task CancelGapRecordingAsync()
    {
        recording = false;
        var wasRunStillSuspended = pendingGapInsert?.RunStillSuspended ?? false;
        pendingGapInsert = null;

        if (!wasRunStillSuspended)
        {
            // End-of-tree/append: RunEngineAsync already returned (RunCompleted was its terminal
            // event), so nothing else is left to clear the guard/running state — do it here.
            runActive = false;
            await panel.RunState(false);
        }
        // Mid-tree: the caller (cancelRun) already cancelled replayCts, which unblocks the still-
        // suspended RunEngineAsync — its own tail finalizes runActive/running once it resumes.

        var surface = targetSurface();
        if (surface != null)
            await TryEvalAsync(surface, "window.__automataRecorder && window.__automataRecorder.disable()");
        ClearRecorded();
        await panel.Event("onRecordingState", "false");
    }

    private async Task StopRecordingAsync(JsonNode msg)
    {
        // A second Stop while the first is saving would save the steps again.
        if (!recording)
        {
            await panel.Log("⚠ Nothing is being recorded.");
            return;
        }
        recording = false;
        var surface = targetSurface();
        if (surface != null)
            await TryEvalAsync(surface, "window.__automataRecorder && window.__automataRecorder.disable()");

        var steps = RecordedSteps();
        var runConcluded = true;

        if (pendingGapInsert is { } gap)
        {
            pendingGapInsert = null;
            if (steps.Count == 0)
                await panel.Log("Recording stopped — nothing was captured; nothing inserted.");
            else
                await PushGapRecordedAsync(gap.TaskId, gap.ParentStepId, gap.Index, steps);

            if (gap.RunStillSuspended)
            {
                // Mid-tree: the underlying replay run is still genuinely parked on its pause gate
                // (see ReplayControl.WaitAsync) — leave it there. Continue lets the user keep
                // playing the rest of the (now-updated) task from here, exactly like a persisted
                // PauseForUser step; Cancel aborts it. Nothing to finalize here — running/
                // pausedStepId must stay as they are until the user picks one of those, and
                // RunEngineAsync's own tail concludes things once it resumes.
                runConcluded = false;
            }
            else
            {
                // End-of-tree/append: RunCompleted already fired and RunEngineAsync already
                // returned, so this is the only code left to finalize the guard/running state.
                runActive = false;
            }
        }
        else
        {
            var appendTaskId = Str(msg, "taskId");
            if (steps.Count == 0)
            {
                await panel.Log("Recording stopped — nothing was captured.");
            }
            else if (appendTaskId != null && store.GetTask(appendTaskId) is { } existing)
            {
                existing.Steps.AddRange(steps);
                store.SaveTask(existing);
                await panel.Log($"Recording stopped — {steps.Count} step(s) appended to '{existing.Name}'.");
            }
            else
            {
                var collectionId = Str(msg, "collectionId") ?? "";
                var task = new TaskDefinition
                {
                    CollectionId = collectionId,
                    Name = Str(msg, "name") ?? "Recorded task",
                    Steps = steps,
                };
                store.SaveTask(task);
                await panel.Log($"Recording stopped — saved '{task.Name}' with {steps.Count} step(s). Refine it in the editor.");
            }
        }

        ClearRecorded();
        await panel.Event("onRecordingState", "false");
        // A gap-recording session kept "running" true (see RunEngineAsync) so Cancel stayed
        // available throughout — reset it now that the session is actually over. Idempotent (and
        // a no-op) for an ordinary whole-task recording, which never touched running state. Skipped
        // for a still-suspended mid-tree gap recording — the run legitimately isn't over yet.
        if (runConcluded)
            await panel.RunState(false);
        await PushRecordedPreviewAsync();
        await PushStateAsync();
    }

    /// <summary>Raw recorder message from the target pane (already filtered by source tag).</summary>
    public async Task HandleRecorderMessageAsync(JsonNode msg)
    {
        // A pick is not a recording. It arrives on the same channel because it is the same injected
        // script, but it happens while nothing is being recorded — so it is answered before the
        // recording guard below, not after it.
        if (msg["kind"]?.GetValue<string>() == "pick")
        {
            if (Interlocked.Exchange(ref pickAwaited, 0) == 0) return;
            // Arming a pick arms EVERY document on the page — the top one and every frame at any
            // depth — because the user points at a thing on screen and has no reason to know which
            // document drew it. Only the document that got the click disarms itself, so without
            // this the rest stay one-shot armed: the next ordinary click inside a frame is
            // swallowed (a pick consumes its click on purpose) and posted as a pick nothing is
            // waiting for, so it vanishes with no explanation. One pick, one answer, everybody
            // stands down.
            if (targetSurface() is { } pane)
                await TryEvalAsync(pane, "window.__automataRecorder && window.__automataRecorder.cancelPick()");
            await panel.Result("onHarvestPick", msg.ToJsonString());
            return;
        }

        if (!recording) return;
        try
        {
            var evt = parseRecorderEvent(msg.ToJsonString());
            if (evt == null) return;
            if (!AddRecorded(evt)) return;
            await PushRecordedPreviewAsync();
        }
        catch (Exception ex)
        {
            await panel.Log($"⚠ Recorder event dropped: {ex.Message}");
        }
    }

    /// <summary>Host-side navigation capture: more reliable than page-side unload hooks, and the
    /// fresh document's recorder starts dormant — re-arm it while a recording is live.</summary>
    public async Task OnTargetNavigationCompletedAsync(string url)
    {
        if (!recording) return;
        AddRecorded(new RecorderEvent { Kind = "navigate", Url = url, Ts = NowMs() });
        var surface = targetSurface();
        if (surface != null)
            await surface.EvalAsync("window.__automataRecorder && window.__automataRecorder.enable()", CancellationToken.None);
        await PushRecordedPreviewAsync();
    }

    // ---- replay --------------------------------------------------------------------------------

    private Task<bool> RunReplayAsync(string taskId, bool allowRepair = false) =>
        RunEngineAsync(taskId, allowRepair, gap: null);

    /// <summary>Runs every task in a collection, in <see cref="Collection.TaskOrder"/> sequence,
    /// continuing to the remaining tasks even if one fails — tasks in a collection are usually
    /// independent, so one failing shouldn't block the others. Reports a final pass/fail summary.
    /// Cancel (see <c>collectionCancelRequested</c>) stops the whole collection, not just whichever
    /// task happens to be running.
    /// <para>
    /// The order is the point where tasks are wired together: what each one declares as an output
    /// is kept and offered to the tasks after it, through the same <see cref="TaskPipeline"/> the
    /// headless runner uses. A pipeline that behaved differently in the window from how it behaves
    /// at 3am would be worse than no pipeline at all.
    /// </para></summary>
    private async Task RunCollectionAsync(string collectionId, bool allowRepair)
    {
        var collection = store.GetCollection(collectionId);
        if (collection == null)
        {
            await panel.Log($"⚠ Collection '{collectionId}' not found.");
            return;
        }
        if (runActive)
        {
            await panel.Log("⚠ A run is already in progress — wait for it to finish or cancel it first.");
            return;
        }
        runActive = true;
        collectionCancelRequested = false;
        await panel.RunState(true);

        try
        {
            currentRun = runs.CreateRun(RunTargetKind.Collection, collection.Id, collection.Name);
            var tasks = store.LoadTasks(collectionId);
            // Collection-scope policy: whether one task failing ends the collection. The floor is
            // true (keep going), which is what this loop has always done.
            var policy = EngineSettingsResolver.Resolve(settingsStore.Load(), collection.Settings);
            var carried = new TaskPipeline.Carried();
            var passed = 0;
            foreach (var task in tasks)
            {
                if (collectionCancelRequested) break;
                await panel.Event("onTaskStarted", JsonSerializer.Serialize(new { taskId = task.Id, collectionId }, AutomataJson.Options));
                if (await RunEngineAsync(task.Id, allowRepair, gap: null, ownsLifecycle: false, carried: carried))
                {
                    passed++;
                }
                else if (!policy.ContinueOnTaskError)
                {
                    await panel.Log($"⏹ Stopping '{collection.Name}' after '{task.Name}' failed — continue-on-task-error is off for this collection.");
                    break;
                }
            }

            var collectionSummary = $"{passed}/{tasks.Count} task(s) passed.";
            await panel.Log($"▶ Collection '{collection.Name}': {collectionSummary}");
            runs.CompleteRun(currentRun.RunId, passed == tasks.Count, collectionSummary);
        }
        catch (Exception ex)
        {
            // Fire-and-forget caller: without this the failure vanished and runActive stayed true,
            // refusing every later run until the app was restarted.
            await panel.Log($"⚠ Collection '{collection.Name}' stopped unexpectedly — {masked.Redact(ex.Message)}");
            if (currentRun != null) runs.CompleteRun(currentRun.RunId, false, masked.Redact($"Stopped unexpectedly: {ex.Message}"));
        }
        finally
        {
            currentRun = null;
            runActive = false;
        }
        await panel.RunState(false);
        await PushRunsAsync();
    }

    /// <summary>Runs the task up to (and pausing before) the step occupying an insert-zone gap —
    /// or, when the gap is the last slot in the whole tree, to completion — then arms recording
    /// so the next physical action(s) become the new step(s) at that gap.</summary>
    private async Task RecordAtGapAsync(JsonNode msg)
    {
        var taskId = Str(msg, "taskId") ?? "";
        var parentStepId = Str(msg, "parentStepId");
        var index = msg["index"]?.GetValue<int>() ?? 0;
        var nextStepId = Str(msg, "nextStepId");
        await RunEngineAsync(taskId, allowRepair: false, gap: new GapTarget(parentStepId, index, nextStepId));
    }

    /// <param name="carried">
    /// What earlier tasks in this collection published. Null for a task run on its own — which is
    /// exactly what a wired task falling back to its defaults is FOR: the wiring is how a
    /// collection feeds it, never a requirement it cannot be run without.
    /// </param>
    private async Task<bool> RunEngineAsync(
        string taskId, bool allowRepair, GapTarget? gap, bool ownsLifecycle = true,
        TaskPipeline.Carried? carried = null)
    {
        var surface = targetSurface();
        if (surface == null)
        {
            await panel.Log("⚠ Target browser isn't ready yet.");
            return false;
        }
        var task = store.GetTask(taskId);
        if (task == null)
        {
            await panel.Log($"⚠ Task '{taskId}' not found.");
            return false;
        }
        if (ownsLifecycle && runActive)
        {
            await panel.Log("⚠ A run is already in progress — wait for it to finish or cancel it first.");
            return false;
        }
        if (ownsLifecycle) runActive = true;

        replayCts = new CancellationTokenSource();
        replayControl = new ReplayControl();
        pauseAwaited = 0;

        // Resolve the scope chain once per run and hand the engine a per-step lookup, so a
        // timeout, retry policy or self-heal flag set on the collection, the task or one
        // individual step all reach the engine through the same path.
        var globalSettings = settingsStore.Load();
        var collectionSettings = store.GetCollection(task.CollectionId)?.Settings;
        var (taskInputs, inputNotes) = TaskPipeline.Resolve(task, carried ?? new TaskPipeline.Carried(), null);
        masked.Learn(task, taskInputs);
        var options = new ReplayOptions
        {
            Control = replayControl,
            Inputs = taskInputs,
            Masked = masked,
            AllowLlmRepair = allowRepair,
            PauseBeforeStepId = gap?.PauseBeforeStepId,
            // Parking exists to give the browser back during a long wait. This window
            // has exactly one browser pane, and it is not pooled — releasing it would free nothing
            // and would make a run the user is watching disappear from under them. So a long wait
            // here holds the pane and says so; the headless runner is what parks and resumes.
            AllowParking = false,
            ResolveForStep = step =>
            {
                var resolved = EngineSettingsResolver.Resolve(
                    globalSettings, collectionSettings, task.Settings, step.Settings);
                // The sidebar's "allow LLM repair" checkbox is a per-run opt-in that can only
                // turn repair ON. Leaving it unchecked does not disable repair for a scope that
                // deliberately enabled it.
                return allowRepair ? resolved with { AllowLlmRepair = true } : resolved;
            },
        };
        var runLog = new RunLogWriter(task.Name, masked: masked);
        // A collection run already opened a record; a lone task opens its own and closes it below.
        var ownsRun = currentRun == null;
        var run = currentRun ?? runs.CreateRun(RunTargetKind.Task, task.CollectionId, task.Name);
        var outputs = new Dictionary<string, Dictionary<string, string>>();
        // Only this task's own steps. A runTask step's callee is loaded by the engine, which saves
        // its repairs itself — crediting them here would rewrite this task's file for a heal that
        // happened in another one, and announce it as this task's.
        var ownSteps = Step.Flatten(task.Steps).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var targetsBefore = CollectionStore.SnapshotTargets(task);
        var healed = false;
        var success = false;
        // Started or paused and not completed yet, outermost first.
        var openSteps = new List<string>();

        if (ownsLifecycle) await panel.RunState(true);
        await panel.Log($"▶ Run '{task.Name}' — log: {runLog.FilePath}");
        foreach (var note in inputNotes) await panel.Log($"  {note}");
        try
        {
            await foreach (var evt in engine.RunAsync(task, options, surface, replayCts.Token))
            {
                var line = masked.Redact(FormatStepEvent(evt));
                runLog.WriteLine(line);
                runs.AppendEvent(run.RunId, task.Id, new { kind = evt.GetType().Name, detail = line });
                await panel.Log(line);
                switch (evt)
                {
                    case StepEvent.StepStarted s:
                        openSteps.Remove(s.StepId);
                        openSteps.Add(s.StepId);
                        await PushStepStatusAsync(s.StepId, "running", null);
                        break;
                    case StepEvent.StepCompleted c:
                        openSteps.Remove(c.StepId);
                        if (c.Status == StepStatus.Healed && ownSteps.Contains(c.StepId)) healed = true;
                        if (c.Status == StepStatus.Failed)
                            MomentReached?.Invoke(new RunMoment("step-failed",
                                new Dictionary<string, string?> { ["task"] = task.Name, ["step"] = c.StepId, ["message"] = c.Message }));
                        // Where an extracted value finally lands durably, rather than scrolling
                        // out of the log.
                        if (c.ExtractedText != null)
                            outputs[c.StepId] = new Dictionary<string, string> { ["text"] = c.ExtractedText };
                        await PushStepStatusAsync(c.StepId, c.Status.ToString().ToLowerInvariant(), c.Message);
                        break;
                    case StepEvent.StepPaused p:
                        openSteps.Add(p.StepId);
                        pauseAwaited = 1;
                        await PushStepStatusAsync(p.StepId, "paused", null);
                        await panel.Event("onPaused", JsonSerializer.Serialize(p.StepId));
                        if (gap is { PauseBeforeStepId: not null } g && p.StepId == g.PauseBeforeStepId)
                            await ArmRecordingForInsertAsync(task.Id, g.ParentStepId, g.Index, runStillSuspended: true);
                        break;
                    case StepEvent.TaskPublished handed:
                        carried?.Record(handed.TaskId, handed.Values, handed.Masked);
                        break;
                    case StepEvent.RunCompleted rc:
                        success = rc.Success;
                        MomentReached?.Invoke(new RunMoment(rc.Success ? "run-passed" : "run-failed",
                            new Dictionary<string, string?> { ["task"] = task.Name, ["summary"] = rc.Summary }));
                        if (gap is { PauseBeforeStepId: null } g2 && rc.Success)
                            await ArmRecordingForInsertAsync(task.Id, g2.ParentStepId, g2.Index, runStillSuspended: false);
                        break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            runLog.WriteLine("Cancelled.");
            await panel.Log("Run cancelled.");
            await CloseStepsAsync("skipped", "Cancelled before it finished.");
        }
        catch (Exception ex)
        {
            runLog.WriteLine($"Unexpected failure — {ex.Message}");
            await panel.Log($"⚠ Unexpected failure — {masked.Redact(ex.Message)}");
            await CloseStepsAsync("failed", masked.Redact(ex.Message));
        }

        // Guarded like the self-heal save below: a store failure here used to escape past the
        // runActive reset and refuse every later Run until the app restarted.
        try
        {
            if (outputs.Count > 0) runs.SaveOutputs(run.RunId, task.Id, outputs);
            if (ownsRun)
            {
                runs.CompleteRun(run.RunId, success, success ? "Passed." : "Failed.");
                await PushRunsAsync();
            }
        }
        catch (Exception ex)
        {
            await panel.Log($"⚠ The run's record could not be saved: {ex.Message}");
        }

        if (healed)
        {
            // Guarded: the task's collection can be deleted while the run is in flight, and
            // SaveTask then throws — which used to escape past the runActive reset below and
            // leave every later Run refused with "a run is already in progress".
            // Merged into the task as stored NOW: saving the run's copy whole un-deleted a task
            // deleted mid-run and reverted any edit made to it while it ran.
            try
            {
                var saved = store.SaveHealedTargets(task, targetsBefore);
                if (saved.TaskGone)
                    await panel.Log("Self-healed fingerprints not saved — the task was deleted during the run.");
                else
                {
                    if (saved.Applied > 0)
                        await panel.Log($"Self-healed fingerprints saved back into the task ({saved.Applied} step(s)).");
                    if (saved.Skipped > 0)
                        await panel.Log($"⚠ {saved.Skipped} self-healed fingerprint(s) not saved — those steps were edited or removed during the run.");
                    if (saved.Applied > 0 && store.GetTask(task.Id) is { } current)
                        await PushTaskAsync(current);
                }
            }
            catch (Exception ex)
            {
                await panel.Log($"⚠ Self-healed fingerprints could not be saved: {ex.Message}");
            }
        }

        // Keep runActive/"running" true while a gap-recording session is now armed (mid-tree
        // pause, or the gap was the last slot and the run just completed) — otherwise a second
        // Run/record-at-gap could start concurrently and clobber replayCts/replayControl/
        // pendingGapInsert while the user is still mid-recording. A mid-tree pause keeps this
        // method itself suspended on the loop above until Stop/Continue, so this only actually
        // fires immediately for the end-of-tree/append case (RunCompleted is the terminal event,
        // so the loop exits right after arming) and for the "never armed" case below.
        // StopRecordingAsync/CancelGapRecordingAsync clear both once the session truly ends.
        if (ownsLifecycle && !recording)
        {
            runActive = false;
            await panel.RunState(false);
        }

        // A record-at-gap attempt that never reached its pause point (an earlier step failed, or
        // the run was cancelled first) never armed recording — tell the panel anyway so a stale
        // "gap-active" insertion-zone highlight (set optimistically when the attempt started)
        // gets cleared instead of sticking forever.
        if (gap != null && !recording)
            await panel.Event("onRecordingState", "false");

        return success;

        // A run that stops in the middle of a step (its page closed, say) sends no result for that step or those
        // around it, and the panel would show them as running from then on.
        async Task CloseStepsAsync(string status, string reason)
        {
            for (var i = openSteps.Count - 1; i >= 0; i--) await PushStepStatusAsync(openSteps[i], status, reason);
        }
    }

    private static string FormatStepEvent(StepEvent evt) => evt switch
    {
        StepEvent.RunStarted r => $"Run started: '{r.TaskName}'",
        StepEvent.StepStarted s => $"→ {s.Label}",
        StepEvent.StepCompleted c => $"{StatusGlyph(c.Status)} {c.StepId}: {c.Message ?? c.Status.ToString()}" +
                                     (c.ExtractedText != null ? $" ⇒ \"{c.ExtractedText}\"" : ""),
        StepEvent.StepPaused p => $"⏸ Paused at '{p.Label}' — press Continue.",
        StepEvent.RunCompleted r => $"{(r.Success ? "✓" : "✗")} {r.Summary}",
        StepEvent.TaskPublished h => $"⇢ '{h.TaskName}' published {string.Join(", ", h.Values.Keys)} " +
                                     "for the tasks after it",
        StepEvent.Log l => l.Message,
        _ => evt.ToString() ?? "",
    };

    private static string StatusGlyph(StepStatus status) => status switch
    {
        StepStatus.Passed => "✓",
        StepStatus.Healed => "✓♻",
        StepStatus.Skipped => "▷",
        _ => "✗",
    };

    // ---- import / export -----------------------------------------------------------------------

    /// <summary>
    /// The path the Save/Open dialog would have returned, when the acceptance harness is driving.
    /// A native file dialog cannot be operated over CDP, so the one part of the record→run→export→
    /// import→re-run loop that leaves the app was also the one part nothing could check. Both ends
    /// of the round trip name the same file, which is what makes it a round trip. Unset in every
    /// ordinary launch, and then the real dialog opens.
    /// </summary>
    private static string? HarnessFilePath =>
        Environment.GetEnvironmentVariable("AUTOMATA_FILE_DIALOG_PATH") is { Length: > 0 } path ? path : null;

    private async Task ExportAsync(JsonNode msg)
    {
        var collectionId = Str(msg, "collectionId");
        var taskId = Str(msg, "taskId");
        string? display =
            collectionId != null ? store.GetCollection(collectionId)?.Name :
            taskId != null ? store.GetTask(taskId)?.Name : null;
        if (display == null)
        {
            await panel.Log("⚠ Nothing selected to export.");
            return;
        }

        // One Export button, three shapes: the zip everyone already shares, the same content as
        // one readable .automata.json, and a Chrome DevTools Recorder flow. "Export as" is already
        // the question being asked, so the file type answers it.
        var chosen = HarnessFilePath;
        if (chosen == null)
        {
            var automataJson = new FileTypeFilter("Automata JSON (*.automata.json)", "*.automata.json");
            var picked = await files.SaveAsync(new FilePickerRequest(
                [
                    new("Automata export (*.automata.zip)", "*.automata.zip"),
                    automataJson,
                    new("Chrome DevTools Recorder (*.json)", "*.json"),
                ],
                SuggestedName: ArchiveService.SuggestedZipName(display)));
            if (picked == null) return;
            chosen = picked.Path;
            if (ReferenceEquals(picked.Filter, automataJson)) chosen = WithJsonExportExtension(chosen);
        }

        try
        {
            if (chosen.EndsWith(ArchiveService.JsonExtension, StringComparison.OrdinalIgnoreCase))
            {
                var written = collectionId != null
                    ? archive.ExportCollectionJson(collectionId, chosen)
                    : archive.ExportTaskJson(taskId!, chosen);
                await panel.Log($"Exported '{display}' to {written}");
                return;
            }

            if (chosen.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                if (taskId == null)
                {
                    await panel.Log("⚠ Recorder JSON holds one flow — select a task, not a collection.");
                    return;
                }
                var task = store.GetTask(taskId)!;
                await ChosenFile.WriteTextAsync(chosen, RecorderFlowIO.Export(task));
                await panel.Log($"Exported '{display}' as a Recorder flow to {chosen}");
                return;
            }

            var zip = collectionId != null
                ? archive.ExportCollection(collectionId, chosen)
                : archive.ExportTask(taskId!, chosen);
            await panel.Log($"Exported '{display}' to {zip}");
        }
        catch (Exception ex)
        {
            await panel.Log($"⚠ Export failed: {ex.Message}");
        }
    }

    /// <summary>"x.automata.zip" or "x.json" chosen under the Automata JSON filter → "x.automata.json".</summary>
    private static string WithJsonExportExtension(string path)
    {
        if (path.EndsWith(ArchiveService.JsonExtension, StringComparison.OrdinalIgnoreCase)) return path;
        foreach (var ext in new[] { ".automata.zip", ".zip", ".json" })
            if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                return path[..^ext.Length] + ArchiveService.JsonExtension;
        return path + ArchiveService.JsonExtension;
    }

    /// <summary>Every collection, dataset, schedule entry, run and the settings, as one JSON file.</summary>
    private async Task ExportWorkspaceAsync()
    {
        var chosen = HarnessFilePath;
        if (chosen == null)
        {
            var picked = await files.SaveAsync(new FilePickerRequest(
                [new("Automata workspace (*.automata.json)", "*.automata.json")],
                SuggestedName: ArchiveService.SuggestedWorkspaceName()));
            if (picked == null) return;
            chosen = WithJsonExportExtension(picked.Path);
        }

        try
        {
            var written = archive.ExportWorkspaceJson(chosen);
            await panel.Log($"Exported the whole workspace to {written}");
        }
        catch (Exception ex)
        {
            await panel.Log($"⚠ Export failed: {ex.Message}");
        }
    }

    private async Task ImportAsync(bool workspace = false)
    {
        var chosen = HarnessFilePath;
        if (chosen == null)
        {
            var picked = await files.OpenAsync(new FilePickerRequest(workspace
                ? [
                    new("Automata workspace (*.automata.json)", "*.automata.json"),
                    new("All files", "*.*"),
                ]
                : [
                    new("Automata export (*.zip;*.json)", "*.zip", "*.json"),
                    new("Chrome DevTools Recorder (*.json)", "*.json"),
                    new("All files", "*.*"),
                ]));
            if (picked == null) return;
            chosen = picked.Path;
        }

        try
        {
            if (chosen.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var text = await File.ReadAllTextAsync(chosen);
                // An Automata export (task, collection or workspace) or one of the old per-task
                // files; anything else is taken to be a Recorder flow.
                if (!ArchiveService.IsAutomataJson(text))
                {
                    await ImportRecorderFlowAsync(chosen);
                    return;
                }
                await ReportImportAsync(archive.ImportJson(text));
                return;
            }

            await ReportImportAsync(archive.ImportZip(chosen));
        }
        catch (Exception ex)
        {
            await panel.Log($"⚠ Import failed: {ex.Message}");
        }
    }

    private async Task ReportImportAsync(ImportResult result)
    {
        foreach (var warning in result.Warnings)
            await panel.Log($"⚠ {warning}");
        await panel.Log($"Imported {result.Describe()}.");
        await PushStateAsync();
        await PushDatasetsAsync();
        await PushScheduleAsync();
        await PushRunsAsync();
    }

    /// <summary>Brings CSV or JSON files in as datasets, each named after its file. A dataset of
    /// the same name is replaced — importing a file under its own name is how it is refreshed.</summary>
    private async Task ImportDatasetAsync()
    {
        IReadOnlyList<string> paths;
        if (HarnessFilePath is { } harness) paths = [harness];
        else
        {
            var picked = await files.OpenAsync(new FilePickerRequest(
                [
                    new("Datasets (*.csv;*.json)", "*.csv", "*.json"),
                    new("All files", "*.*"),
                ],
                Multiple: true));
            if (picked == null) return;
            paths = picked.Paths;
        }

        foreach (var file in paths)
        {
            try
            {
                var replacing = datasets.Exists(Path.GetFileName(file));
                var name = datasets.ImportFile(file);
                await panel.Log($"{(replacing ? "Replaced" : "Imported")} dataset '{name}' ({datasets.Count(name)} rows) from {file}");
            }
            catch (Exception ex)
            {
                await panel.Log($"⚠ Could not import {file}: {ex.Message}");
            }
        }
        await PushDatasetsAsync();
    }

    private async Task ExportDatasetAsync(string name)
    {
        if (!datasets.Exists(name))
        {
            await panel.Log($"⚠ No dataset '{name}' to export.");
            return;
        }

        var chosen = HarnessFilePath;
        if (chosen == null)
        {
            var picked = await files.SaveAsync(new FilePickerRequest(
                [DatasetStore.IsJson(name) ? new("JSON (*.json)", "*.json") : new("CSV (*.csv)", "*.csv")],
                SuggestedName: name));
            if (picked == null) return;
            chosen = picked.Path;
        }

        try
        {
            datasets.ExportFile(name, chosen);
            await panel.Log($"Exported dataset '{name}' to {chosen}");
        }
        catch (Exception ex)
        {
            await panel.Log($"⚠ Export failed: {ex.Message}");
        }
    }

    // ---- panel pushes --------------------------------------------------------------------------

    /// <summary>Full collections→tasks tree, re-sent after every mutation — keeps the panel JS dumb.</summary>
    /// <summary>
    /// Seeds the generated examples the first time the panel asks for state in this process.
    /// <para>
    /// Once per launch rather than once ever: it restores a page somebody deleted and refreshes an
    /// untouched example that an older build produced, both of which are cheap and both of which
    /// prevent the demo batch quietly rotting. A failure here is logged and swallowed — a
    /// generated example is a convenience, and nothing about it is worth refusing to open the app
    /// over.
    /// </para>
    /// </summary>
    private async Task SeedDemosOnceAsync()
    {
        if (demosSeeded) return;
        demosSeeded = true;

        // The one-time move off the old JSON files happened at startup, before the panel could
        // show anything; this is the first moment it can be reported.
        if (startupImport is { Ran: true } imported)
        {
            await panel.Log(imported.Describe());
            foreach (var warning in imported.Warnings) await panel.Log($"⚠ {warning}");
        }

        try
        {
            var report = demos.SeedMissing();
            if (report.Added.Count > 0)
                await panel.Log($"Added example task(s): {string.Join(", ", report.Added)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await panel.Log($"⚠ Could not write the examples to {demos.RootPath}: {ex.Message}");
        }
    }

    private bool demosSeeded;

    /// <summary>
    /// Arms the target pane to answer the next click as a harvest pick rather than acting on it.
    /// <para>
    /// This is how a harvest gets built without anybody typing a selector: the user clicks one
    /// product tile and the page reports what "all the tiles like this one" resolves to, and how
    /// many there are, so the count is confirmed on screen before it is stored.
    /// </para>
    /// </summary>
    private async Task ArmHarvestPickAsync(string mode, string itemSelector)
    {
        var surface = targetSurface();
        if (surface == null)
        {
            await panel.Log("⚠ The browser pane isn't ready yet — wait for it to load, then try again.");
            return;
        }

        var arg = JsonSerializer.Serialize(itemSelector, AutomataJson.Options);
        var wanted = mode == "field" ? "field" : "row";
        pickAwaited = 1;
        await TryEvalAsync(surface,
            $"window.__automataRecorder && window.__automataRecorder.pick(\"{wanted}\", {arg})");
        await panel.Log(wanted == "row"
            ? "Click one item in the page — the whole list like it becomes the harvest."
            : "Click the value inside that item you want as a column.");
    }

    /// <summary>Evaluates in the target pane, swallowing the failure a closed pane throws.</summary>
    private static async Task TryEvalAsync(IBrowserSurface surface, string script)
    {
        try { await surface.EvalAsync(script, CancellationToken.None); }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or TimeoutException) { /* pane gone */ }
    }

    private Task PushDemoSurveyAsync()
    {
        var json = JsonSerializer.Serialize(new
        {
            root = demos.RootPath,
            items = demos.Survey().Select(s => new
            {
                key = s.Key,
                name = s.Name,
                state = s.State.ToString().ToLowerInvariant(),
                taskId = s.TaskId,
            }),
        }, AutomataJson.Options);
        return panel.Result("onDemoSurvey", json);
    }

    private static string SummariseDemoRegeneration(DemoSeedReport report)
    {
        var parts = new List<string>();
        void Add(string label, IReadOnlyList<string> names)
        {
            if (names.Count > 0) parts.Add($"{label} {string.Join(", ", names)}");
        }
        Add("added", report.Added);
        Add("refreshed", report.Refreshed);
        Add("restored", report.Restored);
        Add("left alone", report.Kept);

        return parts.Count == 0
            ? "Examples are already up to date."
            : $"Examples: {string.Join("; ", parts)}.";
    }

    public Task PushStateAsync()
    {
        var tree = store.LoadCollections().Select(c => new
        {
            id = c.Id,
            name = c.Name,
            description = c.Description,
            // The panel needs the collection's own overrides to show what a task or step
            // inherits, and from which scope. Tasks (and their steps) already carry theirs.
            settings = c.Settings,
            tasks = store.LoadTasks(c.Id),
        });
        // Named so the first-run tutorial can tell "this person has built nothing yet" from
        // "this person has nothing but the examples we generated for them". Without it, seeding
        // the examples would silently suppress the tutorial — and the tutorial surviving every
        // change is the one invariant this project does not trade away.
        var demoCollectionId = store.LoadCollections()
            .FirstOrDefault(c => c.Name == DemoTasks.CollectionName)?.Id;
        var json = JsonSerializer.Serialize(
            new { collections = tree, demoCollectionId }, AutomataJson.Options);
        return panel.Result("onState", json);
    }

    /// <summary>
    /// One task, after a change that touched only that task.
    /// <para>
    /// <see cref="PushStateAsync"/> serialises every collection and every task in the workspace,
    /// which is the right answer when the shape of the tree changed and a needlessly expensive one
    /// when a single step was edited — and a step edit is the thing that happens most. The panel
    /// splices this into the tree it already has.
    /// </para>
    /// <para>
    /// The task is sent AFTER <see cref="CollectionStore.SaveTask"/>, which mutates it: the
    /// collection an unassigned task landed in, the timestamp, and the name it was given if
    /// another file already had that one. Sending the object the panel supplied would show the
    /// user a name the store did not accept.
    /// </para>
    /// <para>
    /// A task that arrives for a collection the panel does not know about is the one case a delta
    /// cannot apply, and the panel answers it by asking for the whole state — so the protocol can
    /// always fall back to the truth rather than guess.
    /// </para>
    /// </summary>
    public Task PushTaskAsync(TaskDefinition task)
    {
        var json = JsonSerializer.Serialize(
            new { collectionId = task.CollectionId, task }, AutomataJson.Options);
        return panel.Result("onTaskChanged", json);
    }

    private Task PushRecordedPreviewAsync()
    {
        var steps = RecordedSteps();
        var json = JsonSerializer.Serialize(steps, AutomataJson.Options);
        return panel.Result("onRecordedSteps", json);
    }

    /// <summary>Delivers the step(s) captured by a record-at-gap session to the panel, which
    /// splices them into the tree via the same insertion path as a manually created step.</summary>
    private Task PushGapRecordedAsync(string taskId, string? parentStepId, int index, List<Step> steps)
    {
        var json = JsonSerializer.Serialize(new { taskId, parentStepId, index, steps }, AutomataJson.Options);
        return panel.Result("onGapRecorded", json);
    }

    /// <summary>Settings for the panel. Keys never cross the bridge; <c>anyConfigured</c> says only whether any
    /// provider can authenticate right now (checked live through the same key chain the runs use).</summary>
    public async Task PushSettingsAsync()
    {
        var settings = settingsStore.Load();

        var anyConfigured = false;
        foreach (var provider in providers)
            if (await provider.IsConfiguredAsync()) { anyConfigured = true; break; }

        var json = JsonSerializer.Serialize(new
        {
            provider = settings.Provider,
            borderRadius = settings.BorderRadius,
            // Coerced on the way out as well as on the way in: settings can arrive from an import,
            // and a name the panel does not know would leave it with no palette at all.
            theme = AutomataSettings.Themes.Coerce(settings.Theme),
            // Read from the SETTING rather than from the window, because this controller does not
            // own one — the window writes the setting as it detaches, so the two cannot disagree.
            panelDetached = settings.PanelDetached,
            // The outermost link of the settings chain (edited in Vault), plus the floor beneath it, for the
            // collection/task/step editors' "inherited from" labels.
            engineDefaults = settings.EngineDefaults,
            engineFloor = EngineSettingsResolver.Floor(),
            anyConfigured,
        }, AutomataJson.Options);
        await panel.Result("onSettings", json);
    }

    /// <summary>
    /// Brings in a Chrome DevTools Recorder flow. Anything outside the overlapping subset is
    /// logged rather than dropped quietly, so the user knows what did not survive the crossing.
    /// </summary>
    private async Task ImportRecorderFlowAsync(string path)
    {
        var json = await File.ReadAllTextAsync(path);
        var result = RecorderFlowIO.Import(json, Path.GetFileNameWithoutExtension(path));
        foreach (var warning in result.Warnings) await panel.Log($"⚠ {warning}");

        if (result.Task.Steps.Count == 0)
        {
            await panel.Log("⚠ Nothing importable in that recording.");
            return;
        }

        result.Task.CollectionId = store.EnsureCollectionNamed("Imported").Id;
        store.SaveTask(result.Task);
        await panel.Log($"Imported '{result.Task.Name}' with {result.Task.Steps.Count} step(s) from a Recorder flow.");
        await PushStateAsync();
    }

    // ---- authoring -----------------------------------------------------------------------------

    /// <summary>
    /// Turns a description into a feature file and compiles it, then shows BOTH to the user.
    /// Nothing is written to the store until they accept it — the whole point of having a readable
    /// intermediate artifact is that it can be reviewed first.
    /// </summary>
    private async Task DraftFlowAsync(string description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            await panel.Log("⚠ Describe what the task should do first.");
            return;
        }

        await panel.Log("✎ Drafting steps…");
        try
        {
            var context = new FlowAuthoringContext
            {
                DatasetNames = datasets.List(),
                TaskNames = store.LoadCollections().SelectMany(c => store.LoadTasks(c.Id)).Select(t => t.Name).ToList(),
                CurrentUrl = targetSurface()?.CurrentUrl,
            };
            pendingDraft = await authoring.DraftAsync(description, context);
            await panel.Log(pendingDraft.Result.HasErrors
                ? $"⚠ {pendingDraft.Provider} wrote a feature that does not compile after {pendingDraft.Attempts} attempt(s)."
                : $"✓ {pendingDraft.Provider} drafted {pendingDraft.Result.Tasks.Count} task(s) in {pendingDraft.Attempts} attempt(s).");
            await PushFlowDraftAsync();
        }
        catch (Exception ex)
        {
            pendingDraft = null;
            await panel.Log($"⚠ Drafting failed: {ex.Message}");
            await panel.Event("onDraftFailed");
        }
    }

    /// <summary>
    /// Compiles feature text the user edited by hand. Deliberately does NOT involve the model: a
    /// hand edit is held to exactly the same standard as a drafted one, and re-rolling it through
    /// an LLM would quietly discard what they wrote.
    /// </summary>
    private async Task CompileFlowAsync(string featureText)
    {
        var result = GherkinFlowCompiler.Compile(featureText);
        pendingDraft = new FlowDraft(featureText, result, 0, "your edit");
        await panel.Log(result.HasErrors
            ? "⚠ The edited feature does not compile."
            : $"✓ The edited feature compiles to {result.Tasks.Count} task(s).");
        await PushFlowDraftAsync();
    }

    /// <summary>Saves the reviewed draft: the collection, its tasks, and any dataset its Examples
    /// tables produced.</summary>
    private async Task InsertDraftAsync()
    {
        if (pendingDraft?.Result.Collection == null)
        {
            await panel.Log("⚠ Nothing to insert — draft something first.");
            return;
        }

        var result = pendingDraft.Result;
        store.SaveCollection(result.Collection);
        foreach (var task in result.Tasks)
        {
            task.CollectionId = result.Collection.Id;
            store.SaveTask(task);
        }
        foreach (var dataset in result.Datasets)
            datasets.Write(dataset.Name, dataset.Rows, append: false);

        await panel.Log($"✓ Added '{result.Collection.Name}' with {result.Tasks.Count} task(s)" +
            (result.Datasets.Count > 0 ? $" and {result.Datasets.Count} dataset(s)." : "."));
        pendingDraft = null;
        await PushStateAsync();
        await PushDatasetsAsync();
    }

    /// <summary>Renders a saved task back to Gherkin for reading.</summary>
    private async Task PushFeatureAsync(string taskId)
    {
        var task = store.GetTask(taskId);
        var collection = task == null ? null : store.GetCollection(task.CollectionId);
        if (task == null || collection == null)
        {
            await panel.Log($"⚠ Task '{taskId}' not found.");
            return;
        }

        var written = GherkinWriter.Write(collection, [task]);
        var json = JsonSerializer.Serialize(new
        {
            taskName = task.Name,
            featureText = written.Text,
            isLossy = written.IsLossy,
            reasons = written.Reasons,
        }, AutomataJson.Options);
        await panel.Result("onFeatureView", json);
    }

    private Task PushFlowDraftAsync()
    {
        var draft = pendingDraft;
        if (draft == null) return Task.CompletedTask;

        var json = JsonSerializer.Serialize(new
        {
            featureText = draft.FeatureText,
            provider = draft.Provider,
            attempts = draft.Attempts,
            canInsert = !draft.Result.HasErrors,
            collectionName = draft.Result.Collection?.Name,
            diagnostics = draft.Result.Diagnostics.Select(d => new
            {
                severity = d.Severity.ToString().ToLowerInvariant(),
                line = d.Line,
                message = d.Message,
            }),
            tasks = draft.Result.Tasks.Select(t => new
            {
                name = t.Name,
                steps = Outline(t.Steps, 0),
            }),
            datasets = draft.Result.Datasets.Select(d => new { name = d.Name, rows = d.Rows.Count }),
        }, AutomataJson.Options);
        return panel.Result("onFlowDraft", json);
    }

    /// <summary>Flattens a compiled step tree into indented labels, so the preview shows the shape
    /// the feature actually produced — nesting included.</summary>
    private static List<string> Outline(IReadOnlyList<Step> steps, int depth)
    {
        var lines = new List<string>();
        foreach (var step in steps)
        {
            lines.Add(new string(' ', depth * 2) + (string.IsNullOrWhiteSpace(step.Label) ? step.Action.ToString() : step.Label));
            lines.AddRange(Outline(step.Children, depth + 1));
        }
        return lines;
    }

    // ---- schedule ------------------------------------------------------------------------------

    /// <summary>
    /// Adds or replaces a schedule entry the sidebar authored.
    /// <para>
    /// Everything is refused up front rather than saved and left to never fire — a schedule that
    /// quietly does nothing is the worst failure mode this feature has. The reason travels back to
    /// the panel with the pushed schedule, so the editor can show it beside the field that caused
    /// it instead of only writing it to the log.
    /// </para>
    /// </summary>
    private async Task SaveScheduleEntryAsync(JsonNode msg)
    {
        ScheduleEntry? entry = null;
        try
        {
            if (msg["entry"] is { } node)
                entry = JsonSerializer.Deserialize<ScheduleEntry>(node.ToJsonString(), AutomataJson.Options);
        }
        catch (JsonException ex)
        {
            await panel.Log($"⚠ Schedule entry could not be read: {ex.Message}");
            await PushScheduleAsync("That schedule could not be read.");
            return;
        }

        if (entry == null)
        {
            await PushScheduleAsync("That schedule could not be read.");
            return;
        }

        // A blank id would collapse every new entry onto one another in the store, so it is minted
        // here rather than trusted — the model's own default only applies when the field is absent
        // altogether, and an empty string is not absent.
        if (string.IsNullOrWhiteSpace(entry.Id)) entry.Id = Guid.NewGuid().ToString("n");

        var existing = schedule.Get(entry.Id);
        if (AutomationControllerRules.ValidateScheduleEntry(
                entry, existing, schedule.Load(), clock, e => ScheduleTargetName(e) != null) is { } problem)
        {
            await panel.Log($"⚠ {problem}");
            await PushScheduleAsync(problem);
            return;
        }

        // Bookkeeping belongs to the scheduler, not to whoever edited the entry — the panel may
        // send back whatever it was last shown, and it must not be able to rewrite run history.
        entry.LastRunUtc = existing?.LastRunUtc;
        entry.LastOutcome = existing?.LastOutcome;

        // The written-down due time is only recomputed when the triggers actually changed. Keeping
        // it otherwise is what lets a firing that was missed while nothing was running survive an
        // unrelated edit (a rename, say) instead of being quietly pushed forward.
        var triggersChanged = existing == null
            || JsonSerializer.Serialize(existing.Triggers, AutomataJson.Options)
               != JsonSerializer.Serialize(entry.Triggers, AutomataJson.Options);
        entry.NextDueUtc = triggersChanged ? null : existing!.NextDueUtc;
        entry.NextDueUtc ??= TriggerEvaluator.Evaluate(entry, clock).NextUtc;

        schedule.Upsert(entry);
        var verdict = TriggerEvaluator.Evaluate(entry, clock);
        await panel.Log($"Scheduled '{entry.Name}' — {verdict.Reason}.");
        await PushScheduleAsync();
    }

    private string? ScheduleTargetName(ScheduleEntry entry) =>
        entry.Target == ScheduleTargetKind.Task
            ? store.GetTask(entry.TargetId)?.Name
            : store.GetCollection(entry.TargetId)?.Name;

    /// <summary>
    /// The schedule, as the sidebar shows it.
    /// <para>
    /// Every derived value — when an entry is next due, why, and what its success sets off — is
    /// computed here by the same <see cref="TriggerEvaluator"/> the runner's <c>tick</c> obeys,
    /// rather than reimplemented in JavaScript. A preview that could disagree with the run would
    /// be worse than no preview.
    /// </para>
    /// </summary>
    public Task PushScheduleAsync(string? error = null)
    {
        var entries = schedule.Load();
        var listed = entries.Select(e =>
        {
            var verdict = TriggerEvaluator.Evaluate(e, clock);
            return new
            {
                id = e.Id,
                name = e.Name,
                enabled = e.Enabled,
                target = e.Target,
                targetId = e.TargetId,
                // Null when the collection or task has since been deleted — the row says so
                // rather than showing a schedule that looks fine and cannot run.
                targetName = ScheduleTargetName(e),
                triggers = e.Triggers,
                nextDueUtc = verdict.NextUtc,
                due = verdict.Due,
                reason = verdict.Reason,
                lastRunUtc = e.LastRunUtc,
                lastOutcome = e.LastOutcome,
                chain = TriggerEvaluator.Chain(entries, e.Id, succeeded: true).Select(d => d.Id),
            };
        });

        var json = JsonSerializer.Serialize(new
        {
            entries = listed,
            error,
            // Offered as a picker rather than typed: an unrecognised zone id would silently fall
            // back to this machine's zone, which looks like the schedule working.
            timeZones = TimeZoneInfo.GetSystemTimeZones()
                .Select(z => new { id = z.Id, label = z.DisplayName }),
            localTimeZoneId = TimeZoneInfo.Local.Id,
        }, AutomataJson.Options);
        return panel.Result("onSchedule", json);
    }

    /// <summary>
    /// Recent runs, newest first. This is how the sidebar shows runs it did not start — including
    /// ones the headless runner produced while the window was closed.
    /// </summary>
    public Task PushRunsAsync()
    {
        // A run that checkpointed on a long wait has an open manifest, which on its own is
        // indistinguishable from one still executing. The parked record is what tells them apart,
        // so it is joined in here rather than leaving the tab to show an hours-old run as
        // "running" with no explanation.
        var waiting = parkedRuns.List().ToDictionary(p => p.RunId, StringComparer.Ordinal);
        var recent = runs.ListRuns(limit: 25).Select(r => new
        {
            id = r.RunId,
            target = r.Target.ToString().ToLowerInvariant(),
            name = r.TargetName,
            trigger = r.Trigger,
            startedUtc = r.StartedUtc,
            endedUtc = r.EndedUtc,
            // Null while in flight, which the panel renders as "running" rather than as a result.
            success = r.Success,
            summary = r.Summary,
            parked = waiting.TryGetValue(r.RunId, out var park)
                ? new
                {
                    resumeAtUtc = park.ResumeAtUtc,
                    reason = park.Checkpoint.Reason,
                    stepLabel = park.Checkpoint.StepLabel,
                    taskName = park.TaskName,
                    due = park.ResumeAtUtc <= clock.UtcNow,
                }
                : null,
        });
        var json = JsonSerializer.Serialize(new { runs = recent }, AutomataJson.Options);
        return panel.Result("onRuns", json);
    }

    /// <summary>
    /// The datasets a task can fan out over or write into. Columns are sampled from each file so
    /// the binding picker can offer real column names instead of asking anyone to type one.
    /// </summary>
    public Task PushDatasetsAsync()
    {
        var listed = datasets.List().Select(name => new
        {
            name,
            columns = datasets.Columns(name),
            rows = datasets.Count(name),
        });
        var json = JsonSerializer.Serialize(new { datasets = listed }, AutomataJson.Options);
        return panel.Result("onDatasets", json);
    }

    private Task PushStepStatusAsync(string stepId, string status, string? message)
    {
        var json = JsonSerializer.Serialize(new { stepId, status, message }, AutomataJson.Options);
        return panel.Event("onStepEvent", json);
    }

    private static string? Str(JsonNode msg, string key) => msg[key]?.GetValue<string>();
}
