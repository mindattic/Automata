using System.Windows;
using Automata.Core.Automation;
using Automata.Core.Extensions;
using AutoWebNav.WebView2;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
#if MINDATTIC_CAPTURE
using MindAttic.Media.Capture.Wpf;
#endif
using MindAttic.Vault.Configuration;
using MindAttic.Vault.DependencyInjection;

namespace Automata.App;

/// <summary>
/// One DI registration point shared by the whole app — mirrors Prose.KdpPublish's App.xaml.cs
/// shape (Host.CreateDefaultBuilder + one ConfigureServices call).
/// </summary>
public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    /// <summary>What the one-time legacy import did on this launch (Ran is false when nothing happened).</summary>
    private static Automata.Core.Automation.Storage.LegacyImportReport? startupImport;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Log any unhandled exception anywhere in the app (WPF dispatcher + AppDomain-wide) in
        // every build, not just DEBUG — a Release build with no handler at all means a real
        // user's crash leaves nothing behind for them to report and nothing to debug from. The
        // dispatcher case additionally recovers rather than terminating: a published build has no
        // debugger attached to catch the default WPF crash, so someone hitting one unexpected
        // exception loses the whole session and everything unsaved in it for no reason a plain
        // message box and a log line couldn't have prevented.
        var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "automata-error.log");
        DispatcherUnhandledException += (_, ex) =>
        {
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:O}] DISPATCHER: {ex.Exception}\n\n");
            MessageBox.Show(
                $"Automata hit an unexpected error and logged details to:\n{logPath}\n\nYou can keep working.",
                "Automata", MessageBoxButton.OK, MessageBoxImage.Warning);
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:O}] APPDOMAIN: {ex.ExceptionObject}\n\n");
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:O}] TASK: {ex.Exception}\n\n");
            ex.SetObserved();
        };

        var host = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration((_, cfg) => cfg.AddMindAtticVaultFiles())
            .ConfigureServices((ctx, services) => services
                .AddMindAtticVault(ctx.Configuration)
                .AddAutomataCore()
                .AddSingleton<MainWindow>()
                // Built when the controller is first resolved, after the startup import below.
                .AddSingleton(sp =>
                {
                    var window = sp.GetRequiredService<MainWindow>();
                    return new AutomationHost(
                        window, new WpfFilePicker(), new WindowsShellActions(),
                        () => window.TargetSurface, RecorderSession.TryParseEvent, startupImport);
                }))
            .Build();

        Services = host.Services;

        // Bring the database to the current schema, and on its first launch import the old
        // Documents\Automata JSON files (left in place as a backup). The outcome is shown in the
        // sidebar log once the panel is up — see AutomationHost.StartupImport.
        startupImport = Services.MigrateAutomataDatabase();

        if (e.Args.Contains(MindAttic.Vault.Settings.Manifest.SettingsManifestCommand.Switch, StringComparer.OrdinalIgnoreCase))
        {
            // Install step (run.ps1): import today's settings from the database into MindAttic Vault, write
            // settings.manifest.json for Vault.Desktop, move any own key copies into the shared list, exit.
            var store = Services.GetRequiredService<Automata.Core.Automation.Storage.AutomataSettingsStore>();
            store.Load();
            Services.GetRequiredService<Automata.Core.Automation.Storage.AutomataKeys>();
            Console.WriteLine(System.IO.Path.Combine(store.Vault.Directory, MindAttic.Vault.Settings.Manifest.SettingsManifest.FileName));
            Shutdown();
            return;
        }

#if MINDATTIC_CAPTURE
        // Debug builds: -capture video records the window from here to exit; -capture screen 5 takes a PNG every
        // 5 s. Output: R:\MindAttic\Media\Capture\Automata\<timestamp>.<ext>. AutomationController.MomentReached hooks go through capture.json.
        CaptureWpf.Init(this, e.Args);
#endif

        var window = Services.GetRequiredService<MainWindow>();
        window.Start(
            Services.GetRequiredService<AutomationController>(), Services.GetRequiredService<AiRunService>());
        window.Show();
    }
}
