// Spondere client process - ASP.NET Core host. Serves the web UI assets and
// hosts the SignalR hubs that bridge the browser to the client-side engine,
// gate, tools, and projections. (D-UI-044, D-UI-045)
using System.Text.Json.Serialization;
using Spondere.Client.Configuration;
using Spondere.Client.Hubs;
using Spondere.Client.Services;
using Spondere.Config;
using Spondere.Engine.Registries;

// The web root lives in the repo-level artifacts/ tree (git-ignored build
// output), not in src/. Path is relative to the content root, which is
// src/Spondere.Client when running via `dotnet run`.
WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    WebRootPath = "../../artifacts/wwwroot",
});

// Read Client settings from configuration.
ClientSettings settings = builder.Configuration
    .GetSection("Client")
    .Get<ClientSettings>()!;

// SignalR. The hub protocol keeps its own JsonSerializerOptions (camelCase for
// the JS boundary, distinct from SpondereJson's snake_case storage format);
// string enums are added on top so the browser sees "FreeForm"/"Pool", not 0/1.
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = true;
})
.AddJsonProtocol(options =>
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));



// Client services (existing composition).
builder.Services.AddSpondereClient(settings);

// ProjectionService with identity dispatch - IHubContext is thread-safe,
// no UI thread marshalling needed in the web UI.
builder.Services.AddProjectionService(action => action());

builder.Services.AddRunService();

// Stream notifier - bridges ProjectionService events to hub push.
builder.Services.AddSingleton<StreamNotifier>();
builder.Services.AddSingleton<RosterNotifier>();
builder.Services.AddSingleton<RunNotifier>();

WebApplication app = builder.Build();

// Static files (production: Vite build output in artifacts/wwwroot).
app.UseStaticFiles();

// SPA fallback for deep links.
app.MapFallbackToFile("index.html");

// Hub endpoints.
app.MapHub<RosterHub>("/hubs/roster");
app.MapHub<StreamHub>("/hubs/stream");

// Start the projection push bridge.
app.Services.GetRequiredService<StreamNotifier>().Start();
app.Services.GetRequiredService<RosterNotifier>().Start();
app.Services.GetRequiredService<RunNotifier>().Start();

// First-run bootstrap: load the shipped templates from disk and create the
// archetype + instance + promoted entry through the regular create paths, if
// none exist. Runs before the host accepts traffic so the first roster fetch
// already sees the templates.
string templatesRoot = Path.GetFullPath("../../templates", builder.Environment.ContentRootPath);
await TemplateBootLoader.EnsureTemplatesAsync(
    app.Services.GetRequiredService<EntityService>(),
    app.Services.GetRequiredService<NodeRegistry>(),
    app.Services.GetRequiredService<TypeRegistry>(),
    templatesRoot,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("TemplateBootLoader"),
    app.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);

app.Run();
