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

/// <summary>The renderer shows the file dialogs and sends the paths chosen, so the host never asks: every question is
/// answered as if cancelled until the archive and dataset methods hand their paths in (AUT-T122).</summary>
internal sealed class NoFilePicker : IFilePicker
{
    public Task<PickedFiles?> SaveAsync(FilePickerRequest request) => Task.FromResult<PickedFiles?>(null);

    public Task<PickedFiles?> OpenAsync(FilePickerRequest request) => Task.FromResult<PickedFiles?>(null);
}
