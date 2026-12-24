using System.Diagnostics;
using Automata.Core.Automation;
using Automata.Core.Automation.Storage;

namespace Automata.UiHost;

/// <summary><see cref="IShellActions"/> over File Explorer and MindAttic Vault.</summary>
internal sealed class ShellActions : IShellActions
{
    public void OpenFolder(string folder) => Explorer($"\"{folder}\"");

    public void RevealFile(string path) => Explorer($"/select,\"{path}\"");

    public bool OpenVault(string? setting) => AutomataVaultSettings.OpenInVault(setting);

    private static void Explorer(string args) =>
        Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
}

/// <summary>Answers the controller's file questions with the paths the person chose in the renderer's dialog. A question
/// nobody chose a path for is answered as if cancelled.</summary>
public sealed class ChosenPaths : IFilePicker
{
    private readonly AsyncLocal<IReadOnlyList<string>?> chosen = new();

    /// <summary>For the rest of the calling async method only, so two calls at once keep their own.</summary>
    public void Choose(IReadOnlyList<string> paths) => chosen.Value = paths;

    public Task<PickedFiles?> SaveAsync(FilePickerRequest request) => Answer();

    public Task<PickedFiles?> OpenAsync(FilePickerRequest request) => Answer();

    private Task<PickedFiles?> Answer() =>
        Task.FromResult(chosen.Value is { Count: > 0 } paths ? new PickedFiles(paths) : null);
}
