using System.Net.WebSockets;
using System.Text.Json;
using Automata.Contract;
using Automata.Core.Automation;
using Automata.Core.Automation.Model;
using Automata.Core.Automation.Scheduling;
using Automata.Core.Automation.Storage;
using Microsoft.Extensions.DependencyInjection;
using MindAttic.Components.Electron.Host;
using MindAttic.Components.Electron.Host.Testing;

namespace Automata.UiHost.Tests;

/// <summary>What the host publishes, on an in-memory Electron host over a scratch database.</summary>
public class PanelStateTests
{
    private const string Secret = "Zx9-made-up-password";

    private ElectronTestHost host = null!;
    private Collection home = null!;
    private TaskDefinition task = null!;

    private IElectronState State => host.Service<IElectronState>();
    private PanelState Panel => host.Service<PanelState>();
    private RunState Run => State.Get<RunState>(AutomataStatePaths.Run)!;

    [SetUp]
    public async Task SetUp()
    {
        Isolation.UseNewDatabase();
        host = await ElectronTestHost.StartAsync(build: b => b.AddAutomata());
        var store = host.Service<CollectionStore>();
        home = store.CreateCollection("Home");
        task = new TaskDefinition
        {
            CollectionId = home.Id, Name = "Sign in",
            Steps = [new Step { Id = "password", Action = StepAction.TypeText, Label = $"Type '{Secret}' into Password", Value = Secret, Masked = true }],
        };
        store.SaveTask(task);
    }

    [TearDown]
    public async Task TearDown() => await host.DisposeAsync();

    /// <summary>Everything a window can read: every state path and the log.</summary>
    private string Everything() =>
        string.Join("\n", State.Paths.Select(p => State.Get(p)!.ToJsonString())) + JsonSerializer.Serialize(Panel.ReadLog(0));

    [Test]
    public async Task Start_PublishesEveryPathButTheUnsurveyedDemos()
    {
        await host.App.StartAutomataAsync();
        Assert.That(State.Paths, Is.SupersetOf(new[]
        {
            AutomataStatePaths.Collections, AutomataStatePaths.Run, AutomataStatePaths.Recording, AutomataStatePaths.Target,
            AutomataStatePaths.Flow, AutomataStatePaths.Schedule, AutomataStatePaths.Runs, AutomataStatePaths.Datasets,
            AutomataStatePaths.Settings,
        }));
        Assert.That(State.Paths, Does.Not.Contain(AutomataStatePaths.Demos));
        Assert.That(Everything(), Does.Not.Contain(Secret));
    }

    [Test]
    public async Task Start_RunsNothingThatIsDue()
    {
        host.Service<ScheduleStore>().Upsert(new ScheduleEntry
        {
            Id = "due", Name = "Overdue", Target = ScheduleTargetKind.Task, TargetId = task.Id,
            NextDueUtc = DateTimeOffset.UtcNow.AddHours(-1),
            Triggers = [new TriggerDefinition { Kind = TriggerKind.Interval, IntervalSeconds = 60, CatchUp = CatchUpPolicy.RunOnceImmediately, AnchorUtc = DateTimeOffset.UtcNow.AddDays(-1) }],
        });

        await host.App.StartAutomataAsync();

        Assert.Multiple(() =>
        {
            Assert.That(State.Get<ScheduleState>(AutomataStatePaths.Schedule)!.Entries, Has.Count.EqualTo(1));
            Assert.That(host.Service<RunStore>().ListRuns(limit: 5), Is.Empty);
            Assert.That(Run.Running, Is.False);
        });
    }

    [Test]
    public async Task ASavedTask_ReplacesItselfInTheTree()
    {
        await host.App.StartAutomataAsync();
        task.Name = "Sign in again";
        await host.Service<AutomationController>().PushTaskAsync(task);
        Assert.That(State.Get<CollectionsState>(AutomataStatePaths.Collections)!.Collections
            .Single(c => c.Id == home.Id).Tasks.Select(t => t.Name), Is.EqualTo(new[] { "Sign in again" }));
        Assert.That(Everything(), Does.Not.Contain(Secret));
    }

    [Test]
    public async Task ATaskTheTreeDoesNotHave_BringsTheWholeTree()
    {
        await host.App.StartAutomataAsync();
        var added = new TaskDefinition { CollectionId = home.Id, Name = "New" };
        host.Service<CollectionStore>().SaveTask(added);
        await host.Service<AutomationController>().PushTaskAsync(added);
        Assert.That(State.Get<CollectionsState>(AutomataStatePaths.Collections)!.Collections
            .Single(c => c.Id == home.Id).Tasks, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task ARun_ClearsItsStepsWhenItStarts_AndKeepsThemWhenItEnds()
    {
        await host.App.StartAutomataAsync();
        await Panel.RunState(true);
        await Panel.Event("onStepEvent", """{"stepId":"a","status":"paused"}""");
        await Panel.Event("onPaused", "\"a\"");
        Assert.That((Run.Running, Run.PausedStepId, Run.Steps["a"].Status), Is.EqualTo((true, "a", StepRunStatus.Paused)));

        await Panel.Event("onStepEvent", """{"stepId":"a","status":"running"}""");
        Assert.That(Run.PausedStepId, Is.Null);

        await Panel.Event("onStepEvent", """{"stepId":"a","status":"passed","message":"ok"}""");
        await Panel.RunState(false);
        Assert.That((Run.Running, Run.Steps["a"].Message), Is.EqualTo((false, "ok")));

        await Panel.RunState(true);
        Assert.That(Run.Steps, Is.Empty);
    }

    [Test]
    public async Task ASecretInAStepsMessageALogLineOrARun_IsTakenOut()
    {
        await host.App.StartAutomataAsync();
        await Panel.Log($"✗ expected text 'x' but found '{Secret}'");
        await Panel.RunState(true);
        await Panel.Event("onStepEvent", JsonSerializer.Serialize(new { stepId = "b", status = "failed", message = $"found '{Secret}'" }));
        await Panel.Result("onRuns", JsonSerializer.Serialize(new
        {
            runs = new[] { new { id = "r", target = "task", name = "Sign in", trigger = "manual", startedUtc = "2026-01-01T00:00:00+00:00", summary = $"Stopped at {Secret}" } },
        }));
        await Panel.Result("onFlowDraft", JsonSerializer.Serialize(new
        {
            featureText = $"Given I type \"{Secret}\"", provider = "p", attempts = 1, canInsert = true,
            diagnostics = Array.Empty<object>(), tasks = Array.Empty<object>(), datasets = Array.Empty<object>(),
        }));

        Assert.That(Everything(), Does.Not.Contain(Secret));
        Assert.That(Run.Steps["b"].Message, Does.Contain(MaskedText.Placeholder));
    }

    [Test]
    public async Task ARecordingAndTheStepsAtAGap_WithholdAMaskedValue()
    {
        await host.App.StartAutomataAsync();
        var (socket, _) = await host.HelloAsync();
        using (socket)
        {
            await Panel.Event("onRecordingState", "true");
            await Panel.Result("onRecordedSteps", JsonSerializer.Serialize(task.Steps, AutomataJson.Options));
            var recording = State.Get<RecordingState>(AutomataStatePaths.Recording)!;
            Assert.That((recording.Active, recording.Steps.Single().Withheld!.Single()), Is.EqualTo((true, "value")));
            Assert.That(Everything(), Does.Not.Contain(Secret));

            await Panel.Result("onGapRecorded", JsonSerializer.Serialize(
                new { taskId = task.Id, index = 0, steps = task.Steps }, AutomataJson.Options));
            var frame = await FrameAsync(socket, "event." + AutomataEventNames.RecordingGapRecorded);
            Assert.That(frame, Does.Not.Contain(Secret));
        }

        await Panel.Event("onRecordingState", "false");
        Assert.That(State.Get<RecordingState>(AutomataStatePaths.Recording)!.Steps, Is.Empty);
    }

    private static async Task<string> FrameAsync(WebSocket socket, string method)
    {
        while (true)
        {
            var frame = (await ElectronTestHost.ReceiveAsync(socket, TimeSpan.FromSeconds(10))).Message!;
            if (frame["method"]?.GetValue<string>() == method) return frame.ToJsonString();
        }
    }

    [Test]
    public async Task TheLog_IsReadFromANumber()
    {
        for (var i = 1; i <= PanelState.LogCapacity + 5; i++) await Panel.Log("line " + i);
        var all = Panel.ReadLog(0);
        var tail = Panel.ReadLog(PanelState.LogCapacity + 4);
        Assert.Multiple(() =>
        {
            Assert.That((all.FirstSequence, all.Lines.Count), Is.EqualTo((6L, PanelState.LogCapacity)));
            Assert.That(all.Lines[0], Does.EndWith("line 6"));
            Assert.That(tail.Lines.Single(), Does.EndWith("line " + (PanelState.LogCapacity + 5)));
            Assert.That(Panel.ReadLog(tail.FirstSequence).Lines, Is.Empty);
        });
    }

    [Test]
    public async Task AMessageOfSeveralLines_IsNumberedLineByLine_WithASecretOverABreakTakenOut()
    {
        host.Service<MaskedText>().Learn(["two\nlines"]);
        await Panel.Log("Found 'two\nlines' here\r\nand more");
        await Panel.Log("next");
        var read = Panel.ReadLog(0);
        Assert.That(read.Lines, Has.Count.EqualTo(3));
        Assert.That(read.Lines[0], Does.EndWith($"Found '{MaskedText.Placeholder}' here"));
        Assert.That(read.Lines[1], Is.EqualTo("and more"));
        Assert.That(Panel.ReadLog(2), Has.Property(nameof(LogLines.FirstSequence)).EqualTo(3L).And.Property(nameof(LogLines.LogId)).EqualTo(read.LogId));
    }

    [Test]
    public async Task ASaveInVault_RepublishesTheSettings()
    {
        await host.App.StartAutomataAsync();
        var vault = host.Service<AutomataSettingsStore>().Vault;
        var values = vault.Load();
        values.Theme = AutomataSettings.Themes.Light;
        vault.Save(values);

        var until = DateTime.UtcNow.AddSeconds(15);
        while (State.Get<SettingsState>(AutomataStatePaths.Settings)!.Theme != AutomataTheme.Light)
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(until), "The new theme never showed.");
            await Task.Delay(50);
        }
    }
}
