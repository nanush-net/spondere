using System.Net.Http;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Client.Demo.Nodes;
using Spondere.Client.Server;
using Spondere.Client.Triggers;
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
public static class LlmDemoRunner
{
    public static async Task RunAsync(ILoggerFactory loggerFactory)
    {
        string serverUrl = Environment.GetEnvironmentVariable("SpondereServerUrl")
            ?? "http://localhost:9192";

        string tenantId = Environment.GetEnvironmentVariable("SpondereTenant")
            ?? "default";

        Console.WriteLine("=== Leg A: Local Pool ===");
        await RunLegAsync(
            loggerFactory,
            serverUrl,
            tenantId,
            poolPrefix: "local",
            isLocalPool: true);

        Console.WriteLine();
        Console.WriteLine("=== Leg B: Server Pool ===");
        await RunLegAsync(
            loggerFactory,
            serverUrl,
            tenantId,
            poolPrefix: "server",
            isLocalPool: false);
    }

    private static async Task RunLegAsync(
        ILoggerFactory loggerFactory,
        string serverUrl,
        string tenantId,
        string poolPrefix,
        bool isLocalPool)
    {
        string providerEndpoint = Environment.GetEnvironmentVariable("SpondereProviderUrl")
            ?? "http://localhost:11434";

        // --- Transport + content store (shared: server is source of truth) ---
        ServerTransport transport = new(
            new HttpClient { BaseAddress = new Uri(serverUrl) },
            tenantId);

        RemoteContentStore contentStore = new(transport);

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
                tenantId);
        }

        // --- Registries ---
        NodeRegistry nodeRegistry = new();
        CapabilityRegistry capabilityRegistry = new();

        // Register nodes.
        ChatEntryNode entryNode = new(
            poolPrefix,
            systemPrompt: "You are a helpful assistant. Keep responses concise.",
            userMessage: "What is 2+2?");

        nodeRegistry.Register(entryNode);
        nodeRegistry.Register(new LlmNode());

        // Register capabilities.
        capabilityRegistry.RegisterApplicationScopedCapability(
            CapabilityNames.Inference,
            typeof(IInferenceDispatcher),
            dispatcher);

        capabilityRegistry.RegisterNodeScopedCapability(
            CapabilityNames.ContentStream,
            typeof(IContentStream),
            (run, node) => new ContentStream(node.NodeId, run.RunId));

        capabilityRegistry.RegisterRunScopedCapability(
            CapabilityNames.RunControl,
            typeof(IRunControl),
            run => new RunControlProvider(run));

        // --- Graph: entry -> llm ---
        List<GraphNode> nodes =
        [
            new("entry", ChatEntryNode.NodeType),
            new("llm", LlmNode.NodeType),
        ];

        List<GraphEdge> edges =
        [
            new("entry", "system_prompt", "llm", "system_prompt"),
            new("entry", "user_message", "llm", "user_message"),
            new("entry", "model", "llm", "model"),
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
        Console.WriteLine($"graph hash: {validated.GraphHash}");

        // --- Event stream ---
        EventStream stream = new(Guid.NewGuid(), name: $"llm-{poolPrefix}");
        Console.WriteLine($"stream: {stream.StreamId}");

        ConsoleEventSink sink = new(new RemoteEventStore(transport), stream.StreamId);
        Console.WriteLine("events:");

        // --- Runtime ---
        GraphRuntime runtime = new(
            sink,
            loggerFactory,
            validated,
            nodeRegistry,
            capabilityRegistry,
            contentStore);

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