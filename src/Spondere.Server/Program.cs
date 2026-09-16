using System.Text.Json;
using Spondere.Server.Endpoints;
using Spondere.Server.Stores;

// Boot: derive seq floor as max of persistent cursor and stream tips, create
// the shared sequencer, compose the store registry, and start the HTTP host.
// The server owns seq assignment and durability - the client never assigns seq.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// The wire format is snake_case - shared serialization settings (D-ES-022).
// The server's HTTP JSON options must match so request body binding and
// response serialization use the same property names as the persisted stream.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
});

string dataRoot = builder.Configuration["DataRoot"]
    ?? throw new InvalidOperationException("DataRoot is not configured.");

string root = Path.GetFullPath(dataRoot, builder.Environment.ContentRootPath);
Directory.CreateDirectory(root);

long floor = Math.Max(
    EventSequencer.LoadCursor(root),
    FileEventStore.RecoverMaxSeq(root));

EventSequencer sequencer = new(root, floor);
EventStoreRegistry registry = new(root, sequencer);

builder.Services.AddSingleton(registry);

WebApplication app = builder.Build();

app.MapEventStoreEndpoints();

app.Run();