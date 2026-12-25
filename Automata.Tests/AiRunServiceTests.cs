using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Automata.Core.Automation;
using Automata.Core.Automation.Demos;
using Automata.Core.Automation.Execution;
using Automata.Core.Automation.Flow;
using Automata.Core.Automation.Model;
using Automata.Core.Automation.Replay;
using Automata.Core.Automation.Storage;
using Automata.Core.Operator;
using Automata.Tests.Fakes;
using AutoWebNav;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace Automata.Tests;

/// <summary>
/// The navigation lock and the shared Cancel, over the real controller and a fake page, plus the
/// two things an app hands the controller: a recorder parser and its startup import.
/// </summary>
[TestFixture]
public class AiRunServiceTests
{
    private const string LockedByController = "Navigation is locked while recording or a run is active.";
    private const string LockedByAi = "Navigation is locked while the AI loop is running.";

    private TestDb db = null!;
    private string demoRoot = null!;
    private RecordingPanel panel = null!;
    private WaitingLlm llm = null!;
    private FakeBrowserSurface? surface;
    private CollectionStore collections = null!;
    private AutomationController controller = null!;
    private AiRunService aiRun = null!;

    [SetUp]
    public void SetUp()
    {
        db = new TestDb();
        demoRoot = Path.Combine(Path.GetTempPath(), "automata-tests", Guid.NewGuid().ToString("n"));
        panel = new RecordingPanel();
        llm = new WaitingLlm();
        surface = new FakeBrowserSurface();
        collections = db.Collections();
        Build();
    }

    [TearDown]
    public void TearDown()
    {
        db.Dispose();
        if (Directory.Exists(demoRoot)) Directory.Delete(demoRoot, recursive: true);
        // A replay writes its log to the person's own Logs folder; take the test's back out.
        const string marker = "log: ";
        foreach (var line in panel.Lines.Where(l => l.StartsWith("▶ Run '") && l.Contains(marker)))
            File.Delete(line[(line.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..]);
    }

    private void Build(
        Func<string, RecorderEvent?>? parseRecorderEvent = null, LegacyImportReport? startupImport = null)
    {
        IReadOnlyList<IToolCallingLlm> providers = [llm];
        var host = new AutomationHost(
            panel, new NoFiles(), new NoShell(), () => surface, parseRecorderEvent ?? (_ => null), startupImport);
        controller = new AutomationController(
            collections, new ArchiveService(collections),
            new WorkflowEngine(
                new ReplayEngine(new FingerprintResolver { PollIntervalMs = 10 }), collections, db.Datasets()),
            db.Settings(), db.Datasets(), db.Runs(), db.Schedule(), db.Parked(),
            new DemoSeeder(collections, demoRoot), new FakeClock(DateTimeOffset.UtcNow),
            new FlowAuthoringService(providers), providers, host);
        aiRun = new AiRunService(
            new BrowserOperatorService(
                providers, new BrowserToolRegistry([]), NullLogger<BrowserOperatorService>.Instance),
            controller, host);
    }

    private Task Send(string action, JsonObject? msg = null) =>
        controller.TryHandlePanelMessageAsync(action, msg ?? new JsonObject());

    private static async Task Until(Func<bool> condition, string what)
    {
        for (var i = 0; i < 500; i++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }
        Assert.Fail($"Timed out waiting until {what}.");
    }

    [Test]
    public void Navigation_IsUnlockedWhenNothingIsHappening() =>
        Assert.That(aiRun.NavigationBlockReason, Is.Null);

    [Test]
    public async Task Navigation_IsLockedWhileRecording()
    {
        await Send("record");
        Assert.That(aiRun.NavigationBlockReason, Is.EqualTo(LockedByController));

        await Send("stopRecord");
        Assert.That(aiRun.NavigationBlockReason, Is.Null);
    }

    [Test]
    public async Task Navigation_IsLockedWhileTheAiLoopRuns_AndUnlockedWhenItFinishes()
    {
        var run = aiRun.RunTaskAsync("Find the price");
        await llm.Asked.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(aiRun.NavigationBlockReason, Is.EqualTo(LockedByAi));

        llm.Answer.SetResult(new ToolTurnResult([new AssistantPart.Text("It costs 5.")]));
        await run;

        Assert.That(aiRun.NavigationBlockReason, Is.Null);
        Assert.That(panel.Lines, Is.EqualTo(new[] { "Starting: Find the price", "It costs 5.", "Run finished." }));
        Assert.That(panel.RunStates, Is.EqualTo(new[] { true, false }));
    }

    [Test]
    public async Task Cancel_StopsTheAiLoop_AndUnlocksNavigation()
    {
        var run = aiRun.RunTaskAsync("Find the price");
        await llm.Asked.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await aiRun.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.That(panel.Lines, Does.Contain("Cancelled."));
        Assert.That(aiRun.NavigationBlockReason, Is.Null);
        Assert.That(panel.RunStates, Is.EqualTo(new[] { true, false }));
    }

    [Test]
    public async Task Cancel_StopsAReplay_AndUnlocksNavigation()
    {
        var collection = collections.CreateCollection("Cancel");
        var task = new TaskDefinition
        {
            CollectionId = collection.Id,
            Name = "Waits for the user",
            Steps =
            [
                new Step
                {
                    Id = "p1", Action = StepAction.ExtractText, Label = "Paused", PauseForUser = true,
                    Target = new ElementFingerprint { Tag = "input", CssSelector = "#field" },
                },
            ],
        };
        collections.SaveTask(task);

        await Send("runTask", new JsonObject { ["taskId"] = task.Id });
        await Until(() => panel.Pushed.Contains("onPaused"), "the replay pauses");
        Assert.That(aiRun.NavigationBlockReason, Is.EqualTo(LockedByController));

        await aiRun.CancelAsync();
        await Until(() => aiRun.NavigationBlockReason == null, "the cancelled replay lets go of the page");
        Assert.That(panel.Lines, Does.Contain("Run cancelled."));
    }

    [Test]
    public async Task Cancel_LeavesAnOrdinaryRecordingGoing()
    {
        await Send("record");
        await aiRun.CancelAsync();
        Assert.That(aiRun.NavigationBlockReason, Is.EqualTo(LockedByController));
    }

    [Test]
    public async Task AStep_WhosePageIsLost_FailsWithTheReason()
    {
        surface!.DefaultEvalResponse = _ => throw new InvalidOperationException("The page has closed.");
        await Send("runTask", new JsonObject { ["taskId"] = SaveTask(pause: false).Id });
        await Until(() => panel.RunStates.Contains(false), "the run ends");

        var last = JsonNode.Parse(panel.Steps.Last())!;
        Assert.That((string?)last["status"], Is.EqualTo("failed"));
        Assert.That((string?)last["message"], Does.Contain("The page has closed."));
    }

    [Test]
    public async Task AStep_CancelledBeforeItFinished_IsNoLongerPaused()
    {
        await Send("runTask", new JsonObject { ["taskId"] = SaveTask(pause: true).Id });
        await Until(() => panel.Pushed.Contains("onPaused"), "the replay pauses");
        await Send("cancelRun");
        await Until(() => panel.RunStates.Contains(false), "the run ends");
        Assert.That((string?)JsonNode.Parse(panel.Steps.Last())!["status"], Is.EqualTo("skipped"));
    }

    [Test]
    public async Task ASecondContinue_DoesNotReleaseTheNextPause()
    {
        await Send("runTask", new JsonObject { ["taskId"] = SaveTask(pause: true, steps: 2).Id });
        await Until(() => panel.Pushed.Count(p => p == "onPaused") == 1, "the first pause");
        await Send("continueRun");
        await Send("continueRun");
        await Until(() => panel.Pushed.Count(p => p == "onPaused") == 2, "the second pause");
        await Task.Delay(100);
        Assert.That(controller.IsBusy, Is.True);
        await Send("cancelRun");
        await Until(() => !controller.IsBusy, "the run ends");
    }

    [Test]
    public async Task ASecondRecordOrStop_ChangesNothing()
    {
        await Send("record");
        await Send("record");
        Assert.That(panel.Pushed.Count(p => p == "onRecordingState"), Is.EqualTo(1));
        await Send("stopRecord");
        await Send("stopRecord");
        Assert.That(panel.Pushed.Count(p => p == "onRecordingState"), Is.EqualTo(2));
    }

    [Test]
    public async Task ARecordingThatCannotStart_CanBeTriedAgain()
    {
        surface!.EvalResponses.Enqueue(_ => throw new InvalidOperationException("The page has closed."));
        Assert.ThrowsAsync<InvalidOperationException>(() => Send("record"));
        Assert.That(controller.IsBusy, Is.False);
        await Send("record");
        Assert.That(controller.IsBusy, Is.True);
    }

    private TaskDefinition SaveTask(bool pause, int steps = 1)
    {
        var task = new TaskDefinition
        {
            CollectionId = collections.CreateCollection("Steps").Id,
            Name = "Steps",
            Steps = [.. Enumerable.Range(1, steps).Select(i => new Step
            {
                Id = "s" + i, Action = StepAction.PressEnter, Label = "Step " + i, PauseForUser = pause,
            })],
        };
        collections.SaveTask(task);
        return task;
    }

    [Test]
    public async Task Run_NeedsAPageAndAnInstruction()
    {
        await aiRun.RunTaskAsync("  ");
        surface = null;
        await aiRun.RunTaskAsync("Find the price");

        Assert.That(panel.Lines, Has.Count.EqualTo(2));
        Assert.That(panel.RunStates, Is.Empty);
        Assert.That(aiRun.NavigationBlockReason, Is.Null);
    }

    [Test]
    public async Task RecorderMessages_GoThroughTheAppsParser_OnlyWhileRecording()
    {
        var parsed = new List<string>();
        Build(parseRecorderEvent: json =>
        {
            parsed.Add(json);
            return new RecorderEvent { Kind = "navigate", Url = "https://example.test/", Ts = 1 };
        });
        var message = new JsonObject { ["source"] = "automata-recorder", ["kind"] = "click" };

        await controller.HandleRecorderMessageAsync(message);
        Assert.That(parsed, Is.Empty);

        await Send("record");
        await controller.HandleRecorderMessageAsync(message);
        Assert.That(parsed, Is.EqualTo(new[] { message.ToJsonString() }));
    }

    [Test]
    public async Task StartupImport_IsReportedOnce()
    {
        var import = new LegacyImportReport(true, "", 1, 2, 0, 0, 0, 0, false, ["One file was unreadable."]);
        Build(startupImport: import);

        await Send("getState");
        await Send("getState");

        Assert.That(panel.Lines.Count(l => l == import.Describe()), Is.EqualTo(1));
        Assert.That(panel.Lines.Count(l => l == "⚠ One file was unreadable."), Is.EqualTo(1));
    }

    private sealed class RecordingPanel : IPanelSink
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public ConcurrentQueue<bool> RunStates { get; } = new();
        public ConcurrentQueue<string> Pushed { get; } = new();
        /// <summary>Every onStepEvent, as JSON.</summary>
        public ConcurrentQueue<string> Steps { get; } = new();

        public Task Log(string line) { Lines.Enqueue(line); return Task.CompletedTask; }
        public Task RunState(bool running) { RunStates.Enqueue(running); return Task.CompletedTask; }
        public Task Result(string name, string json) { Pushed.Enqueue(name); return Task.CompletedTask; }
        public Task Event(string name, string? json = null)
        {
            if (name == "onStepEvent") Steps.Enqueue(json!);
            Pushed.Enqueue(name);
            return Task.CompletedTask;
        }
    }

    /// <summary>Holds its one turn open until the test answers it or the run is cancelled.</summary>
    private sealed class WaitingLlm : IToolCallingLlm
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<ToolTurnResult> Answer { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Name => "Waiting";
        public Task<bool> IsConfiguredAsync() => Task.FromResult(true);

        public Task<ToolTurnResult> CreateTurnAsync(
            string systemPrompt, IReadOnlyList<ToolLoopMessage> history,
            IReadOnlyList<ToolDefinition> tools, int maxTokens, CancellationToken ct)
        {
            Asked.TrySetResult();
            return Answer.Task.WaitAsync(ct);
        }
    }

    private sealed class NoFiles : IFilePicker
    {
        public Task<PickedFiles?> SaveAsync(FilePickerRequest request) => Task.FromResult<PickedFiles?>(null);
        public Task<PickedFiles?> OpenAsync(FilePickerRequest request) => Task.FromResult<PickedFiles?>(null);
    }

    private sealed class NoShell : IShellActions
    {
        public void OpenFolder(string folder) { }
        public void RevealFile(string path) { }
        public bool OpenVault(string? setting) => false;
    }
}
