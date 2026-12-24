using Automata.Contract;
using Automata.Core.Automation.Storage;

namespace Automata.UiHost;

/// <summary>Datasets, exports and imports. The renderer shows the dialogs; each path is one the person chose there.</summary>
public sealed partial class AppMethods
{
    public Task<Done> DatasetsRefreshAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("getDatasets"));

    public Task<Done> DatasetsImportAsync(AutomataDatasetsImportParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendWithFilesAsync("importDataset", parameters.Paths));

    public Task<Done> DatasetsExportAsync(AutomataDatasetsExportParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendWithFilesAsync("exportDataset", [parameters.Path], new { name = parameters.Name }));

    public async Task<AutomataArchiveSuggestNameResult> ArchiveSuggestNameAsync(AutomataArchiveSuggestNameParams parameters, CancellationToken cancellationToken)
    {
        if (parameters is { CollectionId: null, TaskId: null })
            return new AutomataArchiveSuggestNameResult(ArchiveService.SuggestedWorkspaceName());

        var name = parameters.CollectionId is { } collectionId
            ? store.GetCollection(collectionId)?.Name
            : store.GetTask(parameters.TaskId!)?.Name;
        if (name is not null) return new AutomataArchiveSuggestNameResult(ArchiveService.SuggestedZipName(name));

        await panel.Log("⚠ Nothing selected to export.");
        return new AutomataArchiveSuggestNameResult(null);
    }

    public Task<Done> ArchiveExportAsync(AutomataArchiveExportParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendWithFilesAsync("export", [parameters.Path],
            new { collectionId = parameters.CollectionId, taskId = parameters.TaskId }));

    public Task<Done> ArchiveImportAsync(AutomataArchiveImportParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendWithFilesAsync("import", [parameters.Path]));

    public Task<Done> ArchiveExportWorkspaceAsync(AutomataArchiveExportWorkspaceParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendWithFilesAsync("exportWorkspace", [parameters.Path]));
}
