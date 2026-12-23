namespace Automata.Core.Automation;

/// <summary>
/// Everything the panel controller pushes to whatever is showing the panel, so it knows nothing
/// about how it is drawn. <c>name</c> is the panel's handler name (<c>onState</c>,
/// <c>onStepEvent</c>, …) and <c>json</c> its one argument, already serialized.
/// </summary>
public interface IPanelSink
{
    /// <summary>A line for the panel's log.</summary>
    Task Log(string line);

    /// <summary>Whether a run is active.</summary>
    Task RunState(bool running);

    /// <summary>Data for the panel to show: a snapshot, a draft, a pick, a recording.</summary>
    Task Result(string name, string json);

    /// <summary>Something that just happened: recording started or stopped, a step's status.</summary>
    Task Event(string name, string? json = null);
}
