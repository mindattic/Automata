using System.IO;
using Automata.Core.Automation.Scheduling;
using NUnit.Framework;

namespace Automata.Tests;

/// <summary>
/// Automata registers no scheduled task, at start-up or anywhere else: MindAttic.Scheduler owns the
/// tick. The one thing left is removing the task earlier versions registered.
/// </summary>
[TestFixture]
public class NoTaskRegistrationTests
{
    private static readonly string[] ShippedSources =
        ["Automata.App", "Automata.Core", "Automata.Runner", "src/Automata.UiHost", "src/Automata.Electron/src"];

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Automata.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Automata.slnx not found");
    }

    private static IEnumerable<string> SourceFiles()
    {
        var root = RepoRoot();
        var skipped = new[] { "bin", "obj", "node_modules" };
        return ShippedSources
            .Select(folder => Path.Combine(root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            .Where(file => Path.GetExtension(file) is ".cs" or ".ts" or ".tsx" or ".js" or ".ps1")
            .Where(file => !Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar).Intersect(skipped).Any());
    }

    [Test]
    public void NothingStartUpRunsCanRegisterAScheduledTask()
    {
        var files = SourceFiles().ToList();
        Assert.That(files, Is.Not.Empty);

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var registration in new[] { "\"/Create\"", "RegisterTaskDefinition", "Register-ScheduledTask" })
                Assert.That(text, Does.Not.Contain(registration), file);
        }

        Assert.That(
            files.Where(f => File.ReadAllText(f).Contains("\"schtasks.exe\"")).Select(Path.GetFileName),
            Is.EqualTo(new[] { "OldTickTaskRemover.cs" }));
    }

    [Test]
    public void RemovalNamesExactlyTheTwoOldTasks()
    {
        Assert.Multiple(() =>
        {
            Assert.That(OldTickTask.DeleteArguments,
                Is.EqualTo(new[] { "/Delete", "/F", "/TN", @"MindAttic\Automata\MindAttic.Automata.Tick" }));
            Assert.That(OldTickTask.DeleteLogonArguments,
                Is.EqualTo(new[] { "/Delete", "/F", "/TN", "MindAttic.Automata.Logon" }));
        });

        foreach (var argument in OldTickTask.DeleteArguments.Concat(OldTickTask.DeleteLogonArguments))
            Assert.That(argument, Does.Not.Contain(@"MindAttic\Scheduler"));
    }
}
