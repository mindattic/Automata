// The database, Vault and log roots come from the environment, which one process shares.
[assembly: NonParallelizable]

namespace Automata.UiHost.Tests;

/// <summary>Runs before any test: everything Automata reads or writes goes to a folder of this run, never the owner's
/// workspace, keys or logs.</summary>
[SetUpFixture]
public sealed class Isolation
{
    public static string Root { get; } = Path.Combine(Path.GetTempPath(), $"automata-uihost-tests-{Guid.NewGuid():N}");

    /// <summary>A database path no test has used.</summary>
    public static void UseNewDatabase() =>
        Environment.SetEnvironmentVariable("AUTOMATA_DB_PATH", Path.Combine(Root, Guid.NewGuid().ToString("N"), "automata.db"));

    [OneTimeSetUp]
    public void SetUp()
    {
        Directory.CreateDirectory(Root);
        foreach (var (name, folder) in new[]
        {
            ("MINDATTIC_VAULT_ROAMING_ROOT", "roaming"), ("MINDATTIC_VAULT_LOCAL_ROOT", "local"),
            ("AUTOMATA_DEMOS_ROOT", "demos"), ("AUTOMATA_LOGS_ROOT", "logs"), ("AUTOMATA_RECORDINGS_ROOT", "recordings"), ("AUTOMATA_COLLECTIONS_ROOT", "old-collections"),
            ("AUTOMATA_DATASETS_ROOT", "old-datasets"), ("AUTOMATA_RUNS_ROOT", "old-runs"),
            ("AUTOMATA_PARKED_ROOT", "old-parked"), ("AUTOMATA_SCHEDULE_PATH", "old-schedule.json"),
            ("AUTOMATA_SETTINGS_PATH", "old-settings.json"),
        })
            Environment.SetEnvironmentVariable(name, Path.Combine(Root, folder));
        UseNewDatabase();
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Root, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a handle still closing */ }
    }
}
