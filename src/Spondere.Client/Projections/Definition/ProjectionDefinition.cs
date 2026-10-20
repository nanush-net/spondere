using Spondere.Abstractions.Projections;

namespace Spondere.Client.Projections;

/// <summary>Everything the projection engine needs to run one projection.</summary>
/// <remarks>
/// Describes the state to maintain, the events to process and how, the content streams to bind, the streams to
/// subscribe to, and the controls the projection exposes.
/// A definition is data, not code: the engine interprets it, so the same engine code runs every projection. The
/// chat projection is written by hand; later projections are authored in the UI.
/// Control identity is definition data; control rendering is code. The definition declares which controls exist
/// and what payload type each produces; the browser renders them. The UI's other rendering concerns, meaning
/// components and layout, are not part of a definition.
/// </remarks>
internal sealed record ProjectionDefinition
{
    /// <summary>The projection's stable identifier.</summary>
    /// <value>The referent for an archetype's projection list, and the key of the projection's cache file. Never null.</value>
    public string Id { get; }

    /// <summary>The projection's display label.</summary>
    /// <value>Shown wherever the projection is named to the user. Never null.</value>
    public string DisplayName { get; }

    /// <summary>The hash of the definition's configuration.</summary>
    /// <value>Used for cache invalidation: a mismatch triggers a full rebuild. A constant per projection.</value>
    public string ConfigHash { get; }

    /// <summary>The event streams the projection subscribes to.</summary>
    /// <value>One stream id. Subscribing to several streams, or to every stream of an instance with live-join, is a future direction.</value>
    public IReadOnlyList<string> EventStreamIds { get; }

    /// <summary>The state the projection maintains.</summary>
    public StateShape StateShape { get; }

    /// <summary>The reducer rules, in evaluation order.</summary>
    public IReadOnlyList<ReducerRule> Rules { get; }

    /// <summary>The content stream channels that update state live.</summary>
    public IReadOnlyList<StreamBinding> StreamBindings { get; }

    /// <summary>The controls the projection exposes.</summary>
    /// <value>The identity declarations an archetype's control trigger bindings refer to. Empty when the projection has no control.</value>
    public IReadOnlyList<ProjectionControlDescriptor> Controls { get; }

    /// <summary>Creates a projection definition.</summary>
    /// <param name="id">The projection's stable identifier.</param>
    /// <param name="displayName">The projection's display label.</param>
    /// <param name="configHash">Hash of the definition's configuration.</param>
    /// <param name="eventStreamIds">Event streams to subscribe to.</param>
    /// <param name="stateShape">The state to maintain.</param>
    /// <param name="rules">Reducer rules, in evaluation order.</param>
    /// <param name="streamBindings">Content stream channels that update state live.</param>
    /// <param name="controls">The controls the projection exposes.</param>
    public ProjectionDefinition(
        string id,
        string displayName,
        string configHash,
        IReadOnlyList<string> eventStreamIds,
        StateShape stateShape,
        IReadOnlyList<ReducerRule> rules,
        IReadOnlyList<StreamBinding> streamBindings,
        IReadOnlyList<ProjectionControlDescriptor> controls)
    {
        Id = id;
        DisplayName = displayName;
        ConfigHash = configHash;
        EventStreamIds = eventStreamIds;
        StateShape = stateShape;
        Rules = rules;
        StreamBindings = streamBindings;
        Controls = controls;
    }
}
