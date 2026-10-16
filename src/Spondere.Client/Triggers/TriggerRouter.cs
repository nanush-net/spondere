using Spondere.Abstractions.Triggers;
using Spondere.Engine.Runtime;

namespace Spondere.Client.Triggers;

/// <summary>Routes a fired trigger to the node it starts.</summary>
internal sealed class TriggerRouter
{
    private readonly ITriggerRegistry _triggerRegistry;
    private readonly Dictionary<string, (GraphRuntime Runtime, string NodeId)> _routes = [];

    public TriggerRouter(ITriggerRegistry triggerRegistry)
    {
        _triggerRegistry = triggerRegistry;
    }

    /// <summary>Registers a trigger with the underlying registry.</summary>
    /// <param name="trigger">The trigger to register.</param>
    public void Register(ITriggerDefinition trigger)
    {
        _triggerRegistry.Register(trigger);
    }

    /// <summary>Binds a trigger to the node it starts.</summary>
    /// <param name="triggerId">The trigger's identity.</param>
    /// <param name="runtime">The runtime that owns the node.</param>
    /// <param name="nodeId">Id of the node the trigger starts.</param>
    /// <exception cref="ArgumentException">The trigger is already bound.</exception>
    public void Bind(string triggerId, GraphRuntime runtime, string nodeId)
    {
        _routes.Add(triggerId, (runtime, nodeId));
    }

    /// <summary>Fires a trigger and starts its node.</summary>
    /// <param name="triggerId">The trigger's identity.</param>
    /// <param name="payload">Payload for the trigger, or null.</param>
    /// <exception cref="InvalidOperationException">The trigger has no binding.</exception>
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
