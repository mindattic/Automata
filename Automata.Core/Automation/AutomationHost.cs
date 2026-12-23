using Automata.Core.Automation.Storage;
using AutoWebNav;

namespace Automata.Core.Automation;

/// <summary>
/// What an app showing the panel supplies to <see cref="AutomationController"/> and
/// <see cref="AiRunService"/>. Register one in the container beside <c>AddAutomataCore</c>; an app
/// with no panel (the headless runner) registers none and never resolves either.
/// </summary>
/// <param name="Panel">Where log lines, run state and data for the panel go.</param>
/// <param name="Files">The app's open and save dialogs.</param>
/// <param name="Shell">What opens folders and Vault on the desktop.</param>
/// <param name="TargetSurface">The page being driven, or null until that pane is ready.</param>
/// <param name="ParseRecorderEvent">
/// Turns one message the injected recorder posted (as JSON) into an event, or null when it isn't
/// one. AutoWebNav keeps its parser with the browser it wraps, so the app passes it in.
/// </param>
/// <param name="StartupImport">What the one-time legacy import did on this launch, for the panel's
/// log; null when the app ran none.</param>
public sealed record AutomationHost(
    IPanelSink Panel,
    IFilePicker Files,
    IShellActions Shell,
    Func<IBrowserSurface?> TargetSurface,
    Func<string, RecorderEvent?> ParseRecorderEvent,
    LegacyImportReport? StartupImport = null);
