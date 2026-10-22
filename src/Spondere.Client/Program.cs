// Spondere client process - ASP.NET Core host. Serves the web UI assets and
// hosts the SignalR hubs that bridge the browser to the client-side engine,
// gate, tools, and projections.
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Spondere.Client.Auth;
using Spondere.Client.Configuration;
using Spondere.Client.Endpoints;
using Spondere.Client.Hubs;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Config;
using Spondere.Core.Crypto;
using Spondere.Engine.Registries;

// The web root lives in the repo-level artifacts/ tree (git-ignored build
// output), not in src/. The path is relative to the content root, which is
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

// The client's own certificate authority, separate from the server's. It exists so the browser
// can reach this process over HTTPS; the server's certificate plays no part in it.
string certDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".spondere", "certs");
CertificateAuthority certificateAuthority = new(certDirectory, "Spondere Client");
(X509Certificate2 caRoot, X509Certificate2 component) clientCertificates =
    await certificateAuthority.LoadAsync(CancellationToken.None)
    ?? await certificateAuthority.GenerateAsync(CancellationToken.None);

// The browser reaches this process over HTTPS, so its root has to be in the OS trust store or
// the browser shows a warning on every visit. This is the client's only elevation prompt; the
// check runs every start because a store can be reset between runs.
ITrustStoreInstaller trustStore = TrustStoreInstallers.ForCurrentPlatform();
if (!await trustStore.IsInstalledAsync(clientCertificates.caRoot, CancellationToken.None))
    await trustStore.InstallAsync(clientCertificates.caRoot, CancellationToken.None);

// Authentication. Every request is authenticated by the opaque session token the browser carries, whether it
// arrives in the authorization header or, for a hub's WebSocket handshake, in the query string.
builder.Services
    .AddAuthentication(SessionTokenAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionTokenAuthenticationHandler>(
        SessionTokenAuthenticationHandler.SchemeName,
        configureOptions: null);
builder.Services.AddAuthorization();

// SignalR. The hub protocol keeps its own JsonSerializerOptions (camelCase for
// the JS boundary, distinct from SpondereJson's snake_case storage format);
// string enums are added on top so the browser sees "Embedded"/"Pool", not 0/1.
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

// The listener's certificate comes from the user's certificate directory, so it is configured
// here rather than in the settings file, which cannot name a path that varies per installation.
builder.WebHost.ConfigureKestrel(options =>
    options.ConfigureHttpsDefaults(https => https.ServerCertificate = clientCertificates.component));

WebApplication app = builder.Build();

// Static files (production: Vite build output in artifacts/wwwroot).
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

// Auth bootstrap routes. Mapped before the fallback, otherwise an unmapped auth request is answered with the
// app shell instead of a status.
app.MapClientAuthEndpoints();

// Hub endpoints. Both hubs require a session: the browser has no business invoking one before it has signed in.
app.MapHub<GlobalHub>("/hubs/roster").RequireAuthorization();
app.MapHub<StreamHub>("/hubs/stream").RequireAuthorization();

// SPA fallback for deep links.
app.MapFallbackToFile("index.html");

// Start the projection push bridge.
app.Services.GetRequiredService<StreamNotifier>().Start();
app.Services.GetRequiredService<RosterNotifier>().Start();
app.Services.GetRequiredService<RunNotifier>().Start();

// First-run bootstrap: load the shipped templates from disk and create the
// archetype, instance, and promoted entry through the regular create paths, if
// none exist. Runs before the host accepts traffic so the first roster fetch
// already sees the templates.
string templatesRoot = Path.GetFullPath("../../templates", builder.Environment.ContentRootPath);
await TemplateBootLoader.EnsureTemplatesAsync(
    app.Services.GetRequiredService<EntityService>(),
    app.Services.GetRequiredService<NodeRegistry>(),
    app.Services.GetRequiredService<TypeRegistry>(),
    app.Services.GetRequiredService<ProjectionDefinitionRegistry>(),
    templatesRoot,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("TemplateBootLoader"),
    app.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);

app.Run();
