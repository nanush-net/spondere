using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Types;
using Spondere.Client.Demo.Nodes;
using Spondere.Client.Events;
using Spondere.Client.Projections;
using Spondere.Client.Server;
using Spondere.Client.Triggers;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Core.Content;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;
using Spondere.Engine.Runtime;
using Spondere.Engine.Validation;
using Spondere.Inference;
using Spondere.Nodes;

namespace Spondere.Client.Demo;

// Console demo for the chat projection (Checkpoint 4). Runs the existing
// entry -> llm graph with an event bus + projection engine wired in.
// Shows: events reduce into projection state, live tokens bind to state
// (Streaming), InferenceCompleted transitions state to Final, cache
// persists, catch-up on restart.
public static class ChatProjectionDemoRunner
{
    public static async Task RunAsync(ILoggerFactory loggerFactory)
    {
        string serverUrl = Environment.GetEnvironmentVariable("SpondereServerUrl")
            ?? "http://localhost:9192";

        string userId = Environment.GetEnvironmentVariable("SpondereUser")
            ?? "default";

        string cacheDir = Path.Combine(Path.GetTempPath(), "spondere-projection-cache");

        Console.WriteLine("=== Chat Projection Demo (Local Pool) ===");
        await RunLegAsync(
            loggerFactory,
            serverUrl,
            userId,
            cacheDir,
            isLocalPool: true);
    }

    private static async Task RunLegAsync(
        ILoggerFactory loggerFactory,
        string serverUrl,
        string userId,
        string cacheDir,
        bool isLocalPool)
    {
        string providerEndpoint = Environment.GetEnvironmentVariable("SpondereProviderUrl")
            ?? "http://localhost:11434";

        string modelId = Environment.GetEnvironmentVariable("SpondereModel")
            ?? "glm-5.3-flash:cloud";

        // --- Transport + content store (shared: server is source of truth) ---
        ServerTransport transport = new(
            new HttpClient { BaseAddress = new Uri(serverUrl) },
            userId);

        RemoteContentStore contentStore = new(transport);
        RemoteEventStreamStore eventStore = new(transport);
        RemoteEventStreamService eventStreamService = new(transport);

        // --- Event bus registry (replaces ConsoleEventSink) ---
        EventBusRegistry busRegistry = new(eventStore);

        // --- Inference dispatcher ---
        IInferenceDispatcher dispatcher = new InferenceDispatcher(
            new HttpClient(),
            providerEndpoint,
            new OpenAIAdapter(loggerFactory.CreateLogger<OpenAIAdapter>()),
            loggerFactory.CreateLogger<InferenceDispatcher>());

        // --- Registries ---
        NodeRegistry nodeRegistry = new();
        CapabilityRegistry capabilityRegistry = new();

        nodeRegistry.Register(new ChatEntryNode("Write a 1 paragraph (5 lines) story about a robot learning to paint."));
        nodeRegistry.Register(new LlmNode());

        capabilityRegistry.RegisterApplicationScopedCapability(
            CapabilityNames.Inference,
            typeof(IInferenceDispatcher),
            dispatcher);

        capabilityRegistry.RegisterNodeScopedCapability(
            CapabilityNames.ContentStream,
            typeof(IContentStream),
            (run, node) => new ContentStream(node.NodeId, node.NodeType, run.RunId));

        capabilityRegistry.RegisterRunScopedCapability(
            CapabilityNames.RunControl,
            typeof(IRunControl),
            run => new RunControlProvider(run));

        // --- Type registry ---
        TypeRegistry typeRegistry = new();

        typeRegistry.RegisterDefinition(new TypeDefinition
        {
            TypeName = "Spondere.ModelRef",
            ClrType = typeof(ModelRef),
            Category = TypeCategory.Resource,
            SupportsPool = true,
            SupportsFreeForm = false,
            PoolName = "spondere.models"
        });
        typeRegistry.RegisterDefinition(new TypeDefinition
        {
            TypeName = "Spondere.SystemPrompt",
            ClrType = typeof(string),
            Category = TypeCategory.Resource,
            SupportsPool = true,
            SupportsFreeForm = true,
            PoolName = "spondere.prompts"
        });
        typeRegistry.RegisterValidator(new ModelPoolValidator());

        // --- Graph: entry -> llm ---
        List<GraphNode> nodes =
        [
            new("entry", ChatEntryNode.NodeType),
            new("llm", LlmNode.NodeType),
        ];

        List<GraphEdge> edges =
        [
            new("entry", "user_message", "llm", "user_message"),
        ];

        DemoGraph graph = new(nodes, edges, "entry");

        // --- Validate ---
        ValidationOutcome outcome = GraphValidator.Validate(graph.Nodes, graph.Edges, nodeRegistry);
        if (outcome.Graph is null)
        {
            Console.WriteLine("validation failed:");
            foreach (ValidationIssue issue in outcome.Report!.Issues)
                Console.WriteLine($"  [{issue.Check}] {issue.Key ?? "-"}: {issue.Problem}");
            return;
        }

        ValidatedGraph validated = outcome.Graph;
        ArchetypeGraph archetypeGraph = validated.ArchetypeGraph;

        // --- Extract config surface ---
        ExtractionOutcome extraction = ConfigSurfaceExtractor.Extract(archetypeGraph, nodeRegistry, typeRegistry);
        if (extraction.HasIssues)
        {
            Console.WriteLine("config surface extraction failed:");
            foreach (ConfigIssue issue in extraction.Issues)
                Console.WriteLine($"  [{issue.IssueType}] {issue.Key}: {issue.Message}");
            return;
        }

        // --- Store<T>: persist archetype and instance ---
        RemoteEntityStore<Archetype> archetypeEntityStore = new(transport, "archetypes", a => a.Id);
        RemoteEntityStore<Instance> instanceEntityStore = new(transport, "instances", i => i.Id);

        List<LayoutSection> layoutSections = new();
        foreach (GraphNode node in validated.Nodes)
        {
            List<LayoutItem> items = extraction.Surface.Inputs
                .Where(i => i.NodeId == node.NodeId)
                .Select(i => new LayoutItem(i.Key, null))
                .ToList();
            layoutSections.Add(new LayoutSection(node.NodeId, null, collapsible: true, items));
        }
        ConfigPageLayout layout = new(layoutSections);

        Archetype archetype = new(
            id: Guid.NewGuid().ToString("N"),
            name: null,
            graph: archetypeGraph,
            layout: layout,
            validationHash: validated.GraphHash);

        Archetype persistedArchetype = await archetypeEntityStore.CreateAsync(archetype, CancellationToken.None);

        // --- Build profile ---
        Dictionary<string, ConfigEntry> profileValues = new()
        {
            ["llm.system_prompt"] = new ConfigEntry(
                ConfigSource.FreeForm,
                "You are a helpful assistant. Keep responses concise."),
            ["llm.model"] = new ConfigEntry(
                ConfigSource.Pool,
                new ModelRef { Pool = "local", ModelId = modelId }),
        };
        Profile profile = new(profileValues);

        // --- Build instance ---
        Instance instance = new(
            id: Guid.NewGuid().ToString("N"),
            name: null,
            archetypeRef: persistedArchetype.Id,
            profile: profile,
            isPublic: true,
            description: "Chat projection demo",
            category: "demo",
            tags: ["chat", "projection"]);

        Instance persistedInstance = await instanceEntityStore.CreateAsync(instance, CancellationToken.None);

        // --- Validate + resolve config ---
        ConfigValidationReport validationReport = ConfigValidator.Validate(extraction.Surface, persistedInstance.Profile);
        if (validationReport.HasIssues)
        {
            Console.WriteLine("config validation failed:");
            foreach (ConfigIssue issue in validationReport.Issues)
                Console.WriteLine($"  [{issue.IssueType}] {issue.Key}: {issue.Message}");
            return;
        }

        PoolContext poolContext = new()
        {
            PoolType = PoolType.Local,
            Entries = [new PoolEntry { Id = modelId }]
        };

        ConfigResolver resolver = new(typeRegistry);
        ResolutionResult resolution = await resolver.ResolveAsync(
            extraction.Surface,
            persistedInstance.Profile,
            poolContext,
            CancellationToken.None);

        if (resolution.HasIssues)
        {
            Console.WriteLine("config resolution failed:");
            foreach (ConfigIssue issue in resolution.Issues)
                Console.WriteLine($"  [{issue.IssueType}] {issue.Key}: {issue.Message}");
            return;
        }

        // --- Event stream (server-side compound creation: entity + tape + StreamCreated) ---
        EventStream eventStream = await eventStreamService.CreateAsync(
            "Chat Projection Demo",
            instanceRef: persistedInstance.Id,
            CancellationToken.None);
        string eventStreamId = eventStream.Id;
        Console.WriteLine($"event stream: {eventStreamId}");

        // --- Projection setup ---
        StateCache stateCache = new(cacheDir, loggerFactory.CreateLogger<StateCache>());
        ContentCache contentCache = new(
            contentStore,
            Path.Combine(cacheDir, "content"),
            loggerFactory.CreateLogger<ContentCache>());

        ProjectionDefinition projectionDef = ChatProjectionDefinition.Create(eventStreamId);
        ProjectionEngine engine = new(projectionDef, eventStore, busRegistry, stateCache, contentCache);

        engine.StateChanged += (state, _) =>
        {
            PrintProjectionState(state);
        };

        Console.WriteLine("activating projection...");
        await engine.ActivateAsync(CancellationToken.None);
        Console.WriteLine("projection activated.");

        // --- Runtime ---
        IEventBus bus = busRegistry.GetOrCreate(eventStreamId);

        GraphRuntime runtime = new(
            bus,
            loggerFactory,
            validated,
            nodeRegistry,
            capabilityRegistry,
            contentStore,
            resolution.Config);

        // Wire content stream creation -> projection engine.
        runtime.ContentStreamCreated += engine.OnContentStreamCreated;

        runtime.Init();

        // --- Trigger ---
        TriggerRegistry triggerRegistry = new();
        triggerRegistry.Register(new ManualTrigger());

        TriggerRouter router = new(triggerRegistry);
        router.Bind("demo.manual", runtime, graph.EntryNodeId);

        Console.WriteLine("triggering run...");
        router.InvokeTrigger("demo.manual");

        if (runtime.RunCompletion is not null)
            await runtime.RunCompletion;

        Console.WriteLine();
        Console.WriteLine("=== Final projection state ===");
        PrintProjectionState(engine.CurrentState);

        // --- Deactivate: save cache ---
        await engine.DeactivateAsync(CancellationToken.None);
        Console.WriteLine();
        Console.WriteLine("projection deactivated, cache saved.");

        // --- Verify cache file exists ---
        string cacheFilePath = Path.Combine(cacheDir, $"{eventStreamId}.chat.cache.json");
        if (File.Exists(cacheFilePath))
            Console.WriteLine($"cache file: {cacheFilePath}");
        else
            Console.WriteLine("WARNING: cache file not found.");

        Console.WriteLine();
    }

    private static void PrintProjectionState(ProjectionState state)
    {
        Console.WriteLine("--- projection state ---");

        foreach (KeyValuePair<string, object?> slot in state.ValueSlots)
            Console.WriteLine($"  {slot.Key}: {slot.Value ?? "(null)"}");

        foreach (KeyValuePair<string, List<CollectionItem>> slot in state.CollectionSlots)
        {
            Console.WriteLine($"  {slot.Key} ({slot.Value.Count} items):");
            foreach (CollectionItem item in slot.Value)
            {
                Console.Write("    { ");
                Console.Write(string.Join(", ", item.Fields.Select(f => $"{f.Key}={f.Value}")));
                Console.WriteLine(" }");
            }
        }

        Console.WriteLine($"  last_seq: {state.LastSeq}");
    }
}
