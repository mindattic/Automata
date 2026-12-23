using System.Diagnostics;
using Automata.Core.Automation;
using Automata.Core.Automation.Storage;

namespace Automata.App;

/// <summary><see cref="IShellActions"/> over Windows Explorer and MindAttic Vault.</summary>
internal sealed class WindowsShellActions : IShellActions
{
    public void OpenFolder(string folder) => Explorer($"\"{folder}\"");

    public void RevealFile(string path) => Explorer($"/select,\"{path}\"");

    public bool OpenVault(string? setting) => AutomataVaultSettings.OpenInVault(setting);

    private static void Explorer(string args) =>
        Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
}
