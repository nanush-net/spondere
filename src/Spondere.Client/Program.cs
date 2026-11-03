// Spondere client process - ASP.NET Core host. Serves the web UI assets and
// hosts the SignalR hubs that bridge the browser to the client-side engine,
// gate, tools, and projections.
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Spondere.Client;
using Spondere.Client.Auth;
using Spondere.Client.Configuration;
using Spondere.Client.Endpoints;
using Spondere.Client.Hubs;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Config;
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
// Detailed errors stay off: they send a hub method's exception text and stack trace to the
// browser, which names internal paths and types to anyone who can provoke a failure.
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = false;
})
.AddJsonProtocol(options =>
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));



// Client services (existing composition).
builder.Services.AddSpondereClient(settings);

// ProjectionService with identity dispatch - IHubContext is thread-safe,
// no UI thread marshalling needed in the web UI.
builder.Services.AddProjectionService(action => action());

builder.Services.AddRunService();

WebApplication app = builder.Build();

// The browser hop carries no TLS. It never crosses a network - the browser runs on this machine and reaches a
// loopback address - so there is no wire to protect and nothing to certify. That property is what makes plaintext
// acceptable here, so it is enforced rather than assumed: a listener bound to a routable address would publish
// the UI, its session token, and every hub call to the network in the clear.
if (settings.EnforceLoopback)
{
    EnsureLoopbackListener(app.Configuration);
}
else
{
    app.Logger.LogWarning(
        "Client:EnforceLoopback is false. The browser listener is served without TLS and may be reachable from "
        + "other machines, where its traffic is readable on the network.");
}

// Static files (production: Vite build output in artifacts/wwwroot).
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

// Auth bootstrap routes. Mapped before the fallback, otherwise an unmapped auth request is answered with the
// app shell instead of a status.
app.MapClientAuthEndpoints();

// Hub endpoints. Every hub requires a session: the browser has no business invoking one before it has signed in.
app.MapHub<EntityHub>("/hubs/entity").RequireAuthorization();
app.MapHub<RunHub>("/hubs/run").RequireAuthorization();
app.MapHub<EditorHub>("/hubs/editor").RequireAuthorization();
app.MapHub<ConfigHub>("/hubs/config").RequireAuthorization();
app.MapHub<PoolHub>("/hubs/pool").RequireAuthorization();
app.MapHub<ProjectsHub>("/hubs/projects").RequireAuthorization();
app.MapHub<StreamHub>("/hubs/stream").RequireAuthorization();

// SPA fallback for deep links.
app.MapFallbackToFile("index.html");

// Start the projection push bridge.
app.Services.GetRequiredService<StreamNotifier>().Start();
app.Services.GetRequiredService<EntityNotifier>().Start();
app.Services.GetRequiredService<RunNotifier>().Start();

app.Run();

/// <summary>Refuses to start when the browser listener would be reachable from another machine.</summary>
/// <param name="configuration">The application's configuration, which carries the listener addresses.</param>
/// <exception cref="InvalidOperationException">A configured listener address is not a loopback address.</exception>
static void EnsureLoopbackListener(IConfiguration configuration)
{
    foreach (string url in BrowserListenerUrls(configuration))
    {
        if (IsLoopback(url))
            continue;

        throw new InvalidOperationException(
            $"The browser listener is configured for '{url}', which is reachable from other machines, and that "
            + "hop carries no TLS. Bind a loopback address, or set Client:EnforceLoopback to false to serve the UI "
            + "in the clear deliberately.");
    }
}

/// <summary>Reports whether a listener address is reachable only from this machine.</summary>
/// <remarks>
/// Kestrel also accepts a wildcard host (<c>*</c> or <c>+</c>), which means every local address. Neither survives
/// parsing into a URI, so an address that cannot be shown to be loopback is answered with false rather than
/// skipped - the guard is worth nothing if an address it cannot read passes.
/// </remarks>
/// <param name="url">The listener address to classify.</param>
/// <returns>True when the address is a loopback address.</returns>
static bool IsLoopback(string url)
{
    return Uri.TryCreate(url, UriKind.Absolute, out Uri? address) && address.IsLoopback;
}

/// <summary>Lists the addresses the browser listener may bind.</summary>
/// <remarks>
/// Kestrel takes addresses from two places: the <c>urls</c> key (which covers <c>--urls</c> and
/// <c>ASPNETCORE_URLS</c>) and the endpoint sections. Both are read here, because the guard is worth nothing if
/// it only sees the file it was written against.
/// </remarks>
/// <param name="configuration">The application's configuration.</param>
/// <returns>The configured addresses, in no particular order. Never null.</returns>
static IEnumerable<string> BrowserListenerUrls(IConfiguration configuration)
{
    string? urls = configuration["urls"];
    if (!string.IsNullOrWhiteSpace(urls))
    {
        foreach (string url in urls.Split(';', StringSplitOptions.RemoveEmptyEntries))
            yield return url.Trim();
    }

    foreach (IConfigurationSection endpoint in configuration.GetSection("Kestrel:Endpoints").GetChildren())
    {
        string? url = endpoint["Url"];
        if (!string.IsNullOrWhiteSpace(url))
            yield return url;
    }
}
