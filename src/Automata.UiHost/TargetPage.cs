using System.Threading.Channels;
using Automata.Core.Automation;
using AutoWebNav;
using MindAttic.Components.Electron.Host;

namespace Automata.UiHost;

/// <summary>
/// Hands the controller the page being driven, as the WPF window's target pane did: attaches to the view Main names,
/// passes on what its recorder posts and where it goes, records the session, and lists the app for Live Observation
/// (<c>awn-observe status automata</c>). Attaching only listens: nothing here opens an address or starts a run.
/// </summary>
public sealed class TargetPage(
    PanelState panel, AutomationController controller, AiRunService aiRun, TargetSessionRecording recording,
    IElectronMain main, IHostApplicationLifetime lifetime, ILogger<TargetPage> log) : IDisposable
{
    /// <summary>What Main answers to zoom a view: <c>{ targetId, factor }</c> (targetPage.ts).</summary>
    private const string ZoomRequest = "automata.target.zoom";
    private static readonly TimeSpan AttachTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ZoomTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan IdleCheck = TimeSpan.FromMilliseconds(200);

    private readonly bool tour = Environment.GetEnvironmentVariable("MINDATTIC_TOUR") == "1";
    private readonly SemaphoreSlim attaching = new(1, 1);
    private volatile Attached? current;
    private InstanceRegistry? registry;
    private string? lastProblem;

    /// <summary>One attached page. <see cref="Usable"/> is false while the run or recording that lost the page before it
    /// is still going: that must fail, not go on here.</summary>
    private sealed class Attached
    {
        public TargetView View = null!;
        public volatile bool Usable;
    }

    /// <summary>The page to record on and drive, or null when there is none.</summary>
    public IBrowserSurface? Surface => current is { Usable: true } page && page.View.IsAttached ? page.View.Surface : null;

    private bool Busy => aiRun.NavigationBlockReason is not null;

    /// <summary>Main opened the target view, or opened another when it closed, or this host is a new one. Attaches to
    /// <paramref name="targetId"/> only; returns why it can't, or null.</summary>
    public async Task<string?> AttachAsync(string targetId, long? port)
    {
        await attaching.WaitAsync();
        try
        {
            if (current is { } open && open.View.IsAttached && open.View.TargetId == targetId) return null;
            Detach();
            var page = new Attached { Usable = !Busy };
            page.View = await ConnectAsync(targetId, port, page);
            current = page;
            lastProblem = null;
            Observe((int)port!.Value);
            if (page.Usable) panel.Target(attached: true);
            else _ = AllowWhenIdleAsync(page);
            _ = WatchAsync(page);
            log.LogInformation("Attached to the target page on 127.0.0.1:{Port}", port);
            return null;
        }
        catch (Exception ex)
        {
            // Main tries again; the panel's log says each reason once.
            panel.Target(attached: false, ex.Message);
            if (ex.Message != lastProblem) await panel.Log($"⚠ {ex.Message}");
            lastProblem = ex.Message;
            return ex.Message;
        }
        finally
        {
            attaching.Release();
        }
    }

    private async Task<TargetView> ConnectAsync(string targetId, long? port, Attached page)
    {
        if (string.IsNullOrEmpty(targetId)) throw new InvalidOperationException("The target page can't be driven: Electron didn't say which page it is.");
        if (port is not (> 0 and < 65536)) throw new InvalidOperationException("The target page can't be driven: Electron has no DevTools port open.");
        using var deadline = new CancellationTokenSource(AttachTimeout);
        // Handled one after another off the connection's read loop, because the controller asks the page things in between.
        var happened = Channel.CreateBounded<Func<Task>>(new BoundedChannelOptions(1000) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });
        var refused = false;
        try
        {
            var view = await TargetView.AttachAsync((int)port, targetId, new(
                Posted: payload =>
                {
                    if (RecorderMessages.TryRead(payload) is not { } message)
                    {
                        if (!refused) log.LogWarning("The target page posted something that isn't the recorder's; it is ignored");
                        refused = true;
                        return;
                    }
                    if (message.Event is { } done && !tour) recording.Posted(done);
                    happened.Writer.TryWrite(() => page.Usable ? controller.HandleRecorderMessageAsync(message.Message) : Task.CompletedTask);
                },
                Navigated: url => { if (!tour) recording.Navigated(url); },
                Loaded: url => happened.Writer.TryWrite(() => page.Usable ? controller.OnTargetNavigationCompletedAsync(url) : Task.CompletedTask)),
                (factor, ct) => main.RequestAsync(ZoomRequest, new { targetId, factor }, ZoomTimeout, ct), deadline.Token);
            _ = view.Completion.ContinueWith(_ => happened.Writer.TryComplete(), TaskScheduler.Default);
            _ = HandleAsync(happened.Reader);
            if (!tour) recording.Navigated(view.Surface.CurrentUrl);
            return view;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"The target page can't be driven over DevTools port 127.0.0.1:{port} ({ex.Message})", ex);
        }
    }

    private async Task HandleAsync(ChannelReader<Func<Task>> happened)
    {
        await foreach (var handle in happened.ReadAllAsync())
        {
            try { await handle(); }
            catch (Exception ex) { await panel.Log($"⚠ Something done on the page was missed: {ex.Message}"); }
        }
    }

    private async Task AllowWhenIdleAsync(Attached page)
    {
        while (Busy && page.View.IsAttached) await Task.Delay(IdleCheck);
        await attaching.WaitAsync();
        try
        {
            if (!ReferenceEquals(current, page) || !page.View.IsAttached) return;
            page.Usable = true;
            panel.Target(attached: true);
        }
        finally
        {
            attaching.Release();
        }
    }

    private async Task WatchAsync(Attached page)
    {
        await page.View.Completion;
        await attaching.WaitAsync();
        try
        {
            if (!ReferenceEquals(current, page)) return;
            Detach();
        }
        finally
        {
            attaching.Release();
        }
        if (!lifetime.ApplicationStopping.IsCancellationRequested) await panel.Log("⚠ The target page closed.");
    }

    /// <summary>Both panes are pages on the one port: awn-observe takes the app's own as <c>panel</c>, the web page as
    /// <c>target</c>.</summary>
    private void Observe(int port)
    {
        try
        {
            registry ??= new InstanceRegistry("Automata");
            registry.Register("panel", port);
            registry.Register("target", port);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogWarning(ex, "Automata isn't listed for Live Observation");
        }
    }

    /// <summary>The caller holds <see cref="attaching"/>.</summary>
    private void Detach()
    {
        if (current is not { } old) return;
        current = null;
        registry?.Unregister("target");
        panel.Target(attached: false);
        old.View.Dispose();
    }

    /// <summary>Disconnects, leaves the registry, and writes the recording's last steps. The page is Main's to close.</summary>
    public void Dispose()
    {
        // Disposing the view is what WatchAsync waits for, and it would put the app back in the registry.
        var free = attaching.Wait(TimeSpan.FromSeconds(1));
        var last = current;
        current = null;
        last?.View.Dispose();
        registry?.Dispose();
        recording.Dispose();
        if (free) attaching.Release();
    }
}
