using Spondere.Abstractions.Triggers;
using Spondere.Engine.Runtime;

namespace Spondere.Client.Triggers;

internal sealed class TriggerRouter
{
    private readonly ITriggerRegistry _triggerRegistry;
    private readonly Dictionary<string, (GraphRuntime Runtime, string NodeId)> _routes = [];

    public TriggerRouter(ITriggerRegistry triggerRegistry)
    {
        _triggerRegistry = triggerRegistry;
    }

    // Register a trigger definition with the underlying registry.
    public void Register(ITriggerDefinition trigger)
    {
        _triggerRegistry.Register(trigger);
    }

    public void Bind(string triggerId, GraphRuntime runtime, string nodeId)
    {
        _routes.Add(triggerId, (runtime, nodeId));
    }

    public void InvokeTrigger(string triggerId, object? payload = null)
    {
        (GraphRuntime runtime, string nodeId) = ResolveBinding(triggerId);
        runtime.InvokeTriggerNode(nodeId, payload);
    }

    private (GraphRuntime, string) ResolveBinding(string triggerId)
    {
        if (!_routes.TryGetValue(triggerId, out (GraphRuntime, string) route))
            throw new InvalidOperationException($"Trigger '{triggerId}' has no binding.");

        return route;
    }
}