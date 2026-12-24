using System.Text.Json;
using Automata.Contract;
using Automata.Core.Automation.Model;

namespace Automata.UiHost;

/// <summary>Collections, their tasks and the generated examples.</summary>
public sealed partial class AppMethods
{
    public Task<Done> CollectionsRefreshAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("getState"));

    public Task<Done> CollectionCreateAsync(AutomataCollectionCreateParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("createCollection", () => new { name = parameters.Name }));

    public Task<Done> CollectionRenameAsync(AutomataCollectionRenameParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("renameCollection", () => new { id = parameters.CollectionId, name = parameters.Name }));

    public Task<Done> CollectionDuplicateAsync(CollectionRef parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("duplicateCollection", () => new { id = parameters.CollectionId }));

    public Task<Done> CollectionDeleteAsync(CollectionRef parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("deleteCollection", () => new { id = parameters.CollectionId }));

    public Task<Done> CollectionSaveSettingsAsync(AutomataCollectionSaveSettingsParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("saveCollectionSettings", () => new { id = parameters.CollectionId, settings = parameters.Settings }));

    public Task<Done> TaskCreateAsync(AutomataTaskCreateParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("createTask", () => new { collectionId = parameters.CollectionId, name = parameters.Name }));

    public Task<Done> TaskSaveAsync(AutomataTaskSaveParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("saveTask", () => new
        {
            // A withheld field keeps what is stored now, not what was there when the renderer was sent the task.
            task = JsonSerializer.SerializeToNode(
                tasks.ToCore(parameters.Task, store.GetTask(parameters.Task.Id)), AutomataJson.Options),
        }));

    public Task<Done> TaskRenameAsync(AutomataTaskRenameParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("renameTask", () => new { id = parameters.TaskId, name = parameters.Name }));

    public Task<Done> TaskMoveAsync(AutomataTaskMoveParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("moveTask", () => new { taskId = parameters.TaskId, toCollectionId = parameters.ToCollectionId }));

    public Task<Done> TaskDuplicateAsync(TaskRef parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("duplicateTask", () => new { id = parameters.TaskId }));

    public Task<Done> TaskDeleteAsync(TaskRef parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("deleteTask", () => new { id = parameters.TaskId }));

    public Task<AutomataTaskFeatureResult> TaskFeatureAsync(TaskRef parameters, CancellationToken cancellationToken)
    {
        var task = store.GetTask(parameters.TaskId);
        var collection = task is null ? null : store.GetCollection(task.CollectionId);
        return Task.FromResult(new AutomataTaskFeatureResult(
            task is null || collection is null ? null : tasks.Feature(collection, task)));
    }

    public Task<Done> DemosSurveyAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("surveyDemos"));

    public Task<Done> DemosRegenerateAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("regenerateDemos"));
}
