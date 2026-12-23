using Automata.Contract;
using Automata.UiHost;
using MindAttic.Components.Electron.Host;

var builder = WebApplication.CreateBuilder(args);
builder.AddElectronHost(host => host.SingleInstance = true);
builder.AddContract<IAutomataMethods, AppMethods>();

var app = builder.Build();
app.MapElectronHost();
app.Services.GetRequiredService<IElectronState>().Set(
    AutomataStatePaths.AppStatus,
    new AppStatusState(DateTimeOffset.UtcNow.ToString("O"), 0));
app.Run();
