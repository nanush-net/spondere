using System.Net.Http;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Types;
using Spondere.Client.Demo.Nodes;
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

internal sealed record DemoGraph(IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges, string EntryNodeId);

// LLM vertical slice demo runner. Two legs:
// Leg A: local pool - InferenceDispatcher direct to localhost provider.
// Leg B: server pool - RemoteInferenceDispatcher through Spondere server.
// Both legs stream tokens to console via IContentStream channel subscription.
// Config values (system_prompt, model) come from a profile, resolved at
// pre-execution, injected into NodeContext for unconnected LlmNode inputs.
public static class LlmDemoRunner
{
    public static async Task RunAsync(ILoggerFactory loggerFactory)
    {
        string serverUrl = Environment.GetEnvironmentVariable("SpondereServerUrl")
            ?? "http://localhost:9192";

        string userId = Environment.GetEnvironmentVariable("SpondereUser")
            ?? "default";

        Console.WriteLine("=== Leg A: Local Pool ===");
        await RunLegAsync(
            loggerFactory,
            serverUrl,
            userId,
            poolPrefix: "local",
            isLocalPool: true);

        Console.WriteLine();
        Console.WriteLine("=== Leg B: Server Pool ===");
        await RunLegAsync(
            loggerFactory,
            serverUrl,
            userId,
            poolPrefix: "server",
            isLocalPool: false);
    }

    private static async Task RunLegAsync(
        ILoggerFactory loggerFactory,
        string serverUrl,
        string userId,
        string poolPrefix,
        bool isLocalPool)
    {
        string providerEndpoint = Environment.GetEnvironmentVariable("SpondereProviderUrl")
            ?? "http://localhost:11434";

        string modelId = Environment.GetEnvironmentVariable("SpondereModel")
            ?? "llama3.1";

        // --- Transport + content store (shared: server is source of truth) ---
        ServerTransport transport = new(
            new HttpClient { BaseAddress = new Uri(serverUrl) },
            userId);

        RemoteContentStore contentStore = new(transport);
        RemoteEventStreamService eventStreamService = new(transport);

        // --- Inference dispatcher (leg-specific) ---
        IInferenceDispatcher dispatcher;
        if (isLocalPool)
        {
            dispatcher = new InferenceDispatcher(
                new HttpClient(),
                providerEndpoint,
                new OpenAIAdapter(loggerFactory.CreateLogger<OpenAIAdapter>()),
                loggerFactory.CreateLogger<InferenceDispatcher>());
        }
        else
        {
            dispatcher = new RemoteInferenceDispatcher(
                new HttpClient(),
                serverUrl,
                userId);
        }

        // --- Registries ---
        NodeRegistry nodeRegistry = new();
        CapabilityRegistry capabilityRegistry = new();

        // Register nodes.
        nodeRegistry.Register(new ChatEntryNode("What is 2+2?"));
        nodeRegistry.Register(new LlmNode());

        // Register capabilities.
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

        // --- Type registry: system types (Spondere.ModelRef, Spondere.SystemPrompt) ---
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

        // Alpha: no prompt pool, so spondere.prompts has no validator.
        typeRegistry.RegisterValidator(new ModelPoolValidator());

        // --- Graph: entry -> llm ---
        // Only user_message is wired (port). system_prompt and model are
        // unconnected, auto-surfaced (Resource types, L3, D-GE-015) - they
        // come from the config profile, not from edges.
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
            {
                Console.WriteLine($"  [{issue.Check}] {issue.Key ?? "-"}");
                Console.WriteLine($"    problem:    {issue.Problem}");
                Console.WriteLine($"    resolution: {issue.Resolution}");
            }
            return;
        }

        ValidatedGraph validated = outcome.Graph;
        ArchetypeGraph archetypeGraph = validated.ArchetypeGraph;
        Console.WriteLine($"graph hash: {validated.GraphHash}");

        // --- Extract config surface ---
        ExtractionOutcome extraction = ConfigSurfaceExtractor.Extract(archetypeGraph, nodeRegistry, typeRegistry);
        if (extraction.HasIssues)
        {
            Console.WriteLine("config surface extraction failed:");
            foreach (ConfigIssue issue in extraction.Issues)
            {
                Console.WriteLine($"  [{issue.IssueType}] {issue.Key}");
                Console.WriteLine($"    {issue.Message}");
            }
            return;
        }

        Console.WriteLine($"config surface: {extraction.Surface.Inputs.Count} inputs");
        foreach (ConfigInput input in extraction.Surface.Inputs)
            Console.WriteLine($"  {input.Key} ({input.TypeName}, {(input.Required ? "required" : "optional")})");

        // --- Store<T>: persist archetype and instance to the server ---
        RemoteEntityStore<Archetype> archetypeEntityStore = new(transport, "archetypes", a => a.Id);
        RemoteEntityStore<Instance> instanceEntityStore = new(transport, "instances", i => i.Id);

        // Build a default layout: one section per node, items in descriptor order.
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

        // Create archetype (store assigns the ID). The config surface is not
        // stored on the archetype - it is recomputed from the graph + type
        // registry on load.
        Archetype archetype = new(
            id: Guid.NewGuid().ToString("N"),
            name: null,
            graph: archetypeGraph,
            layout: layout,
            validationHash: validated.GraphHash);

        Archetype persistedArchetype = await archetypeEntityStore.CreateAsync(archetype, CancellationToken.None);
        Console.WriteLine($"archetype created: {persistedArchetype.Id}");
        Console.WriteLine($"  validation hash: {persistedArchetype.ValidationHash}");
        Console.WriteLine($"  layout sections: {persistedArchetype.Layout.Sections.Count}");

        // Read it back.
        Archetype? loadedArchetype = await archetypeEntityStore.ReadAsync(persistedArchetype.Id, CancellationToken.None);
        if (loadedArchetype is null)
        {
            Console.WriteLine("ERROR: archetype read-back failed");
            return;
        }
        Console.WriteLine($"archetype read-back: {loadedArchetype.Id} (hash match: {loadedArchetype.ValidationHash == persistedArchetype.ValidationHash})");

        // --- Build profile ---
        Dictionary<string, ConfigEntry> profileValues = new()
        {
            ["llm.system_prompt"] = new ConfigEntry(
                ConfigSource.FreeForm,
                "You are a helpful assistant. Keep responses concise."),
            ["llm.model"] = new ConfigEntry(
                ConfigSource.Pool,
                new ModelRef { Pool = poolPrefix, ModelId = modelId }),
        };
        Profile profile = new(profileValues);

        // --- Build instance (establishes the entity shape, D-CS-017) ---
        // ArchetypeRef is now the store-assigned archetype entity ID (CP3).
        Instance instance = new(
            id: Guid.NewGuid().ToString("N"),
            name: null,
            archetypeRef: persistedArchetype.Id,
            profile: profile,
            isPublic: true,
            description: $"LLM demo - {poolPrefix} pool",
            category: "demo",
            tags: ["llm", poolPrefix]);

        Instance persistedInstance = await instanceEntityStore.CreateAsync(instance, CancellationToken.None);
        Console.WriteLine($"instance created: {persistedInstance.Id}");
        Console.WriteLine($"  archetype ref: {persistedInstance.ArchetypeRef}");

        // Read it back.
        Instance? loadedInstance = await instanceEntityStore.ReadAsync(persistedInstance.Id, CancellationToken.None);
        if (loadedInstance is null)
        {
            Console.WriteLine("ERROR: instance read-back failed");
            return;
        }
        Console.WriteLine($"instance read-back: {loadedInstance.Id} (archetype ref match: {loadedInstance.ArchetypeRef == persistedInstance.ArchetypeRef})");

        // List archetypes and instances. Note: ListAsync deserializes every
        // file on the server side - two HTTP round-trips for diagnostic output.
        // Fine for demo; would be wasteful if called frequently in production.
        IReadOnlyList<Archetype> allArchetypes = await archetypeEntityStore.ListAsync(null, CancellationToken.None);
        Console.WriteLine($"archetypes on server: {allArchetypes.Count}");

        IReadOnlyList<Instance> allInstances = await instanceEntityStore.ListAsync(null, CancellationToken.None);
        Console.WriteLine($"instances on server: {allInstances.Count}");

        // --- Validate config (structural, D-CS-026) ---
        ConfigValidationReport validationReport = ConfigValidator.Validate(extraction.Surface, persistedInstance.Profile);
        if (validationReport.HasIssues)
        {
            Console.WriteLine("config validation failed:");
            foreach (ConfigIssue issue in validationReport.Issues)
            {
                Console.WriteLine($"  [{issue.IssueType}] {issue.Key}");
                Console.WriteLine($"    {issue.Message}");
            }
            return;
        }

        // --- Build pool context ---
        PoolContext poolContext = new()
        {
            PoolType = isLocalPool ? PoolType.Local : PoolType.Server,
            Entries = [new PoolEntry { Id = modelId }]
        };

        // --- Resolve config (pool validation, D-CS-019) ---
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
            {
                Console.WriteLine($"  [{issue.IssueType}] {issue.Key}");
                Console.WriteLine($"    {issue.Message}");
            }
            return;
        }

        Console.WriteLine("config resolved:");
        foreach (KeyValuePair<string, object> kvp in resolution.Config.Values)
            Console.WriteLine($"  {kvp.Key} = {kvp.Value}");

        // --- Event stream (server-side compound creation: entity + tape + StreamCreated) ---
        EventStream eventStream = await eventStreamService.CreateAsync(
            $"LLM Demo - {poolPrefix} pool",
            instanceRef: persistedInstance.Id,
            CancellationToken.None);
        string eventStreamId = eventStream.Id;
        Console.WriteLine($"event stream: {eventStreamId}");

        ConsoleEventSink sink = new(new RemoteEventStreamStore(transport), eventStreamId);
        Console.WriteLine("events:");

        // --- Runtime ---
        GraphRuntime runtime = new(
            sink,
            loggerFactory,
            validated,
            nodeRegistry,
            capabilityRegistry,
            contentStore,
            resolution.Config);

        // Subscribe to content stream tokens -> console.
        runtime.ContentStreamCreated += contentStream =>
        {
            IContentChannel responseChannel = contentStream.GetChannel("response");
            responseChannel.TokenWritten += token => Console.Write(token);
        };

        runtime.Init();

        // --- Trigger ---
        TriggerRegistry triggerRegistry = new();
        triggerRegistry.Register(new ManualTrigger());

        TriggerRouter router = new(triggerRegistry);
        router.Bind("demo.manual", runtime, graph.EntryNodeId);

        Console.WriteLine("tokens:");
        router.InvokeTrigger("demo.manual");

        if (runtime.RunCompletion is not null)
            await runtime.RunCompletion;

        Console.WriteLine();
    }
}
