namespace Automata.Core.Automation.Scheduling;

/// <summary>
/// The scheduled task earlier versions of <c>automata-runner install</c> registered. Automata
/// registers nothing any more: MindAttic.Scheduler's <c>Automata.Tick</c> job runs
/// <c>automata-runner tick</c>. A machine that still has the old task ticks twice, so
/// <c>automata-runner uninstall</c> removes it, by this exact name and no other.
/// </summary>
public static class OldTickTask
{
    public const string Name = @"MindAttic\Automata\MindAttic.Automata.Tick";

    /// <summary>The <c>schtasks.exe</c> arguments that delete it.</summary>
    public static IReadOnlyList<string> DeleteArguments { get; } = ["/Delete", "/F", "/TN", Name];
}

/// <summary>What a removal attempt did, in the operating system's own words, and whether it took.</summary>
public readonly record struct RemovalResult(bool Succeeded, string Report)
{
    public static RemovalResult Ok(string report) => new(true, report);

    public static RemovalResult Failed(string report) => new(false, report);
}

/// <summary>
/// Removes <see cref="OldTickTask"/>. Behind an interface so the CLI stays testable: the real
/// implementation shells out to <c>schtasks.exe</c> and lives in the runner, which is Windows-only.
/// </summary>
public interface IOldTickTaskRemover
{
    Task<RemovalResult> RemoveAsync(CancellationToken ct);
}
