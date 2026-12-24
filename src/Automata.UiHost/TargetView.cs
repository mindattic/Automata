using System.Net.WebSockets;
using System.Text.Json.Nodes;
using AutoWebNav;

namespace Automata.UiHost;

/// <summary>
/// The page of one target view, attached to over the app's DevTools port on 127.0.0.1 by the target id Main reported and
/// by nothing else. When that page closes every call on <see cref="Surface"/> fails, so a run can never carry on in a
/// page that replaced it.
/// <para>
/// Main answers the page's alerts, confirms and leave-page questions (<c>dialogs: "accept"</c>); nothing here does.
/// </para>
/// </summary>
internal sealed class TargetView : IDisposable
{
    /// <summary>What AutoWebNav's page scripts post to when there is no WebView2 (frames.js).</summary>
    private const string RecorderBinding = "__awnHostPost";
    /// <summary>Has the page-side recorder capture without anyone pressing Record.</summary>
    private const string SessionFlag = "window.__awnSessionRecording = true;";

    private readonly CdpConnection page;
    private readonly CdpBrowserSurface surface;

    private TargetView(CdpConnection page, CdpBrowserSurface surface)
    {
        this.page = page;
        this.surface = surface;
    }

    /// <summary>What a view tells its owner. Called on the connection's read loop, in the order things happened, so none
    /// may wait for the page.</summary>
    /// <param name="Posted">Something a script on the page posted, the recorder's or any other.</param>
    /// <param name="Navigated">The page's new address, also for a move within the document.</param>
    /// <param name="Loaded">A page finished loading, or failed to; its address.</param>
    public sealed record Events(Action<string> Posted, Action<string> Navigated, Action<string> Loaded);

    public string TargetId => page.TargetId;

    public IBrowserSurface Surface => surface;

    /// <summary>Completes when the page has closed or this was disposed.</summary>
    public Task Completion => Task.WhenAny(page.Completion, surface.Completion);

    public bool IsAttached => !page.Completion.IsCompleted && !surface.Completion.IsCompleted;

    /// <summary>Attaches to the page <paramref name="targetId"/>; throws when there is none by that id.</summary>
    /// <param name="setZoom">Zooms the page; DevTools can't.</param>
    public static async Task<TargetView> AttachAsync(
        int port, string targetId, Events events, Func<double, CancellationToken, Task> setZoom, CancellationToken ct)
    {
        var address = "";
        CdpConnection? connected = null;
        var page = await CdpConnection.ToTargetAsync(port, targetId, (method, args) =>
        {
            switch (method)
            {
                // Only the page's own session gets here, never that of another page or of a cross-site frame, whose
                // recorder posts through the page above it.
                case "Runtime.bindingCalled" when (string?)args["name"] == RecorderBinding && (string?)args["payload"] is { } payload:
                    events.Posted(payload);
                    break;
                case "Page.frameNavigated" when args["frame"] is JsonObject frame && frame["parentId"] is null:
                    // A failed load shows Chromium's error page, under an address of its own.
                    address = (string?)frame["unreachableUrl"] ?? (string?)frame["url"] + (string?)frame["urlFragment"];
                    if (connected is { } open) _ = BindAgainAsync(open);
                    events.Navigated(address);
                    break;
                // A page's id is its main frame's.
                case "Page.navigatedWithinDocument" when (string?)args["frameId"] == targetId:
                    address = (string?)args["url"] ?? address;
                    events.Navigated(address);
                    break;
                case "Page.loadEventFired":
                    events.Loaded(address);
                    break;
            }
        }, ct);
        connected = page;
        if (address.Length == 0) address = page.TargetUrl;
        CdpBrowserSurface? surface = null;
        try
        {
            await page.SendAsync("Runtime.addBinding", new() { ["name"] = RecorderBinding }, ct);
            // The toolkit first, since the recorder calls it. This connection installs both, so the surface doesn't.
            await page.AddDocumentScriptsAsync([ToolkitScripts.DocumentStartJs, SessionFlag, ToolkitScripts.RecorderJs], ct);
            surface = await CdpBrowserSurface.ConnectAsync(port, targetId, setZoom, installToolkit: false, ct: ct);
            // The page is usually loaded already, so it gets the scripts now too, unless an earlier attachment left them.
            await page.SendAsync("Runtime.evaluate", new()
            {
                ["expression"] = $"if (!window.__automataFrames) {{\n{ToolkitScripts.DocumentStartJs}\n}}\n{SessionFlag}\n{ToolkitScripts.RecorderJs}",
            }, ct);
            return new TargetView(page, surface);
        }
        catch
        {
            surface?.Dispose();
            page.Dispose();
            throw;
        }
    }

    /// <summary>Gives a new document the binding the recorder posts to. Runtime.enable would make Chromium do it, but a
    /// site can tell that it is on, and the WPF window never turned it on. The recorder looks for the binding at each
    /// event, so it may arrive after the page has started.</summary>
    private static async Task BindAgainAsync(CdpConnection page)
    {
        try
        {
            await page.SendAsync("Runtime.removeBinding", new() { ["name"] = RecorderBinding }, CancellationToken.None);
            await page.SendAsync("Runtime.addBinding", new() { ["name"] = RecorderBinding }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or WebSocketException)
        {
            // The page has closed, or is showing a dialog and binds on its next document.
        }
    }

    /// <summary>Disconnects. The page is Main's, and stays open.</summary>
    public void Dispose()
    {
        surface.Dispose();
        page.Dispose();
    }
}
