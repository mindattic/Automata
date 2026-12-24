using Automata.Contract;

namespace Automata.UiHost;

/// <summary>Running, recording and picking on the target page, and the history of runs.</summary>
public sealed partial class AppMethods
{
    public Task<Done> CollectionRunAsync(AutomataCollectionRunParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("runCollection", () => new { collectionId = parameters.CollectionId, allowRepair = parameters.AllowRepair }));

    public Task<Done> TaskRunAsync(AutomataTaskRunParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("runTask", () => new { taskId = parameters.TaskId, allowRepair = parameters.AllowRepair }));

    public Task<Done> RunContinueAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("continueRun"));

    public Task<Done> RunCancelAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("cancelRun"));

    public Task<Done> AiRunAsync(AutomataAiRunParams parameters, CancellationToken cancellationToken) =>
        Told(calls.RunAsync("run", () =>
        {
            _ = aiRun.RunTaskAsync(parameters.Instruction);
            return Task.CompletedTask;
        }));

    public Task<Done> AiCancelAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.RunAsync("cancel", aiRun.CancelAsync));

    public Task<Done> RecordingStartAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("record"));

    public Task<Done> RecordingStartAtGapAsync(AutomataRecordingStartAtGapParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("recordAtGap", () => new
        {
            taskId = parameters.TaskId,
            parentStepId = parameters.ParentStepId,
            index = (int)Math.Clamp(parameters.Index, 0, int.MaxValue),
            nextStepId = parameters.NextStepId,
        }));

    public Task<Done> RecordingStopAsync(AutomataRecordingStopParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("stopRecord", () => new { taskId = parameters.TaskId, collectionId = parameters.CollectionId, name = parameters.Name }));

    public Task<Done> HarvestPickAsync(AutomataHarvestPickParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("pickHarvest", () => new { mode = parameters.Mode, itemSelector = parameters.ItemSelector }));

    public Task<Done> HarvestCancelPickAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("cancelHarvestPick"));

    public Task<Done> RunsRefreshAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("getRuns"));

    public Task<Done> RunsOpenLogsAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("openRuns"));
}
