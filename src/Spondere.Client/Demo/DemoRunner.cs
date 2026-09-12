using Microsoft.Extensions.Logging;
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
        // Leg 1: walk gate.
        await RunGraphAsync(loggerFactory, TestGraph.BuildWalk, "walk");

        // Leg 2: local failure - walk continues, RunCompleted still lands.
        await RunGraphAsync(loggerFactory, TestGraph.BuildFailure, "failure");

        // Leg 3: graph-authored stop - the stop node halts the run mid-walk.
        await RunGraphAsync(loggerFactory, TestGraph.BuildAbort, "stop-node");

        // Leg 4: host STOP - same funnel, host-side origin.
        await RunGraphAsync(loggerFactory, TestGraph.BuildHostStop, "host-stop", stopAfterFirstRun: true);

        // Leg 5: validation refusal - report printed, nothing constructed.
        await RunGraphAsync(loggerFactory, TestGraph.BuildInvalid, "invalid");
    }

    private static async Task RunGraphAsync(
        ILoggerFactory loggerFactory,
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

        GraphRuntime runtime = new(
            new ConsoleEventSink(),
            loggerFactory,
            validated,
            nodeRegistry,
            capabilityRegistry);

        runtime.Init();

        TriggerRegistry triggerRegistry = new();
        triggerRegistry.Register(new ManualTrigger());

        TriggerRouter router = new(triggerRegistry);
        router.Bind("demo.manual", runtime, graph.EntryNodeId);

        Task runTask = router.InvokeTrigger("demo.manual");

        if (stopAfterFirstRun)
        {
            await Task.Delay(100);
            runtime.StopRun("stopped-by-host");
        }

        await runTask;

        if (stopAfterFirstRun)
            return;

        // Second walk appends to the same stream: distinct run_id, same EventStream.
        await router.InvokeTrigger("demo.manual");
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