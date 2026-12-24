using System.IO;
using Automata.Core.Automation.Storage;

namespace Automata.Core.Automation.Logging;

/// <summary>
/// Per-run log file at
/// <c>%USERPROFILE%\Documents\Automata\Logs\&lt;yyyyMMdd-HHmmss&gt;-&lt;task-slug&gt;.log</c> —
/// one fixed easy-to-find place, one plain-text file per run. (Everything else Automata keeps is in
/// its database; the logs stay files so they can be read, searched and attached as they are.)
/// </summary>
public sealed class RunLogWriter
{
    /// <summary><c>AUTOMATA_LOGS_ROOT</c> puts a test's or a harness's logs somewhere else.</summary>
    public static string DefaultRoot =>
        Environment.GetEnvironmentVariable("AUTOMATA_LOGS_ROOT") is { Length: > 0 } root ? root : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Automata", "Logs");

    public string FilePath { get; }

    private readonly MaskedText masked;

    /// <param name="masked">What masked steps type, which no line may hold.</param>
    public RunLogWriter(string taskName, string? rootPath = null, MaskedText? masked = null)
    {
        this.masked = masked ?? new MaskedText();
        var root = rootPath ?? DefaultRoot;
        Directory.CreateDirectory(root);

        var baseName = $"{DateTime.Now:yyyyMMdd-HHmmss}-{StoreUtil.Slug(taskName)}";
        var path = Path.Combine(root, baseName + ".log");
        for (var n = 2; File.Exists(path); n++)
            path = Path.Combine(root, $"{baseName}-{n}.log");
        FilePath = path;

        File.WriteAllText(FilePath, $"[{DateTime.Now:HH:mm:ss}] Run log for '{this.masked.Redact(taskName)}'{Environment.NewLine}");
    }

    public void WriteLine(string line) =>
        File.AppendAllText(FilePath, $"[{DateTime.Now:HH:mm:ss}] {masked.Redact(line)}{Environment.NewLine}");
}
