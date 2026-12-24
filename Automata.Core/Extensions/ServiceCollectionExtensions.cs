using Automata.Core.Automation;
using Automata.Core.Automation.Data;
using Automata.Core.Automation.Demos;
using Automata.Core.Automation.Execution;
using Automata.Core.Automation.Flow;
using Automata.Core.Automation.Scheduling;
using Automata.Core.Automation.Replay;
using Automata.Core.Automation.Storage;
using Automata.Core.Operator;
using Automata.Core.Operator.Tools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MindAttic.Log.Extensions;
using MindAttic.Log.Migration;
using MindAttic.Vault.Credentials;
using MindAttic.Vault.Paths;
using AutoWebNav;

namespace Automata.Core.Extensions;

/// <summary>
/// Single registration point for the generic browser-automation engine — mirrors Prose.Core's
/// <c>AddProseServices</c> shape (one call, shared by every front end).
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAutomataCore(this IServiceCollection services)
    {
        // Phase 2 (MindAttic.Log 3.0.0, see its docs/BIBLE.md §1.1): logs now live in their own
        // standalone MindAttic.Log.db under Vault's shared roaming root, not inside automata.db —
        // Phase 1 shared the same file EF owns; that's superseded so a cleared/restored automata.db
        // can no longer take the log history with it. Apps keep calling ILogger<T> — nothing else
        // in this method changes.
        services.AddMindAtticLog(o =>
        {
            o.Application = "Automata";
            o.DbPath = VaultPaths.LoggingDbPath("Automata");
        });

        // One SQLite database holds everything. Its path comes from AUTOMATA_DB_PATH (or sits
        // beside a harness's AUTOMATA_SETTINGS_PATH) so a test or the UI harness runs against a
        // scratch database instead of the developer's real one — see AutomataDatabase.
        services.AddSingleton(_ => new AutomataDatabase());
        services.AddSingleton<IDbContextFactory<AutomataDb>>(sp => sp.GetRequiredService<AutomataDatabase>());
        services.AddSingleton(sp => new AutomataSettingsStore(sp.GetRequiredService<AutomataDatabase>()));

        services.AddHttpClient();                    // generic factory for the LLM adapters
        services.AddHttpClient<AnthropicToolClient>();

        // LAMP (AUT-T27): keys are the shared MindAttic named keys. Automata's keys ASSIGNED on its Vault tab win;
        // without an assignment each provider keeps its pre-LAMP fallback (Claude: OAuth session first, then the
        // shared key). Its own pre-LAMP copies ("automata-<provider>") become its assigned keys on first start, so
        // it keeps using the same key. Read live per call, so a change in Vault needs no restart.
        services.AddSingleton(_ => AutomataKeys.ForCurrentUser());
        Func<IReadOnlyList<string>> KeyPoolResolver(IServiceProvider sp, string providerId, Func<IReadOnlyList<string>> fallback) =>
            sp.GetRequiredService<AutomataKeys>().PoolResolver(providerId, fallback);

        services.AddSingleton(sp => new AnthropicToolCallingLlm(
            sp.GetRequiredService<AnthropicToolClient>(),
            KeyPoolResolver(sp, "claude", AnthropicToolCallingLlm.DefaultResolveApiKeys)));

        // Multi-LLM Master Switch-Over: the roster orders the user's selected provider first
        // (live, per run) with the rest as fallbacks — first provider with credentials wins.
        // Kimi (Moonshot) is OpenAI-wire-compatible and reuses that adapter; Gemini needs its
        // own pathway (different function-calling format).
        services.AddSingleton<IReadOnlyList<IToolCallingLlm>>(sp =>
        {
            var settings = sp.GetRequiredService<AutomataSettingsStore>();
            var httpFactory = sp.GetRequiredService<System.Net.Http.IHttpClientFactory>();
            var openAiLog = sp.GetRequiredService<ILogger<OpenAiToolCallingLlm>>();

            var openAi = new OpenAiToolCallingLlm(httpFactory.CreateClient("llm"), openAiLog,
                KeyPoolResolver(sp, "openai", () => LlmCredentialStore.Default.GetKeys("openai").Select(k => k.Key).ToList()));
            var kimi = new OpenAiToolCallingLlm(httpFactory.CreateClient("llm"), openAiLog,
                KeyPoolResolver(sp, "kimi", () => LlmCredentialStore.Default.GetKeys("kimi").Select(k => k.Key).ToList()),
                model: "kimi-latest", name: "Kimi", endpoint: "https://api.moonshot.ai/v1/chat/completions");
            var gemini = new GeminiToolCallingLlm(httpFactory.CreateClient("llm"),
                sp.GetRequiredService<ILogger<GeminiToolCallingLlm>>(),
                KeyPoolResolver(sp, "gemini", () => LlmCredentialStore.Default.GetKeys("gemini").Select(k => k.Key).ToList()));

            return new ProviderRoster(
            [
                ("claude", sp.GetRequiredService<AnthropicToolCallingLlm>()),
                ("openai", openAi),
                ("gemini", gemini),
                ("kimi", kimi),
            ], () => settings.Load().Provider);
        });

        services.AddSingleton<IBrowserTool, ClickButtonTool>();
        services.AddSingleton<IBrowserTool, CheckCheckboxTool>();
        services.AddSingleton<IBrowserTool, SelectFormOptionTool>();
        services.AddSingleton<IBrowserTool, SetFieldTool>();
        services.AddSingleton<IBrowserTool, TypeIntoFieldTool>();
        services.AddSingleton<IBrowserTool, UploadFileTool>();
        services.AddSingleton<IBrowserTool, GetPageStatusTool>();
        services.AddSingleton<IBrowserTool, LogNoteTool>();

        services.AddSingleton<BrowserToolRegistry>();
        services.AddSingleton<BrowserOperatorService>();

        services.AddSingleton(sp => new CollectionStore(
            sp.GetRequiredService<AutomataDatabase>(), sp.GetRequiredService<ILogger<CollectionStore>>()));
        services.AddSingleton(sp => new ArchiveService(
            sp.GetRequiredService<CollectionStore>(),
            sp.GetRequiredService<ILogger<ArchiveService>>(),
            sp.GetRequiredService<DatasetStore>(),
            sp.GetRequiredService<RunStore>(),
            sp.GetRequiredService<ScheduleStore>(),
            sp.GetRequiredService<ParkedRunStore>(),
            sp.GetRequiredService<AutomataSettingsStore>()));
        services.AddSingleton(sp =>
            new FingerprintResolver(sp.GetRequiredService<ILogger<FingerprintResolver>>()));
        services.AddSingleton(sp => new ReplayEngine(
            sp.GetRequiredService<FingerprintResolver>(),
            sp.GetRequiredService<BrowserOperatorService>(),   // last-resort LLM repair path
            sp.GetRequiredService<ILogger<ReplayEngine>>()));

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton(sp => new ScheduleStore(sp.GetRequiredService<AutomataDatabase>()));
        services.AddSingleton(sp => new DatasetStore(sp.GetRequiredService<AutomataDatabase>()));
        services.AddSingleton(sp => new RunStore(sp.GetRequiredService<AutomataDatabase>()));
        services.AddSingleton(sp => new ParkedRunStore(sp.GetRequiredService<AutomataDatabase>()));
        services.AddSingleton(sp => new DemoSeeder(
            sp.GetRequiredService<CollectionStore>(),
            demoRoot: Environment.GetEnvironmentVariable("AUTOMATA_DEMOS_ROOT"),
            // The roster example iterates a ragged JSON list, and a list is an asset rather than a
            // page — so the generator needs somewhere to put it.
            datasets: sp.GetRequiredService<DatasetStore>()));
        // The workflow engine wraps the replay engine rather than replacing it: it owns the tree
        // walk so control-flow steps can decide whether and how often their children run.
        services.AddSingleton(sp => new FlowAuthoringService(
            sp.GetRequiredService<IReadOnlyList<IToolCallingLlm>>(),
            sp.GetRequiredService<ILogger<FlowAuthoringService>>()));
        services.AddSingleton(sp => new WorkflowEngine(
            sp.GetRequiredService<ReplayEngine>(),
            sp.GetRequiredService<CollectionStore>(),
            sp.GetRequiredService<DatasetStore>(),
            sp.GetRequiredService<ILogger<WorkflowEngine>>()));

        services.AddSingleton<MaskedText>();

        // The panel's controller and free-text AI run. Both need the AutomationHost an app with a
        // panel registers; as factories they ask for it only when resolved, so an app without a
        // panel can still call this method.
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<AutomationController>(sp));
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<AiRunService>(sp));

        return services;
    }

    /// <summary>
    /// Creates the database or brings it up to the current schema, then — once per database, on
    /// its first launch — imports the old <c>Documents\Automata</c> JSON files (which are left
    /// in place). Call once at startup, from every front door, before anything reads a store.
    /// </summary>
    public static LegacyImportReport MigrateAutomataDatabase(this IServiceProvider services)
    {
        var database = services.GetRequiredService<AutomataDatabase>();
        database.EnsureMigrated();

        // Phase 2 (MindAttic.Log 3.0.0): one-time copy of any MindAttic_Log rows this app wrote
        // into automata.db under Phase 1, into the new standalone database, then drop the old
        // table. Idempotent and a clean no-op once the table is gone — safe to call on every
        // startup, not just the first. See docs/MIGRATION.md in the MindAttic.Log repo.
        MindAtticLogMigrator.MigrateFromSqliteAsync(
            AutomataDatabase.ResolvePath(), VaultPaths.LoggingDbPath("Automata"), dropSource: true)
            .GetAwaiter().GetResult();

        var log = services.GetService<ILoggerFactory>()?.CreateLogger("Automata.Storage");
        return new LegacyWorkspaceImporter(database, LegacyLocations.FromEnvironment(), log).ImportOnce();
    }
}
