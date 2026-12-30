using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Inference;
using Spondere.Core.Crypto;
using Spondere.Core.Persistence;
using Spondere.Inference;
using Spondere.Server.Auth;
using Spondere.Server.Endpoints;
using Spondere.Server.Inference;
using Spondere.Server.Stores;

// Boot: derive the seq floor as the max of the persistent cursor and the stream
// tips, create the shared sequencer, compose the store registries and the event
// stream service, wire inference dispatch, and start the HTTP host. The server
// owns seq assignment and durability; the client never assigns seq. Every path
// is resolved by the data layout: user-scope data sits under the user's own
// directory, where the user is the one the request's auth token names, and
// installation-scope data sits directly under the root.
// In dev, the working directory is the project source folder, where appsettings.json
// lives. In a published binary, the user runs from anywhere, so appsettings.json sits
// next to the executable instead. When appsettings.json is in the working directory,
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

builder.Logging.AddSimpleConsole(options => options.SingleLine = true);

// The wire format is snake_case. The server's HTTP JSON options must match, so
// request body binding and response serialization use the same property names
// as the persisted stream.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

string dataRoot = builder.Configuration["DataRoot"]
    ?? throw new InvalidOperationException("DataRoot is not configured.");

// Expand a leading ~ to the user's home directory so the same settings file
// works in dev (relative path) and in a published binary (home-relative path).
if (dataRoot.StartsWith("~/", StringComparison.Ordinal) || dataRoot == "~")
{
    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    dataRoot = dataRoot == "~" ? home : Path.Combine(home, dataRoot[2..]);
}

string root = Path.GetFullPath(dataRoot, builder.Environment.ContentRootPath);
Directory.CreateDirectory(root);

ServerDataLayout folderLayout = new(root);

// The server's own certificate authority. The server has no browser, so nothing here touches
// the OS trust store: the certificate exists for the client to validate on its side.
CertificateAuthority certificateAuthority = new(folderLayout.CertsRoot, "Spondere Server");
X509Certificate2 serverCertificate = (await certificateAuthority.LoadAsync(CancellationToken.None)
    ?? await certificateAuthority.GenerateAsync(CancellationToken.None)).component;

long floor = Math.Max(
    EventSequencer.LoadCursor(folderLayout),
    FileEventStreamStore.RecoverMaxSeq(folderLayout.Root));

EventSequencer sequencer = new(folderLayout, floor);
builder.Services.AddSingleton(sp => new StoreRegistry(folderLayout, sp.GetRequiredService<ILoggerFactory>()));
ContentStoreRegistry contentStoreRegistry = new(folderLayout);
FilePoolStore poolStore = new(folderLayout.PoolsRoot);

// The server's credential store is sealed with a key of its own, not with a user password: it has to dispatch
// inference after a restart with nobody signed in. The key is loaded here, before the host accepts traffic, so
// no request waits on the file.
ServerKeyProvider serverKeyProvider = new(folderLayout.CertsRoot);
await serverKeyProvider.LoadAsync(CancellationToken.None);

ProtectedSecretStore secretStore = new(
    new FileSecretStore(folderLayout.SecretsRoot),
    () => serverKeyProvider.Key);

UserStore userStore = await UserStore.LoadAsync(folderLayout, CancellationToken.None);
AuthTokenRegistry authTokenRegistry = await AuthTokenRegistry.LoadAsync(
    folderLayout.AuthTokensFilePath, CancellationToken.None);
PairingTokenStore pairingTokens = await PairingTokenStore.LoadAsync(
    folderLayout.PairingTokensFilePath, CancellationToken.None);
FailureThrottle loginThrottle = new();
FailureThrottle passwordThrottle = new();

builder.Services.AddSingleton(userStore);
builder.Services.AddSingleton(pairingTokens);
builder.Services.AddSingleton(serverKeyProvider);
builder.Services.AddSingleton(authTokenRegistry);
builder.Services.AddSingleton(sequencer);
builder.Services.AddSingleton(contentStoreRegistry);
builder.Services.AddSingleton(poolStore);
builder.Services.AddSingleton(folderLayout);
builder.Services.AddSingleton(sp => new PolicyStoreRegistry(
    sp.GetRequiredService<ServerDataLayout>(),
    sp.GetRequiredService<StoreRegistry>()));
builder.Services.AddSingleton(sp => new EventStreamService(
    sp.GetRequiredService<EventSequencer>(),
    sp.GetRequiredService<StoreRegistry>(),
    sp.GetRequiredService<ServerDataLayout>(),
    sp.GetRequiredService<ILogger<EventStreamService>>()));
builder.Services.AddSingleton(sp => new StreamFolderService(
    sp.GetRequiredService<StoreRegistry>(),
    sp.GetRequiredService<ILogger<StreamFolderService>>()));

builder.Services.AddSingleton(sp => new ArchiveService(
    sp.GetRequiredService<StoreRegistry>(),
    sp.GetRequiredService<ServerDataLayout>(),
    sp.GetRequiredService<EventStreamService>(),
    sp.GetRequiredService<ILogger<ArchiveService>>()));

builder.Services.AddSingleton(sp => new SharingService(
    sp.GetRequiredService<StoreRegistry>(),
    sp.GetRequiredService<ServerDataLayout>(),
    sp.GetRequiredService<ILogger<SharingService>>()));

// Inference dispatch hosting. The provider, the endpoint, and the credential all
// come from the request's resolved references, looked up in this server's
// own pool. Nothing on the wire supplies a URL.
builder.Services.AddSingleton<ISecretStore>(secretStore);
builder.Services.AddSingleton<IInferenceAdapterRegistry>(sp =>
{
    InferenceAdapterRegistry registry = new();
    registry.Register("oai-v1-chat-completions", new OpenAIAdapter(sp.GetRequiredService<ILogger<OpenAIAdapter>>()));
    registry.Register("oai-v1-responses", new OpenAIResponsesAdapter(sp.GetRequiredService<ILogger<OpenAIResponsesAdapter>>(), ResponsesApiProfile.Standard));
    return registry;
});

builder.Services.AddSingleton(sp => new ProviderModelProbe(
    new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(5),
    },
    sp.GetRequiredService<ILogger<ProviderModelProbe>>()));
builder.Services.AddSingleton(sp => new ServerProviderModelService(
    poolStore,
    secretStore,
    sp.GetRequiredService<ProviderModelProbe>(),
    sp.GetRequiredService<ILogger<ServerProviderModelService>>()));
builder.Services.AddSingleton<InferenceSessionManager>();
builder.Services.AddSingleton<InferenceRequestHandler>();
builder.Services.AddSingleton<ServerEndpointResolver>();
builder.Services.AddSingleton(sp => new InferenceDispatcher(
    new HttpClient(),
    sp.GetRequiredService<IInferenceAdapterRegistry>(),
    sp.GetRequiredService<ISecretStore>(),
    sp.GetRequiredService<ILogger<InferenceDispatcher>>(),
    folderLayout.DumpsRoot));

// The listener's certificate comes from the data root, so it is configured here rather than in
// the settings file, which cannot name a path that varies per installation.
builder.WebHost.ConfigureKestrel(options =>
    options.ConfigureHttpsDefaults(https => https.ServerCertificate = serverCertificate));

WebApplication app = builder.Build();

// Every route below refuses a caller without a token this server issued. The auth routes exempt themselves, so
// this is registered once and applies to whatever is mapped after it.
app.UseMiddleware<AuthTokenValidator>();

app.MapAuthEndpoints(
    userStore,
    authTokenRegistry,
    loginThrottle,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("AuthEndpoints"));

app.MapEventStreamEndpoints(app.Services.GetRequiredService<EventStreamService>(), userStore);
app.MapContentStoreEndpoints();
app.MapInferenceEndpoints();
app.MapStoreEndpoints(app.Services.GetRequiredService<StoreRegistry>(), userStore);
app.MapSharedEndpoints(
    app.Services.GetRequiredService<SharingService>(),
    userStore);
app.MapPolicyEndpoints(app.Services.GetRequiredService<PolicyStoreRegistry>(), userStore);
app.MapArchiveEndpoints(app.Services.GetRequiredService<ArchiveService>());
app.MapPoolEndpoints(poolStore);
app.MapPairingEndpoints(pairingTokens);
// The listen addresses an admin may point a pairing token at: exactly what Kestrel binds, normalized to host:port.
// Read from configuration rather than app.Urls, which is not guaranteed to be populated before the server starts.
IReadOnlyList<string> serverAddresses = AdminEndpoints.NormalizeAddresses(ConfiguredListenAddresses(app));

app.MapAdminEndpoints(
    userStore,
    authTokenRegistry,
    pairingTokens,
    serverCertificate,
    serverAddresses,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("AdminEndpoints"));
app.MapUserEndpoints(
    userStore,
    authTokenRegistry,
    passwordThrottle,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("UserEndpoints"));
app.MapUserDirectoryEndpoints(userStore);
app.MapSecretEndpoints(secretStore, userStore);
app.MapProviderEndpoints(app.Services.GetRequiredService<ServerProviderModelService>());

// The first pairing token is issued once the listener is up, because the address it carries is the one the
// listener actually bound. A server that already has a user has an admin who can issue tokens, so nothing is
// printed and nothing is left lying around.
app.Lifetime.ApplicationStarted.Register(() =>
{
    if (userStore.HasUsers())
        return;

    _ = Task.Run(async () =>
    {
        (string pairingToken, DateTimeOffset expiresAt) = await pairingTokens.IssueAsync(
            ServerAddressOf(app),
            CertificatePin.FingerprintOf(serverCertificate),
            CancellationToken.None);

        app.Logger.LogWarning(
            "Pair this client within {Minutes} minutes: {PairingToken}",
            (int)(expiresAt - DateTimeOffset.UtcNow).TotalMinutes,
            pairingToken);
    });
});

app.Run();

// The listen addresses from configuration ("urls" carries the appsettings "Urls" value and the
// ASPNETCORE_URLS / DOTNET_URLS environment variables). Falls back to app.Urls when unset.
static IReadOnlyList<string> ConfiguredListenAddresses(WebApplication app)
{
    string? configured = app.Configuration["urls"];
    if (!string.IsNullOrWhiteSpace(configured))
        return configured.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    return [.. app.Urls];
}

// The address a client should reach this server on. The listener's own URL is authoritative; the fallback only
// covers a host started with no explicit URL, where the default HTTPS port applies.
static string ServerAddressOf(WebApplication app)
{
    foreach (string url in app.Urls)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return $"{uri.Host}:{uri.Port}";
    }

    return "localhost:9192";
}
