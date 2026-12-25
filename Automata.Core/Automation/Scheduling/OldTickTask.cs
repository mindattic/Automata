namespace Automata.Core.Automation.Scheduling;

/// <summary>
/// The scheduled tasks earlier versions of <c>automata-runner install</c> registered. Automata
/// registers nothing any more: MindAttic.Scheduler's <c>Automata.Tick</c> job runs
/// <c>automata-runner tick</c>. A machine that still has an old task ticks an extra time, so
/// <c>automata-runner uninstall</c> removes them, by these exact names and no other.
/// </summary>
public static class OldTickTask
{
    public const string Name = @"MindAttic\Automata\MindAttic.Automata.Tick";

    /// <summary>A separate at-logon task that still earlier versions registered beside the tick.</summary>
    public const string LogonName = "MindAttic.Automata.Logon";

    /// <summary>The <c>schtasks.exe</c> arguments that delete <see cref="Name"/>.</summary>
    public static IReadOnlyList<string> DeleteArguments { get; } = ["/Delete", "/F", "/TN", Name];

    /// <summary>The <c>schtasks.exe</c> arguments that delete <see cref="LogonName"/>.</summary>
    public static IReadOnlyList<string> DeleteLogonArguments { get; } = ["/Delete", "/F", "/TN", LogonName];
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
