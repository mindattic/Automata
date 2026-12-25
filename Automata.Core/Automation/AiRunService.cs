using System.Text.Json.Nodes;
using Automata.Core.Operator;

namespace Automata.Core.Automation;

/// <summary>
/// The panel's free-text run: a plain-English task the AI loop carries out on the target page. Also
/// answers the two questions that span it and the controller's recordings and replays: what one
/// Cancel stops, and whether the person may navigate the page by hand right now.
/// </summary>
public sealed class AiRunService(
    BrowserOperatorService operatorService, AutomationController controller, AutomationHost host)
{
    private CancellationTokenSource? runCts;

    /// <summary>
    /// Why the target page's Back/Forward/Reload/typed-navigate/Home are locked, or null when they
    /// aren't. Recording, a replay and the AI loop all lock them, since nothing else prevents a
    /// stray navigation from polluting a recording or racing an in-flight step.
    /// </summary>
    public string? NavigationBlockReason =>
        controller.IsBusy ? "Navigation is locked while recording or a run is active."
        : runCts is not null ? "Navigation is locked while the AI loop is running."
        : null;

    /// <summary>Cancels whichever run is live: the AI loop and/or a task replay. The panel shares
    /// one Cancel between them.</summary>
    public async Task CancelAsync()
    {
        runCts?.Cancel();
        await controller.TryHandlePanelMessageAsync("cancelRun", new JsonObject());
    }

    public async Task RunTaskAsync(string task)
    {
        var panel = host.Panel;
        var surface = host.TargetSurface();
        if (surface == null)
        {
            await panel.Log("⚠ Target browser pane isn't ready yet — wait for it to finish loading and try again.");
            return;
        }
        if (string.IsNullOrWhiteSpace(task))
        {
            await panel.Log("⚠ Nothing to run — type an instruction first.");
            return;
        }
        if (runCts is not null)
        {
            await panel.Log("⚠ A run is already in progress — wait for it to finish or cancel it first.");
            return;
        }

        var cts = new CancellationTokenSource();
        runCts = cts;
        await panel.RunState(true);

        var ctx = new BrowserOperatorContext { Browser = surface };

        await panel.Log($"Starting: {task}");
        try
        {
            await foreach (var evt in operatorService.RunAsync(SystemPrompt, task, ctx, cancel: cts.Token))
                await panel.Log(FormatEvent(evt));
        }
        catch (OperationCanceledException)
        {
            await panel.Log("Cancelled.");
        }
        catch (Exception ex)
        {
            await panel.Log($"Unexpected failure — {ex.Message}");
        }
        finally
        {
            // Cleared, or NavigationBlockReason keeps reporting "the AI loop is running" — and
            // the address bar stays locked — for the rest of the session after the first run.
            if (ReferenceEquals(runCts, cts)) runCts = null;
            cts.Dispose();
        }

        await panel.Log("Run finished.");
        await panel.RunState(false);
    }

    private const string SystemPrompt = """
        You are operating a live browser pane to accomplish a plain-English task. You have tools,
        not raw DOM access — use get_page_status first to see where you are, then act with
        click_button, set_field, type_into_field, select_form_option, check_checkbox, or
        upload_file as the task requires. Call get_page_status again after any action that might
        change or navigate the page, and wait for isProcessing to clear before trusting a form's
        state. Use log_note for anything worth telling the user that isn't captured by another
        tool's own result. When you're done, reply with a short final text summary of what
        happened (and any data you were asked to extract).
        """;

    private static string FormatEvent(OperatorEvent evt) => evt switch
    {
        OperatorEvent.AssistantText t => t.Text,
        OperatorEvent.ToolStarted s => $"→ {s.Name}({Truncate(s.ArgsJson, 120)})",
        OperatorEvent.ToolCompleted c => $"{(c.IsError ? "✗" : "✓")} {c.Name} → {Truncate(c.ResultJson, 160)}",
        OperatorEvent.Error e => $"⚠ {e.Message}",
        OperatorEvent.Info i => i.Message,
        _ => evt.ToString() ?? "",
    };

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
