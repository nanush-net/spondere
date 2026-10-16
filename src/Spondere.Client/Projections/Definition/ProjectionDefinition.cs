namespace Spondere.Client.Projections;

/// <summary>Everything the projection engine needs to run one projection.</summary>
/// <remarks>
/// Describes the state to maintain, the events to process and how, the content streams to bind, and the streams
/// to subscribe to.
/// A definition is data, not code: the engine interprets it, so the same engine code runs every projection. The
/// chat projection is written by hand; later projections are authored in the UI.
/// The UI's rendering concerns, meaning components, controls, and layout, are not part of a definition.
/// </remarks>
internal sealed record ProjectionDefinition
{
    /// <summary>The projection's name.</summary>
    public string Name { get; }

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

    /// <summary>Creates a projection definition.</summary>
    /// <param name="name">The projection's name.</param>
    /// <param name="configHash">Hash of the definition's configuration.</param>
    /// <param name="eventStreamIds">Event streams to subscribe to.</param>
    /// <param name="stateShape">The state to maintain.</param>
    /// <param name="rules">Reducer rules, in evaluation order.</param>
    /// <param name="streamBindings">Content stream channels that update state live.</param>
    public ProjectionDefinition(
        string name,
        string configHash,
        IReadOnlyList<string> eventStreamIds,
        StateShape stateShape,
        IReadOnlyList<ReducerRule> rules,
        IReadOnlyList<StreamBinding> streamBindings)
    {
        Name = name;
        ConfigHash = configHash;
        EventStreamIds = eventStreamIds;
        StateShape = stateShape;
        Rules = rules;
        StreamBindings = streamBindings;
    }
}
