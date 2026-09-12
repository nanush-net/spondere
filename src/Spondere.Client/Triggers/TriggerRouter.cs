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

    public void Bind(string triggerId, GraphRuntime runtime, string nodeId)
    {
        EnsureRegistered(triggerId);
        _routes.Add(triggerId, (runtime, nodeId));
    }

    public Task InvokeTrigger(string triggerId, object? payload = null)
    {
        (GraphRuntime runtime, string nodeId) = ResolveBinding(triggerId);
        return runtime.InvokeTriggerNode(nodeId, payload);
    }

    private (GraphRuntime, string) ResolveBinding(string triggerId)
    {
        EnsureRegistered(triggerId);

        if (!_routes.TryGetValue(triggerId, out (GraphRuntime, string) route))
            throw new InvalidOperationException($"Trigger '{triggerId}' is registered but has no binding.");

        return route;
    }

    private void EnsureRegistered(string triggerId)
    {
        if (_triggerRegistry.Find(triggerId) is null)
            throw new InvalidOperationException($"Unknown trigger '{triggerId}'.");
    }
}