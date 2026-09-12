using Microsoft.Extensions.Logging;
using Spondere.Client.Triggers;
using Spondere.Engine.Registries;
using Spondere.Engine.Runtime;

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
        await RunHostStopAsync(loggerFactory);
    }

    private static async Task RunGraphAsync(
        ILoggerFactory loggerFactory,
        Func<NodeRegistry, CapabilityRegistry, DemoGraph> build,
        string label)
    {
        Console.WriteLine($"--- leg: {label} ---");

        NodeRegistry nodeRegistry = new();
        CapabilityRegistry capabilityRegistry = new();

        DemoGraph graph = build(nodeRegistry, capabilityRegistry);

        GraphRuntime runtime = new(
            new ConsoleEventSink(),
            loggerFactory,
            graph.Nodes,
            graph.Edges,
            nodeRegistry,
            capabilityRegistry);

        runtime.Init();

        TriggerRegistry triggerRegistry = new();
        triggerRegistry.Register(new ManualTrigger());

        TriggerRouter router = new(triggerRegistry);
        router.Bind("demo.manual", runtime, graph.EntryNodeId);

        await router.InvokeTrigger("demo.manual");
    }

    private static async Task RunHostStopAsync(ILoggerFactory loggerFactory)
    {
        Console.WriteLine("--- leg: host-stop ---");

        NodeRegistry nodeRegistry = new();
        CapabilityRegistry capabilityRegistry = new();

        DemoGraph graph = TestGraph.BuildHostStop(nodeRegistry, capabilityRegistry);

        GraphRuntime runtime = new(
            new ConsoleEventSink(),
            loggerFactory,
            graph.Nodes,
            graph.Edges,
            nodeRegistry,
            capabilityRegistry);

        runtime.Init();

        TriggerRegistry triggerRegistry = new();
        triggerRegistry.Register(new ManualTrigger());

        TriggerRouter router = new(triggerRegistry);
        router.Bind("demo.manual", runtime, graph.EntryNodeId);

        Task runTask = router.InvokeTrigger("demo.manual");
        await Task.Delay(100);
        runtime.StopRun("stopped-by-host");

        await runTask;
    }
}