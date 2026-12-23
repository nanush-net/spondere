// Spondere client process - ASP.NET Core host. Serves the web UI assets and
// hosts the SignalR hubs that bridge the browser to the client-side engine,
// gate, tools, and projections.
using System.Diagnostics;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Spondere.Client;
using Spondere.Client.Auth;
using Spondere.Client.Configuration;
using Spondere.Client.Endpoints;
using Spondere.Client.Mcp;
using Spondere.Client.Hubs;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Client.Config;

// In dev, the working directory is the project source folder, where appsettings.json
// and wwwroot live. In a published binary, the user runs from anywhere, so those files
// sit next to the executable instead. When appsettings.json is in the working directory,
// the content root stays there (dev). When it is not, the content root moves to the
// executable's directory (publish).
string contentRoot = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"))
    ? Directory.GetCurrentDirectory()
    : AppContext.BaseDirectory;

WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = contentRoot,
});

// Read Client settings from configuration.
ClientSettings settings = builder.Configuration
    .GetSection("Client")
    .Get<ClientSettings>()!;

// The client's device root holds durable data: the credential and pool stores, crash drafts, and the pinned
// server certificate. In dev, a relative path resolves against the content root (the project source folder).
// In a published binary, a home-relative path (~/.spondere) resolves against the user's home directory, so the
// data survives a binary update. When the key is absent, the default device root applies.
string dataRoot = builder.Configuration["DataRoot"] ?? ClientDataLayout.DefaultDeviceRoot;
if (dataRoot.StartsWith("~/", StringComparison.Ordinal) || dataRoot == "~")
{
    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    dataRoot = dataRoot == "~" ? home : Path.Combine(home, dataRoot[2..]);
}
dataRoot = Path.GetFullPath(dataRoot, builder.Environment.ContentRootPath);
Directory.CreateDirectory(dataRoot);

// The user themes folder. Served read-only as static files so the browser can
// link a theme without a round trip through a hub.
string themesRoot = Path.Combine(dataRoot, "themes");
Directory.CreateDirectory(themesRoot);

// The client-to-server hop is TLS with a pinned certificate, and the server never serves plaintext, so the
// configured address must carry the https scheme. A settings file omitting it (or naming http://) would
// otherwise send the auth token, and any server-scope credential, unencrypted and unvalidated. The scheme
// is corrected rather than trusted, and the correction is logged after build so the settings file can be fixed.
string configuredServerUrl = settings.ServerUrl;
settings.ServerUrl = WithHttpsScheme(settings.ServerUrl);

// Authentication. Every request is authenticated by the opaque session token the browser carries, whether it
// arrives in the authorization header or, for a hub's WebSocket handshake, in the query string.
builder.Services
    .AddAuthentication(SessionTokenAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionTokenAuthenticationHandler>(
        SessionTokenAuthenticationHandler.SchemeName,
        configureOptions: null)
    .AddCookie("McpOAuthCallback", options =>
    {
        // Ephemeral cookie for the OAuth callback only. The remote handler calls
        // SignInAsync after the token exchange; the default scheme (SpondereSession)
        // does not support it, so a dedicated cookie scheme absorbs the sign-in.
        // The tab closes immediately after, so a short expiry is sufficient.
        options.ExpireTimeSpan = TimeSpan.FromMinutes(1);
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    })
    .AddOAuth<McpOAuthOptions, McpOAuthHandler>("McpOAuth", options =>
    {
        // Placeholders pass OAuthOptions validation at startup. The real per-server
        // values flow through AuthenticationProperties.Items at challenge time.
        // The browser listener is plain HTTP on loopback; a Secure correlation cookie
        // would not come back on the callback, so the policy follows the request scheme.
        // Lax lets the cookie ride the top-level GET redirect back from the provider;
        // SameSite=None without Secure would be rejected by the browser over HTTP.
        options.SignInScheme = "McpOAuthCallback";
        options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.CorrelationCookie.SameSite = SameSiteMode.Lax;

        options.Events.OnCreatingTicket = async context =>
        {
            McpOAuthService authService = context.HttpContext.RequestServices.GetRequiredService<McpOAuthService>();
            if (context.Properties.Items.TryGetValue("serverId", out string? serverId)
                && serverId is not null)
            {
                await authService.PersistTokensAsync(serverId, context.TokenResponse, context.HttpContext.RequestAborted).ConfigureAwait(false);
            }
        };
    });
builder.Services.AddAuthorization();

// SignalR. The hub protocol keeps its own JsonSerializerOptions (camelCase for
// the JS boundary, distinct from SpondereJson's snake_case storage format);
// string enums are added on top so the browser sees "Embedded"/"Pool", not 0/1.
// Detailed errors stay off: they send a hub method's exception text and stack trace to the
// browser, which names internal paths and types to anyone who can provoke a failure.
// The receive limit covers one max-size attachment as base64 (4/3 inflation) plus hub-invocation
// envelope headroom, so an over-cap paste reaches the staging code and comes back as a typed rejection
// instead of dying at this layer as an opaque connection error. Read from the configured cap; never a second literal.
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = false;
    options.MaximumReceiveMessageSize =
        (long)Math.Ceiling(settings.MaxAttachmentFileSizeBytes * 4.0 / 3.0) + 4096;
})
.AddJsonProtocol(options =>
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));



// Client services (existing composition).
builder.Services.AddSpondereClient(settings, dataRoot);

WebApplication app = builder.Build();

if (!string.Equals(configuredServerUrl, settings.ServerUrl, StringComparison.Ordinal))
{
    app.Logger.LogWarning(
        "Client ServerUrl was '{ConfiguredUrl}', which lacks the https scheme. Corrected to '{ServerUrl}' "
        + "for this run; the client-to-server hop is TLS with a pinned certificate, and the server never "
        + "serves plaintext. Update the settings file to silence this warning.",
        configuredServerUrl,
        settings.ServerUrl);
}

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

// User themes: raw CSS files from the device's themes folder, served as-is.
// The browser links exactly one of these at a time; the file is the user's own.
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(themesRoot),
    RequestPath = "/user-themes",
});

app.UseAuthentication();
app.UseAuthorization();

// Auth bootstrap routes. Mapped before the fallback, otherwise an unmapped auth request is answered with the
// app shell instead of a status.
app.MapClientAuthEndpoints();

// MCP OAuth routes. Mapped beside the client auth routes, before the SPA fallback.
app.MapMcpAuthEndpoints();

// Validation API. Read-only agent surface: runs the validation chains against sent or stored entities.
// No auth and no store write - it validates, it never imports or runs. The loopback listener is the containment.
app.MapValidationEndpoints();

// Hub endpoints. Every hub requires a session: the browser has no business invoking one before it has signed in.
app.MapHub<AdminHub>("/hubs/admin").RequireAuthorization();
app.MapHub<UserHub>("/hubs/user").RequireAuthorization();
app.MapHub<EntityHub>("/hubs/entity").RequireAuthorization();
app.MapHub<RunHub>("/hubs/run").RequireAuthorization();
app.MapHub<EditorHub>("/hubs/editor").RequireAuthorization();
app.MapHub<ConfigHub>("/hubs/config").RequireAuthorization();
app.MapHub<PoolHub>("/hubs/pool").RequireAuthorization();
app.MapHub<FilesystemHub>("/hubs/filesystem").RequireAuthorization();
app.MapHub<PolicyHub>("/hubs/policy").RequireAuthorization();
app.MapHub<StreamHub>("/hubs/stream").RequireAuthorization();
app.MapHub<GateHub>("/hubs/gate").RequireAuthorization();
app.MapHub<McpHub>("/hubs/mcp").RequireAuthorization();
app.MapHub<PreferencesHub>("/hubs/preferences").RequireAuthorization();

// SPA fallback for deep links.
app.MapFallbackToFile("index.html");

// Start the projection push bridge.
app.Services.GetRequiredService<StreamNotifier>().Start();
app.Services.GetRequiredService<EntityNotifier>().Start();
app.Services.GetRequiredService<RunNotifier>().Start();

// Open the OS default browser to the UI when configured. The listener is up
// at this point, so the page is ready to serve. Skipped in dev by default.
if (settings.OpenBrowserOnStart)
{
    string browserUrl = app.Urls.FirstOrDefault() ?? "http://localhost:9191";
    OpenBrowser(browserUrl);
}

app.Run();

/// <summary>Applies the https scheme to a configured server address that lacks it.</summary>
/// <remarks>
/// Three cases: an address already naming https passes through; one naming http has its scheme replaced,
/// because nothing on the far end can serve plaintext; an address naming no scheme has https prepended,
/// which covers the common omission of the scheme entirely. An address that still cannot be read as an
/// absolute URI after correction is refused rather than passed on to fail deeper at transport build time.
/// </remarks>
/// <param name="url">The configured server address.</param>
/// <returns>The address with the https scheme. Never null.</returns>
/// <exception cref="InvalidOperationException">The configured address is not a usable server address.</exception>
static string WithHttpsScheme(string url)
{
    if (string.IsNullOrWhiteSpace(url))
        throw new InvalidOperationException("Client ServerUrl is not configured.");

    string trimmed = url.Trim();

    if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        return trimmed;

    // The server only ever serves HTTPS, so an http:// address is a scheme mistake; the rest of the
    // address is kept as written.
    string corrected = trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        ? string.Concat("https://", trimmed.AsSpan("http://".Length))
        : $"https://{trimmed}";

    // The transport accepts whatever lands here, so an address this correction could not rescue is
    // refused with the reason, instead of a deep failure at the first connection.
    if (!Uri.TryCreate(corrected, UriKind.Absolute, out Uri? address) || address.Authority.Length == 0)
        throw new InvalidOperationException(
            $"Client ServerUrl '{url}' is not a usable server address. Set it to 'https://<host>:<port>'.");

    return corrected;
}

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

/// <summary>Opens the OS default browser to the given URL.</summary>
/// <param name="url">The URL to open.</param>
static void OpenBrowser(string url)
{
    try
    {
        ProcessStartInfo psi = new()
        {
            FileName = url,
            UseShellExecute = true,
        };

        // On Linux, UseShellExecute with a URL does not always work through xdg-open.
        // The platform-specific opener is used directly instead.
        if (OperatingSystem.IsLinux())
        {
            psi = new ProcessStartInfo
            {
                FileName = "xdg-open",
                Arguments = url,
                UseShellExecute = false,
            };
        }
        else if (OperatingSystem.IsMacOS())
        {
            psi = new ProcessStartInfo
            {
                FileName = "open",
                Arguments = url,
                UseShellExecute = false,
            };
        }

        Process.Start(psi);
    }
    catch
    {
        // Browser launch is a convenience, not a requirement. If the opener is
        // missing or fails, the user can navigate to the URL manually.
    }
}
