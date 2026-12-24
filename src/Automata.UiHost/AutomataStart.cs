using Automata.Contract;
using Automata.Core.Automation;
using Automata.Core.Automation.Storage;
using Automata.Core.Extensions;
using MindAttic.Components.Electron.Host;
using MindAttic.Vault.Configuration;
using MindAttic.Vault.DependencyInjection;
using MindAttic.Vault.Settings.Manifest;

namespace Automata.UiHost;

/// <summary>Core and the panel's state, as Program and the tests start them.</summary>
public static class AutomataStart
{
    public static WebApplicationBuilder AddAutomata(this WebApplicationBuilder builder)
    {
        builder.Configuration.AddMindAtticVaultFiles();
        builder.Services
            .AddMindAtticVault(builder.Configuration)
            .AddAutomataCore()
            .AddSingleton<TaskConverter>()
            .AddSingleton<PanelState>()
            .AddSingleton<ChosenPaths>()
            .AddSingleton<IShellActions, ShellActions>()
            .AddSingleton<PanelCalls>()
            .AddSingleton<TargetSessionRecording>()
            .AddSingleton<TargetPage>()
            // The page is asked for at each use, since the controller is made before it and views come and go.
            .AddSingleton(sp => new AutomationHost(
                sp.GetRequiredService<PanelState>(), sp.GetRequiredService<ChosenPaths>(),
                sp.GetRequiredService<IShellActions>(), () => sp.GetRequiredService<TargetPage>().Surface, RecorderMessages.ParseEvent));
        builder.AddContract<IAutomataMethods, AppMethods>();
        return builder;
    }

    /// <summary>
    /// Brings the database up to date and publishes every state path from what is stored. Call before the host
    /// listens. It only reads: no task, schedule entry or parked run is started here, or by anything the host hosts.
    /// </summary>
    public static async Task StartAutomataAsync(this WebApplication app)
    {
        var panel = app.Services.GetRequiredService<PanelState>();
        var import = app.Services.MigrateAutomataDatabase();
        if (import.Ran)
        {
            await panel.Log(import.Describe());
            foreach (var warning in import.Warnings) await panel.Log($"⚠ {warning}");
        }

        var controller = app.Services.GetRequiredService<AutomationController>();
        panel.PublishIdle();
        // First, because it is what teaches the redactor what the masked steps type.
        await controller.PushStateAsync();
        await controller.PushSettingsAsync();
        await controller.PushScheduleAsync();
        await controller.PushRunsAsync();
        await controller.PushDatasetsAsync();

        var settings = app.Services.GetRequiredService<AutomataSettingsStore>();
        var log = app.Services.GetRequiredService<ILogger<PanelState>>();
        settings.Changed += async () =>
        {
            try { await controller.PushSettingsAsync(); }
            catch (Exception ex) { log.LogError(ex, "The settings saved in Vault could not be shown"); }
        };
        settings.Watch();
    }

    /// <summary>Logs whatever ends the process, and waits for the log to be written.</summary>
    public static void LogCrashes(this WebApplication app)
    {
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Automata.UiHost.Crash");
        var masked = app.Services.GetRequiredService<MaskedText>();
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            log.LogCritical("Automata.UiHost crashed: {Crash}", masked.Redact(e.ExceptionObject.ToString() ?? ""));
            // The log writes in batches; disposing the host is what empties the last one.
            app.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.LogError("A background task failed: {Failure}", masked.Redact(e.Exception.ToString()));
            e.SetObserved();
        };
    }

    /// <summary>
    /// The install step (run.ps1), with no host: imports today's settings from the database into MindAttic Vault,
    /// writes settings.manifest.json for Vault.Desktop and moves any own key copies into the shared list.
    /// </summary>
    public static void WriteSettingsManifest()
    {
        var configuration = new ConfigurationBuilder().AddMindAtticVaultFiles().Build();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddMindAtticVault(configuration)
            .AddAutomataCore()
            .BuildServiceProvider();
        services.MigrateAutomataDatabase();
        var store = services.GetRequiredService<AutomataSettingsStore>();
        store.Load();
        services.GetRequiredService<AutomataKeys>();
        Console.WriteLine(Path.Combine(store.Vault.Directory, SettingsManifest.FileName));
    }
}
