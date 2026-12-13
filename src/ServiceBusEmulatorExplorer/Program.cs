using Microsoft.FluentUI.AspNetCore.Components;
using ServiceBusEmulatorExplorer.Components;
using ServiceBusEmulatorExplorer.Configuration;
using ServiceBusEmulatorExplorer.Health;
using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Services;

if (SelfProbe.IsRequested(args))
{
    int port = ExplorerConfigurationExtensions.ReadExplorerHttpPort(AppContext.BaseDirectory,
        Environment.GetEnvironmentVariables());
    return await SelfProbe.RunAsync(port, CancellationToken.None);
}

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddExplorerConfiguration(Environment.GetEnvironmentVariables());

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddFluentUIComponents(config =>
{
    // Top right, below the 44px header bar, as the portal places its notifications.
    config.Toast.Position = ToastPosition.TopEnd;
    config.Toast.VerticalOffset = 56;
});
builder.Services.AddEmulatorClients();
builder.Services.AddSingleton<IEntityService, EntityService>();
builder.Services.AddSingleton<WriteGuard>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IMessageService, MessageService>();
builder.Services.AddScoped<EntityCountState>();
builder.Services.AddScoped<BrowserScript>();
builder.Services.AddScoped<UiSettings>();
builder.Services.AddExplorerHealthChecks();
builder.Services.AddExplorerMcp();

WebApplication app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.MapExplorerHealthEndpoints();
app.MapExplorerMcp();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
return 0;
