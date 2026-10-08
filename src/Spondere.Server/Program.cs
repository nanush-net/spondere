using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Inference;
using Spondere.Inference;
using Spondere.Server.Endpoints;
using Spondere.Server.Inference;
using Spondere.Server.Stores;

// Boot: derive seq floor as max of persistent cursor and stream tips, create
// the shared sequencer, compose the store registries and event stream service,
// wire inference dispatch, and start the HTTP host. The server owns seq
// assignment and durability - the client never assigns seq. User scoping: all
// storage paths are {dataRoot}/{userId}/... via User-Id header (default: "default").
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Logging.AddSimpleConsole(options => options.SingleLine = true);

// The wire format is snake_case - shared serialization settings.
// The server's HTTP JSON options must match so request body binding and
// response serialization use the same property names as the persisted stream.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

string dataRoot = builder.Configuration["DataRoot"]
    ?? throw new InvalidOperationException("DataRoot is not configured.");

string root = Path.GetFullPath(dataRoot, builder.Environment.ContentRootPath);
Directory.CreateDirectory(root);

long floor = Math.Max(
    EventSequencer.LoadCursor(root),
    FileEventStreamStore.RecoverMaxSeq(root));

EventSequencer sequencer = new(root, floor);
StoreRegistry storeRegistry = new(root);
ContentStoreRegistry contentStoreRegistry = new(root);

builder.Services.AddSingleton(sequencer);
builder.Services.AddSingleton(contentStoreRegistry);
builder.Services.AddSingleton(storeRegistry);
builder.Services.AddSingleton(sp => new EventStreamService(
    root,
    sp.GetRequiredService<EventSequencer>(),
    sp.GetRequiredService<StoreRegistry>(),
    sp.GetRequiredService<ILogger<EventStreamService>>()));

// Inference dispatch hosting.
string inferenceEndpoint = builder.Configuration["Inference:Endpoint"]
    ?? throw new InvalidOperationException("Inference:Endpoint is not configured.");

builder.Services.AddSingleton<InferenceSessionManager>();
builder.Services.AddSingleton<InferenceRequestHandler>();
builder.Services.AddSingleton<OpenAIAdapter>();
builder.Services.AddSingleton<IInferenceAdapter>(sp => sp.GetRequiredService<OpenAIAdapter>());
builder.Services.AddSingleton<InferenceDispatcher>(sp =>
{
    ILoggerFactory loggerFactory = sp.GetRequiredService<ILoggerFactory>();
    return new InferenceDispatcher(
        new HttpClient(),
        inferenceEndpoint,
        sp.GetRequiredService<IInferenceAdapter>(),
        loggerFactory.CreateLogger<InferenceDispatcher>());
});

WebApplication app = builder.Build();

app.MapEventStreamEndpoints(app.Services.GetRequiredService<EventStreamService>());
app.MapContentStoreEndpoints();
app.MapInferenceEndpoints();
app.MapStoreEndpoints(storeRegistry);

app.Run();