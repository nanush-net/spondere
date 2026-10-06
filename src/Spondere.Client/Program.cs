// Spondere client process - ASP.NET Core host. Serves the web UI assets and
// hosts the SignalR hubs that bridge the browser to the client-side engine,
// gate, tools, and projections. (D-UI-044, D-UI-045)
using Spondere.Client.Configuration;
using Spondere.Client.Hubs;
using Spondere.Client.Services;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Read Client settings from configuration.
ClientSettings settings = builder.Configuration
    .GetSection("Client")
    .Get<ClientSettings>()!;

// SignalR.
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = true;
});



// Client services (existing composition).
builder.Services.AddSpondereClient(settings);

// ProjectionService with identity dispatch - IHubContext is thread-safe,
// no UI thread marshalling needed in the web UI.
builder.Services.AddProjectionService(action => action());

builder.Services.AddRunService();

// Stream notifier - bridges ProjectionService events to hub push.
builder.Services.AddSingleton<StreamNotifier>();
builder.Services.AddSingleton<RosterNotifier>();

WebApplication app = builder.Build();

// Static files (production: Vite build output in wwwroot).
app.UseStaticFiles();

// SPA fallback for deep links.
app.MapFallbackToFile("index.html");

// Hub endpoints.
app.MapHub<RosterHub>("/hubs/roster");
app.MapHub<StreamHub>("/hubs/stream");

// Start the projection push bridge.
app.Services.GetRequiredService<StreamNotifier>().Start();
app.Services.GetRequiredService<RosterNotifier>().Start();

app.Run();
