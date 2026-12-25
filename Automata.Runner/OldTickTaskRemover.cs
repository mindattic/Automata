using System.Diagnostics;
using Automata.Core.Automation.Scheduling;

namespace Automata.Runner;

/// <summary>Deletes <see cref="OldTickTask"/> by shelling out to <c>schtasks.exe</c>.</summary>
public sealed class OldTickTaskRemover : IOldTickTaskRemover
{
    public async Task<RemovalResult> RemoveAsync(CancellationToken ct)
    {
        var tick = await RunAsync(OldTickTask.DeleteArguments, ct);

        // Most machines never had the logon task, so only the tick task's failure is reported.
        var logon = await RunAsync(OldTickTask.DeleteLogonArguments, ct);

        return tick.Succeeded && logon.Succeeded
            ? RemovalResult.Ok($"{tick.Report}{Environment.NewLine}{logon.Report}")
            : tick;
    }

    private static async Task<RemovalResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var info = new ProcessStartInfo("schtasks.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);

        using var process = Process.Start(info)
            ?? throw new InvalidOperationException("could not start schtasks.exe");

        // Both streams are drained concurrently: reading one to completion before the other can
        // deadlock when the child fills the pipe it is not being read from.
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        var text = ((await stdout) + (await stderr)).Trim();
        return process.ExitCode == 0
            ? RemovalResult.Ok(text)
            : RemovalResult.Failed($"schtasks failed ({process.ExitCode}): {text}");
    }
}
