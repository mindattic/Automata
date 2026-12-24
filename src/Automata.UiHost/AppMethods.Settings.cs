using Automata.Contract;

namespace Automata.UiHost;

/// <summary>Vault, the data folder and where the sidebar is.</summary>
public sealed partial class AppMethods
{
    private static readonly Lock SavingLayout = new();

    public Task<Done> SettingsOpenVaultAsync(AutomataSettingsOpenVaultParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("openVault", () => new { setting = parameters.Setting }));

    public Task<Done> SettingsOpenDataFolderAsync(NoParams parameters, CancellationToken cancellationToken) =>
        Told(calls.SendAsync("openDataFolder"));

    public async Task<Done> SettingsSaveLayoutAsync(AutomataSettingsSaveLayoutParams parameters, CancellationToken cancellationToken)
    {
        try
        {
            SaveLayout(parameters);
        }
        catch (Exception ex)
        {
            await panel.Log($"⚠ The sidebar moved, but where it lives could not be saved — {ex.Message}");
        }
        // Whatever the save did, as in the WPF window: the panel has to agree with what is stored.
        await calls.SendAsync("getSettings");
        return new Done();
    }

    private void SaveLayout(AutomataSettingsSaveLayoutParams layout)
    {
        lock (SavingLayout)
        {
            var saved = settings.Load();
            // A size that isn't one is what a window reports while it is closing, never one to come back to.
            if (layout.SidebarWidth is { } width && width > 0) saved.SidebarWidth = width;
            if (layout.PanelDetached is { } detached) saved.PanelDetached = detached;
            if (layout.PanelWindow is { Width: > 0, Height: > 0 } window)
            {
                saved.PanelWindowWidth = window.Width;
                saved.PanelWindowHeight = window.Height;
                if (window is { Left: { } left, Top: { } top }) (saved.PanelWindowLeft, saved.PanelWindowTop) = (left, top);
            }
            settings.Save(saved);
        }
    }
}
