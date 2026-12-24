using Automata.Contract;
using Automata.Core.Automation;
using Automata.Core.Automation.Storage;

namespace Automata.UiHost;

/// <summary>
/// The contract's methods (contract.ts in the Electron app), one file per group of nouns. Nearly all are the WPF panel's
/// messages, handed on by <see cref="PanelCalls"/>; steps cross only through <see cref="TaskConverter"/>. The page
/// they run on is <see cref="TargetPage"/>.
/// </summary>
public sealed partial class AppMethods(
    PanelCalls calls, AutomationController controller, AiRunService aiRun, CollectionStore store,
    AutomataSettingsStore settings, TaskConverter tasks, PanelState panel, TargetPage target) : IAutomataMethods
{
    /// <summary>A command has nothing to answer: what it changed arrives as state, and why it failed as a log line.</summary>
    private static async Task<Done> Told(Task<string?> call)
    {
        await call;
        return new Done();
    }

    public async Task<AutomataTargetAttachResult> TargetAttachAsync(AutomataTargetAttachParams parameters, CancellationToken cancellationToken) =>
        new(await target.AttachAsync(parameters.TargetId, parameters.DebugPort));

    public Task<LogLines> LogReadAsync(AutomataLogReadParams parameters, CancellationToken cancellationToken) =>
        Task.FromResult(panel.ReadLog(parameters.After));

    public async Task<Done> LogWriteAsync(AutomataLogWriteParams parameters, CancellationToken cancellationToken)
    {
        await panel.Log(parameters.Line);
        return new Done();
    }
}
