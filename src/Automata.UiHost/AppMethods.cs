using System.Text.Json;
using System.Text.Json.Nodes;
using Automata.Contract;
using Automata.Core.Automation;
using Automata.Core.Automation.Model;
using Automata.Core.Automation.Storage;

namespace Automata.UiHost;

/// <summary>The contract's methods (contract.ts in the Electron app). The panel's other actions arrive with AUT-T122
/// and the target page with AUT-T123; until then a call fails saying so.</summary>
public sealed class AppMethods(
    AutomationController controller, CollectionStore store, TaskConverter tasks, PanelState panel) : IAutomataMethods
{
    public Task<Done> CollectionCreateAsync(AutomataCollectionCreateParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("CollectionCreate is not built yet.");

    public Task<Done> CollectionRenameAsync(AutomataCollectionRenameParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("CollectionRename is not built yet.");

    public Task<Done> CollectionDuplicateAsync(CollectionRef parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("CollectionDuplicate is not built yet.");

    public Task<Done> CollectionDeleteAsync(CollectionRef parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("CollectionDelete is not built yet.");

    public Task<Done> CollectionSaveSettingsAsync(AutomataCollectionSaveSettingsParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("CollectionSaveSettings is not built yet.");

    public Task<Done> CollectionRunAsync(AutomataCollectionRunParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("CollectionRun is not built yet.");

    public Task<Done> TaskCreateAsync(AutomataTaskCreateParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("TaskCreate is not built yet.");

    public async Task<Done> TaskSaveAsync(AutomataTaskSaveParams parameters, CancellationToken cancellationToken)
    {
        // A withheld field keeps what is stored now, not what was there when the renderer was sent the task.
        var task = tasks.ToCore(parameters.Task, store.GetTask(parameters.Task.Id));
        await controller.TryHandlePanelMessageAsync("saveTask", new JsonObject
        {
            ["task"] = JsonSerializer.SerializeToNode(task, AutomataJson.Options),
        });
        return new Done();
    }

    public Task<Done> TaskRenameAsync(AutomataTaskRenameParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("TaskRename is not built yet.");

    public Task<Done> TaskMoveAsync(AutomataTaskMoveParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("TaskMove is not built yet.");

    public Task<Done> TaskDuplicateAsync(TaskRef parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("TaskDuplicate is not built yet.");

    public Task<Done> TaskDeleteAsync(TaskRef parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("TaskDelete is not built yet.");

    public Task<Done> TaskRunAsync(AutomataTaskRunParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("TaskRun is not built yet.");

    public Task<AutomataTaskFeatureResult> TaskFeatureAsync(TaskRef parameters, CancellationToken cancellationToken)
    {
        var task = store.GetTask(parameters.TaskId);
        var collection = task is null ? null : store.GetCollection(task.CollectionId);
        return Task.FromResult(new AutomataTaskFeatureResult(
            task is null || collection is null ? null : tasks.Feature(collection, task)));
    }

    public Task<Done> RunContinueAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("RunContinue is not built yet.");

    public Task<Done> RunCancelAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("RunCancel is not built yet.");

    public Task<Done> AiRunAsync(AutomataAiRunParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("AiRun is not built yet.");

    public Task<Done> AiCancelAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("AiCancel is not built yet.");

    public Task<Done> RecordingStartAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("RecordingStart is not built yet.");

    public Task<Done> RecordingStartAtGapAsync(AutomataRecordingStartAtGapParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("RecordingStartAtGap is not built yet.");

    public Task<Done> RecordingStopAsync(AutomataRecordingStopParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("RecordingStop is not built yet.");

    public Task<Done> HarvestPickAsync(AutomataHarvestPickParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("HarvestPick is not built yet.");

    public Task<Done> HarvestCancelPickAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("HarvestCancelPick is not built yet.");

    public Task<Done> FlowDraftAsync(AutomataFlowDraftParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("FlowDraft is not built yet.");

    public Task<Done> FlowCompileAsync(AutomataFlowCompileParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("FlowCompile is not built yet.");

    public Task<Done> FlowInsertAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("FlowInsert is not built yet.");

    public Task<AutomataScheduleSaveResult> ScheduleSaveAsync(AutomataScheduleSaveParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("ScheduleSave is not built yet.");

    public Task<Done> ScheduleDeleteAsync(AutomataScheduleDeleteParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("ScheduleDelete is not built yet.");

    public Task<Done> ScheduleRefreshAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("ScheduleRefresh is not built yet.");

    public Task<Done> RunsRefreshAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("RunsRefresh is not built yet.");

    public Task<Done> RunsOpenLogsAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("RunsOpenLogs is not built yet.");

    public Task<Done> DatasetsRefreshAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("DatasetsRefresh is not built yet.");

    public Task<Done> DatasetsImportAsync(AutomataDatasetsImportParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("DatasetsImport is not built yet.");

    public Task<Done> DatasetsExportAsync(AutomataDatasetsExportParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("DatasetsExport is not built yet.");

    public Task<AutomataArchiveSuggestNameResult> ArchiveSuggestNameAsync(AutomataArchiveSuggestNameParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("ArchiveSuggestName is not built yet.");

    public Task<Done> ArchiveExportAsync(AutomataArchiveExportParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("ArchiveExport is not built yet.");

    public Task<Done> ArchiveImportAsync(AutomataArchiveImportParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("ArchiveImport is not built yet.");

    public Task<Done> ArchiveExportWorkspaceAsync(AutomataArchiveExportWorkspaceParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("ArchiveExportWorkspace is not built yet.");

    public Task<Done> CollectionsRefreshAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("CollectionsRefresh is not built yet.");

    public Task<Done> DemosSurveyAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("DemosSurvey is not built yet.");

    public Task<Done> DemosRegenerateAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("DemosRegenerate is not built yet.");

    public Task<Done> SettingsOpenVaultAsync(AutomataSettingsOpenVaultParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("SettingsOpenVault is not built yet.");

    public Task<Done> SettingsOpenDataFolderAsync(NoParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("SettingsOpenDataFolder is not built yet.");

    public Task<Done> SettingsSaveLayoutAsync(AutomataSettingsSaveLayoutParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("SettingsSaveLayout is not built yet.");

    public Task<AutomataTargetAttachResult> TargetAttachAsync(AutomataTargetAttachParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("TargetAttach is not built yet.");

    public Task<LogLines> LogReadAsync(AutomataLogReadParams parameters, CancellationToken cancellationToken) =>
        Task.FromResult(panel.ReadLog(parameters.After));

    public Task<Done> LogWriteAsync(AutomataLogWriteParams parameters, CancellationToken cancellationToken) =>
        throw new NotImplementedException("LogWrite is not built yet.");
}
