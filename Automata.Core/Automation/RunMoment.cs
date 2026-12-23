namespace Automata.Core.Automation;

/// <summary>Something in a run worth a host's attention, such as a screenshot of the failure.</summary>
/// <param name="Name"><c>step-failed</c>, <c>run-passed</c> or <c>run-failed</c>.</param>
/// <param name="Data">What it was about: the task, and the step and message or the summary.</param>
public sealed record RunMoment(string Name, IReadOnlyDictionary<string, string?> Data);
