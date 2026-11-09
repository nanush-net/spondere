using Spondere.Client.Engine.Runtime;

namespace Spondere.Client.Triggers;

/// <summary>Routes a fired trigger definition to the nodes bound to it.</summary>
/// <remarks>
/// A trigger definition can be bound by several streams, and one stream can bind several trigger nodes, so a
/// definition resolves to a set of routes rather than one. A route names the stream, the runtime that owns
/// the node, and the node itself.
/// </remarks>
internal sealed class TriggerRouter
{
    private readonly Dictionary<string, List<RouteEntry>> _routes = [];

    /// <summary>Binds a trigger definition to the node it starts.</summary>
    /// <remarks>
    /// A definition bound again for the same stream and node replaces its previous route, so a binding changed
    /// through stream config stops firing into the node under the old definition.
    /// </remarks>
    /// <param name="triggerDefinitionId">Id of the trigger definition.</param>
    /// <param name="streamId">Id of the stream the node runs on.</param>
    /// <param name="runtime">The runtime that owns the node.</param>
    /// <param name="nodeId">Id of the node the trigger definition starts.</param>
    public void Bind(string triggerDefinitionId, string streamId, GraphRuntime runtime, string nodeId)
    {
        if (!_routes.TryGetValue(triggerDefinitionId, out List<RouteEntry>? entries))
        {
            entries = [];
            _routes[triggerDefinitionId] = entries;
        }

        entries.RemoveAll(entry => entry.StreamId == streamId && entry.NodeId == nodeId);
        entries.Add(new RouteEntry(streamId, runtime, nodeId));
    }

    /// <summary>Drops every route that names a stream.</summary>
    /// <remarks>
    /// Called when a stream's runtime is released, so the router holds no route to a disposed runtime. A route
    /// left behind would fire into a runtime that no longer runs.
    /// </remarks>
    /// <param name="streamId">Id of the stream whose routes are dropped.</param>
    public void Unbind(string streamId)
    {
        foreach (KeyValuePair<string, List<RouteEntry>> entry in _routes)
            entry.Value.RemoveAll(route => route.StreamId == streamId);
    }

    /// <summary>Fires a trigger definition into every node bound to it.</summary>
    /// <param name="triggerDefinitionId">Id of the trigger definition.</param>
    /// <param name="payload">Payload for the trigger, or null.</param>
    /// <exception cref="InvalidOperationException">The trigger definition has no binding.</exception>
    public void InvokeTrigger(string triggerDefinitionId, object? payload)
    {
        if (!_routes.TryGetValue(triggerDefinitionId, out List<RouteEntry>? entries) || entries.Count == 0)
            throw new InvalidOperationException(
                $"No binding for trigger definition '{triggerDefinitionId}'.");

        foreach (RouteEntry entry in entries)
            entry.Runtime.InvokeTriggerNode(entry.NodeId, payload);
    }

    private sealed record RouteEntry(string StreamId, GraphRuntime Runtime, string NodeId);
}
