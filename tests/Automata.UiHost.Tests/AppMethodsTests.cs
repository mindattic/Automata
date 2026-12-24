using System.Text.Json;
using Automata.Contract;
using Automata.Core.Automation;
using Automata.Core.Automation.Logging;
using Automata.Core.Automation.Model;
using Automata.Core.Automation.Storage;
using Microsoft.Extensions.DependencyInjection;
using MindAttic.Components.Electron.Host;
using MindAttic.Components.Electron.Host.Testing;

namespace Automata.UiHost.Tests;

/// <summary>Every panel action as a contract call, on a scratch database with no target page and a shell that only
/// notes what it was asked to open.</summary>
public class AppMethodsTests
{
    private const string Secret = "Zx9-made-up-password";
    private static readonly NoParams None = new();
    private static readonly CancellationToken Ct = CancellationToken.None;

    private sealed class NotingShell : IShellActions
    {
        public List<string> Opened { get; } = [];
        public void OpenFolder(string folder) => Opened.Add(folder);
        public void RevealFile(string path) => Opened.Add(path);
        public bool OpenVault(string? setting) { Opened.Add("vault:" + setting); return false; }
    }

    private ElectronTestHost host = null!;
    private AsyncServiceScope scope;
    private NotingShell shell = null!;
    private IAutomataMethods call = null!;
    private CollectionStore store = null!;
    private Collection home = null!;
    private TaskDefinition task = null!;
    private string folder = null!;

    [SetUp]
    public async Task SetUp()
    {
        Isolation.UseNewDatabase();
        shell = new NotingShell();
        host = await ElectronTestHost.StartAsync(build: b =>
        {
            b.AddAutomata();
            b.Services.AddSingleton<IShellActions>(shell);
        });
        await host.App.StartAutomataAsync();
        scope = host.App.Services.CreateAsyncScope();
        call = scope.ServiceProvider.GetRequiredService<IAutomataMethods>();
        store = host.Service<CollectionStore>();
        home = store.CreateCollection("Home");
        task = new TaskDefinition
        {
            CollectionId = home.Id, Name = "Sign in",
            Steps = [new Step { Id = "password", Action = StepAction.TypeText, Label = "Type the password", Value = Secret, Masked = true }],
        };
        store.SaveTask(task);
        folder = Directory.CreateDirectory(Path.Combine(Isolation.Root, Guid.NewGuid().ToString("N"))).FullName;
    }

    [TearDown]
    public async Task TearDown()
    {
        await scope.DisposeAsync();
        await host.DisposeAsync();
    }

    private T State<T>(string path) where T : class => host.Service<IElectronState>().Get<T>(path)!;
    private IReadOnlyList<TaskCollection> Tree => State<CollectionsState>(AutomataStatePaths.Collections).Collections;
    private string Log => string.Join("\n", host.Service<PanelState>().ReadLog(0).Lines);

    [Test]
    public async Task Collections_AreMadeRenamedCopiedAndDeleted()
    {
        await call.CollectionCreateAsync(new("Work"), Ct);
        var work = Tree.Single(c => c.Name == "Work");
        await call.CollectionRenameAsync(new(work.Id, "Job"), Ct);
        await call.CollectionDuplicateAsync(new(home.Id), Ct);
        Assert.That(Tree.Select(c => c.Name), Is.EquivalentTo(new[] { "Home", "Home (2)", "Job" }));
        Assert.That(Tree.Single(c => c.Name == "Home (2)").Tasks, Has.Count.EqualTo(1));

        await call.CollectionDeleteAsync(new(work.Id), Ct);
        Assert.That(Tree.Any(c => c.Id == work.Id), Is.False);
    }

    [Test]
    public async Task ACollectionsSettings_AreReplaced_AndAnEmptyOverrideIsNone()
    {
        await call.CollectionSaveSettingsAsync(new(home.Id, new EngineSettings(SelfHeal: false)), Ct);
        Assert.That(store.GetCollection(home.Id)!.Settings!.SelfHeal, Is.False);
        await call.CollectionSaveSettingsAsync(new(home.Id, new EngineSettings()), Ct);
        Assert.That(store.GetCollection(home.Id)!.Settings, Is.Null);
        await call.CollectionSaveSettingsAsync(new("gone", new EngineSettings()), Ct);
        Assert.That(Log, Does.Contain("⚠ Collection 'gone' not found."));
    }

    [Test]
    public async Task Tasks_AreMadeRenamedMovedCopiedAndDeleted_WithTheSecretKept()
    {
        await call.CollectionCreateAsync(new("Work"), Ct);
        var work = Tree.Single(c => c.Name == "Work");
        await call.TaskCreateAsync(new(work.Id, "New task"), Ct);
        await call.TaskRenameAsync(new(task.Id, "Log in"), Ct);
        await call.TaskMoveAsync(new(task.Id, work.Id), Ct);
        await call.TaskDuplicateAsync(new(task.Id), Ct);

        var tasks = store.LoadTasks(work.Id);
        Assert.That(tasks.Select(t => t.Name), Is.EquivalentTo(new[] { "New task", "Log in", "Log in (2)" }));
        Assert.That(tasks.SelectMany(t => t.Steps).Select(s => s.Value), Is.All.EqualTo(Secret));
        Assert.That(JsonSerializer.Serialize(Tree), Does.Not.Contain(Secret));

        await call.TaskDeleteAsync(new(task.Id), Ct);
        Assert.That(store.GetTask(task.Id), Is.Null);
    }

    [Test]
    public async Task ATaskThatIsGone_IsRefusedInTheLog()
    {
        await call.TaskMoveAsync(new("gone", home.Id), Ct);
        await call.TaskDuplicateAsync(new("gone"), Ct);
        Assert.That(Log, Does.Contain("⚠ Move failed:").And.Contain("⚠ Duplicate failed:"));
    }

    [Test]
    public async Task ASaveThatFails_IsALogLineWithoutTheSecret()
    {
        var sent = host.Service<TaskConverter>().ToContract(task);
        await call.TaskSaveAsync(new(sent with { CollectionId = Secret }), Ct);
        Assert.That(Log, Does.Contain("Control panel message 'saveTask' failed").And.Not.Contain(Secret));
        Assert.That(store.GetTask(task.Id)!.Steps[0].Value, Is.EqualTo(Secret));
    }

    [Test]
    public async Task WithNoPage_RunsRecordingsAndPicksAreRefusedAsInWpf()
    {
        await call.TaskRunAsync(new(task.Id, false), Ct);
        await call.RecordingStartAtGapAsync(new(task.Id, null, long.MaxValue, null), Ct);
        await call.RecordingStartAsync(None, Ct);
        await call.HarvestPickAsync(new(HarvestPickMode.Field, null), Ct);
        await call.HarvestCancelPickAsync(None, Ct);
        await call.AiRunAsync(new("Find the price"), Ct);
        await call.CollectionRunAsync(new("gone", false), Ct);
        await call.RunContinueAsync(None, Ct);
        await call.RunCancelAsync(None, Ct);
        await call.AiCancelAsync(None, Ct);
        await call.RecordingStopAsync(new(null, null, null), Ct);

        Assert.That(Log, Does.Contain("⚠ Target browser isn't ready yet.")
            .And.Contain("⚠ Target browser isn't ready yet — can't record.")
            .And.Contain("⚠ The browser pane isn't ready yet")
            .And.Contain("⚠ Target browser pane isn't ready yet")
            .And.Contain("⚠ Collection 'gone' not found.")
            .And.Contain("Recording stopped — nothing was captured."));
        Assert.That(Log, Does.Not.Contain("failed:"));
        Assert.That(State<RunState>(AutomataStatePaths.Run).Running, Is.False);
    }

    [Test]
    public async Task ADraft_IsCompiledAndInserted_AndABrokenOneStays()
    {
        const string feature = "Feature: Shop\n\n  Scenario: Look\n    Given I open \"https://example.test\"\n";
        await call.FlowDraftAsync(new(" "), Ct);
        Assert.That(State<FlowState>(AutomataStatePaths.Flow).Drafting, Is.False);

        await call.FlowCompileAsync(new("nonsense"), Ct);
        await call.FlowInsertAsync(None, Ct);
        Assert.That(State<FlowState>(AutomataStatePaths.Flow).Draft, Is.Not.Null);
        Assert.That(Log, Does.Contain("⚠ Describe what the task should do first."));

        await call.FlowCompileAsync(new(feature), Ct);
        Assert.That(State<FlowState>(AutomataStatePaths.Flow).Draft!.CanInsert, Is.True);
        await call.FlowInsertAsync(None, Ct);
        Assert.That(State<FlowState>(AutomataStatePaths.Flow).Draft, Is.Null);
        Assert.That(Tree.Select(c => c.Name), Does.Contain("Shop"));
    }

    [Test]
    public async Task AScheduleEntry_IsRefusedWithTheControllersWords_ThenSavedAndRemoved()
    {
        ScheduleEdit Entry(long seconds) => new("Hourly", true, ScheduleTarget.Task, task.Id,
            [new ScheduleTrigger("t", ScheduleTriggerKind.Interval, true, ScheduleRequiredOutcome.Succeeded, ScheduleCatchUp.Skip, IntervalSeconds: seconds)]);

        var refused = await call.ScheduleSaveAsync(new(Entry(5)), Ct);
        Assert.That(refused.Error, Is.EqualTo("An interval needs to be at least one minute."));
        Assert.That((await call.ScheduleSaveAsync(new(Entry(3600)), Ct)).Error, Is.Null);

        var saved = State<ScheduleState>(AutomataStatePaths.Schedule).Entries.Single();
        await call.ScheduleDeleteAsync(new(saved.Id), Ct);
        await call.ScheduleDeleteAsync(new(saved.Id), Ct);
        await call.ScheduleRefreshAsync(None, Ct);
        Assert.That(State<ScheduleState>(AutomataStatePaths.Schedule).Entries, Is.Empty);
        Assert.That(Log, Does.Contain("Removed schedule 'Hourly'.").And.Contain($"⚠ No schedule entry '{saved.Id}' to remove."));
    }

    [Test]
    public async Task Datasets_ComeInAndGoOutByTheChosenPath()
    {
        var file = Path.Combine(folder, "items.csv");
        File.WriteAllText(file, "sku\r\nA1\r\n");
        await call.DatasetsImportAsync(new([file]), Ct);
        await call.DatasetsRefreshAsync(None, Ct);
        Assert.That(State<DatasetsState>(AutomataStatePaths.Datasets).Datasets.Select(d => (d.Name, d.Rows)), Is.EqualTo(new[] { ("items.csv", 1L) }));

        var copy = Path.Combine(folder, "copy.csv");
        await call.DatasetsExportAsync(new("items.csv", copy), Ct);
        Assert.That(File.ReadAllText(copy), Does.Contain("A1"));
    }

    [TestCase("task.automata.zip")]
    [TestCase("task.automata.json")]
    public async Task AnExportedTask_ComesBackBesideTheOneItCameFrom(string name)
    {
        var file = Path.Combine(folder, name);
        await call.ArchiveExportAsync(new(null, task.Id, file), Ct);
        await call.ArchiveImportAsync(new(file), Ct);

        var imported = Tree.Single(c => c.Name == ArchiveService.ImportedCollectionName).Tasks.Single();
        Assert.That(imported.Id, Is.Not.EqualTo(task.Id));
        Assert.That(store.GetTask(task.Id)!.Steps[0].Value, Is.EqualTo(Secret));
        // As in WPF, the file holds what the masked step types, or the imported task could not run.
        Assert.That(store.GetTask(imported.Id)!.Steps[0].Value, Is.EqualTo(Secret));
        Assert.That(JsonSerializer.Serialize(Tree) + Log, Does.Not.Contain(Secret));
    }

    [Test]
    public async Task TheWorkspace_IsExportedToOneFile()
    {
        var file = Path.Combine(folder, "all.automata.json");
        await call.ArchiveExportWorkspaceAsync(new(file), Ct);
        Assert.That(ArchiveService.IsAutomataJson(File.ReadAllText(file)), Is.True);
    }

    [Test]
    public async Task APathThatIsNotFull_IsRefused()
    {
        await call.ArchiveExportAsync(new(null, task.Id, "task.automata.zip"), Ct);
        await call.ArchiveImportAsync(new(""), Ct);
        Assert.That(File.Exists("task.automata.zip"), Is.False);
        Assert.That(Log, Does.Contain("⚠ 'task.automata.zip' is not a full path"));
    }

    [Test]
    public async Task TheSuggestedName_IsWhatWpfSuggests()
    {
        async Task<string?> Name(string? collection, string? one) => (await call.ArchiveSuggestNameAsync(new(collection, one), Ct)).FileName;
        Assert.That(await Name(home.Id, null), Is.EqualTo("home.automata.zip"));
        Assert.That(await Name(null, task.Id), Is.EqualTo("sign-in.automata.zip"));
        Assert.That(await Name(null, null), Is.EqualTo(ArchiveService.SuggestedWorkspaceName()));
        Assert.That(await Name(null, "gone"), Is.Null);
        Assert.That(Log, Does.Contain("⚠ Nothing selected to export."));
    }

    [Test]
    public async Task Examples_AreAddedByTheFirstRefresh_SurveyedAndPutBack()
    {
        await call.CollectionsRefreshAsync(None, Ct);
        await call.DemosSurveyAsync(None, Ct);
        await call.DemosRegenerateAsync(None, Ct);
        Assert.That(State<CollectionsState>(AutomataStatePaths.Collections).DemoCollectionId, Is.Not.Null);
        Assert.That(State<DemosState>(AutomataStatePaths.Demos).Items.Select(i => i.State), Is.All.EqualTo(DemoStatus.Current));
        Assert.That(Log, Does.Contain("Examples"));
    }

    [Test]
    public async Task VaultAndTheDataFolder_AreOpenedByTheShell()
    {
        await call.SettingsOpenVaultAsync(new("provider"), Ct);
        await call.SettingsOpenDataFolderAsync(None, Ct);
        await call.RunsRefreshAsync(None, Ct);
        await call.RunsOpenLogsAsync(None, Ct);
        Assert.That(shell.Opened, Is.EqualTo(new[] { "vault:provider", store.Database.DatabasePath, RunLogWriter.DefaultRoot }));
        Assert.That(Log, Does.Contain("⚠ MindAttic Vault isn't installed"));
    }

    [Test]
    public async Task TheLayout_KeepsWhatIsLeftOut()
    {
        await call.SettingsSaveLayoutAsync(new(SidebarWidth: 512), Ct);
        await call.SettingsSaveLayoutAsync(new(PanelDetached: true, PanelWindow: new(600, 800, -20, 30)), Ct);
        await call.SettingsSaveLayoutAsync(new(SidebarWidth: 0, PanelWindow: new(0, 0)), Ct);
        var shown = State<SettingsState>(AutomataStatePaths.Settings);
        Assert.That((shown.SidebarWidth, shown.PanelDetached, shown.PanelWindow),
            Is.EqualTo((512d, true, new SidebarWindowBounds(600, 800, -20, 30))));
    }

    [Test]
    public async Task ALineTheRendererLogs_LosesTheSecret()
    {
        await call.LogWriteAsync(new($"⚠ refused {Secret}"), Ct);
        Assert.That(Log, Does.Contain("⚠ refused ").And.Not.Contain(Secret));
    }
}
