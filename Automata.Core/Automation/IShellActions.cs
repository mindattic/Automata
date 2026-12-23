namespace Automata.Core.Automation;

/// <summary>Things the controller opens outside the app, on the person's desktop.</summary>
public interface IShellActions
{
    /// <summary>Opens a folder in the file manager.</summary>
    void OpenFolder(string folder);

    /// <summary>Opens the file's folder in the file manager with the file selected.</summary>
    void RevealFile(string path);

    /// <summary>Opens MindAttic Vault at Automata's settings, on <paramref name="setting"/> when
    /// given. False when Vault isn't installed.</summary>
    bool OpenVault(string? setting);
}
