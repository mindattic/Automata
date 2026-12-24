using System.Text.Json;
using System.Text.Json.Nodes;
using Automata.Core.Automation;

namespace Automata.UiHost;

/// <summary>
/// Hands the contract's calls to the controller as the panel's messages, under the names and with the refusals the WPF
/// window has. As there, a call that fails is a line in the log, with what masked steps type taken out.
/// </summary>
public sealed class PanelCalls(AutomationController controller, PanelState panel, MaskedText masked, ChosenPaths files)
{
    private readonly Lock starting = new();

    /// <summary>Sends one message; null when it was handled, or the line that says why it failed.</summary>
    /// <param name="message">Builds the message's fields, inside the same guard.</param>
    public Task<string?> SendAsync(string action, Func<object>? message = null) =>
        RunAsync(action, () => controller.TryHandlePanelMessageAsync(
            action, message is null ? new JsonObject() : JsonSerializer.SerializeToNode(message())!));

    /// <summary>As <see cref="SendAsync"/>, for an action that asks for files.</summary>
    /// <param name="paths">What the person chose in the renderer's dialog: always full paths.</param>
    public async Task<string?> SendWithFilesAsync(string action, IReadOnlyList<string> paths, object? message = null)
    {
        if (paths.FirstOrDefault(p => !Path.IsPathFullyQualified(p)) is { } partial)
        {
            await panel.Log($"⚠ '{partial}' is not a full path; choose the file in the dialog.");
            return null;
        }
        files.Choose(paths);
        return await SendAsync(action, message is null ? null : () => message);
    }

    /// <summary>
    /// The WPF window's messages all start on its one thread, so "is a run already active?" can't be asked twice before
    /// either answer counts. Here calls arrive side by side: each keeps the others out until its first wait.
    /// </summary>
    public async Task<string?> RunAsync(string action, Func<Task> start)
    {
        try
        {
            Task started;
            lock (starting) started = start();
            await started;
            return null;
        }
        catch (Exception ex)
        {
            var line = masked.Redact($"⚠ Control panel message '{action}' failed: {ex.Message}");
            await panel.Log(line);
            return line;
        }
    }
}
