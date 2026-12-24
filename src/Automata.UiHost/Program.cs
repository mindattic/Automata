using Automata.UiHost;
using MindAttic.Components.Electron.Host;
using MindAttic.Vault.Settings.Manifest;

if (args.Contains(SettingsManifestCommand.Switch, StringComparer.OrdinalIgnoreCase))
{
    AutomataStart.WriteSettingsManifest();
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddElectronHost(host =>
{
    host.SingleInstance = true;
    // AddAutomataCore already logs to MindAttic.Log as Automata; a second sink would write every row twice.
    host.UseMindAtticLog = false;
});
builder.AddAutomata();

var app = builder.Build();
app.LogCrashes();
app.MapElectronHost();
// A second host leaves at once (SingleInstance), so it has nothing to show and leaves the database to the first.
if (app.Services.GetRequiredService<IElectronHostInfo>().IsPrimary) await app.StartAutomataAsync();
app.Run();
