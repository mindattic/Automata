using Automata.Contract;

namespace Automata.UiHost;

/// <summary>Steps drafted from a description, and the schedule.</summary>
public sealed partial class AppMethods
{
    public Task<Done> FlowDraftAsync(AutomataFlowDraftParams parameters, CancellationToken cancellationToken)
    {
        // Without a description the controller only refuses, and nothing would ever end the drafting.
        if (!string.IsNullOrWhiteSpace(parameters.Description)) panel.Drafting();
        return Told(calls.SendAsync("draftFlow", () => new { description = parameters.Description }));
    }

    public Task<Done> FlowCompileAsync(AutomataFlowCompileParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("compileFlow", () => new { featureText = parameters.FeatureText }));

    public async Task<Done> FlowInsertAsync(NoParams parameters, CancellationToken cancellationToken)
    {
        await calls.SendAsync("insertFlow");
        // One the controller refused is still there to be edited.
        if (!controller.HasDraft) panel.DraftGone();
        return new Done();
    }

    public async Task<AutomataScheduleSaveResult> ScheduleSaveAsync(AutomataScheduleSaveParams parameters, CancellationToken cancellationToken)
    {
        string? failure = null;
        var refused = await panel.ScheduleErrorOf(async () =>
            failure = await calls.SendAsync("saveScheduleEntry", () => new { entry = parameters.Entry }));
        return new AutomataScheduleSaveResult(refused ?? failure);
    }

    public Task<Done> ScheduleDeleteAsync(AutomataScheduleDeleteParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("deleteScheduleEntry", () => new { id = parameters.EntryId }));

    public Task<Done> ScheduleRefreshAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("getSchedule"));
}
