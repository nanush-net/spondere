using System.Net.Http;
using Microsoft.Extensions.Logging;
using Spondere.Client.Server;
using Spondere.Client.Triggers;
using Spondere.Core.Events;
using Spondere.Engine.Registries;
using Spondere.Engine.Runtime;
using Spondere.Engine.Validation;

namespace Spondere.Client.Demo;

public static class DemoRunner
{
    public static async Task RunAsync(ILoggerFactory loggerFactory)
    {
        // Server URL - matches appsettings.json on the server side.
        string serverUrl = Environment.GetEnvironmentVariable("SpondereServerUrl")
            ?? "http://localhost:9192";

        ServerTransport transport = new(new HttpClient { BaseAddress = new Uri(serverUrl) });
        RemoteEventStore eventStore = new(transport);

        // Leg 1: walk gate.
        await RunGraphAsync(loggerFactory, eventStore, TestGraph.BuildWalk, "walk");

        // Leg 2: local failure - walk continues, RunCompleted still lands.
        await RunGraphAsync(loggerFactory, eventStore, TestGraph.BuildFailure, "failure");

        // Leg 3: graph-authored stop - the stop node halts the run mid-walk.
        await RunGraphAsync(loggerFactory, eventStore, TestGraph.BuildAbort, "stop-node");

        // Leg 4: host STOP - same funnel, host-side origin.
        await RunGraphAsync(loggerFactory, eventStore, TestGraph.BuildHostStop, "host-stop", stopAfterFirstRun: true);

        // Leg 5: validation refusal - report printed, nothing constructed.
        await RunGraphAsync(loggerFactory, eventStore, TestGraph.BuildInvalid, "invalid");
    }

    private static async Task RunGraphAsync(
        ILoggerFactory loggerFactory,
        IEventStore eventStore,
        Func<NodeRegistry, CapabilityRegistry, DemoGraph> build,
        string label,
        bool stopAfterFirstRun = false)
    {
        Console.WriteLine($"--- leg: {label} ---");

        NodeRegistry nodeRegistry = new();
        CapabilityRegistry capabilityRegistry = new();

        DemoGraph graph = build(nodeRegistry, capabilityRegistry);

        ValidationOutcome outcome = GraphValidator.Validate(graph.Nodes, graph.Edges, nodeRegistry);
        if (outcome.Graph is null)
        {
            PrintReport(outcome.Report!);
            return;
        }

        ValidatedGraph validated = outcome.Graph;
        Console.WriteLine($"graph hash: {validated.GraphHash}");

        EventStream stream = new(Guid.NewGuid(), name: label);
        Console.WriteLine($"stream: {stream.StreamId}");

        ConsoleEventSink sink = new(eventStore, stream.StreamId);
        Console.WriteLine("events:");

        GraphRuntime runtime = new(
            sink,
            loggerFactory,
            validated,
            nodeRegistry,
            capabilityRegistry);

        runtime.Init();

        TriggerRegistry triggerRegistry = new();
        triggerRegistry.Register(new ManualTrigger());

        TriggerRouter router = new(triggerRegistry);
        router.Bind("demo.manual", runtime, graph.EntryNodeId);

        router.InvokeTrigger("demo.manual");

        if (stopAfterFirstRun)
        {
            await Task.Delay(100);
            runtime.RequestStopRun("stopped-by-host");
        }

        // Wait for the run to finish by observing its completion.
        if (runtime.RunCompletion is not null)
            await runtime.RunCompletion;

        if (stopAfterFirstRun)
            return;

        // Second walk appends to the same stream: distinct run_id, same EventStream.
        router.InvokeTrigger("demo.manual");
        if (runtime.RunCompletion is not null)
            await runtime.RunCompletion;
    }

    private static void PrintReport(ValidationReport report)
    {
        Console.WriteLine("validation failed:");

        foreach (ValidationIssue issue in report.Issues)
        {
            Console.WriteLine($"  [{issue.Check}] {issue.Key ?? "-"}");
            Console.WriteLine($"    problem:    {issue.Problem}");
            Console.WriteLine($"    resolution: {issue.Resolution}");
        }
    }
}