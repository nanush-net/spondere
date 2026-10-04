namespace Spondere.Client.Projections;

// The projection definition (data artifact). Describes everything the
// projection engine needs to run a projection: what state to maintain
// (slots), which events to process and how (rules), which content streams
// to bind (stream bindings), and which streams to subscribe to.
// (D-ES-017 layers 1-2, D-ES-027)
//
// The definition is data, not code. The engine interprets it; the same
// engine code runs every projection. The chat projection is a definition
// written by hand; future projections are authored in the UI. (D-ES-021)
//
// Layers 3-5 (components, controls, layout) are not in this definition -
// they are UI rendering concerns, code-defined as React components for alpha.
internal sealed record ProjectionDefinition
{
    public string Name { get; }

    // Hash of the definition's configuration. Used for cache invalidation
    // (D-ES-018): mismatch = full rebuild. Alpha: constant per projection.
    public string ConfigHash { get; }

    // Which event streams to subscribe to. Alpha: one event stream id. Future:
    // multiple event stream ids, or instance id with live-join (D-ES-025
    // SubscribeInstance).
    public IReadOnlyList<string> EventStreamIds { get; }

    public StateShape StateShape { get; }

    // Reducer rules: ordered, evaluated per event.
    public IReadOnlyList<ReducerRule> Rules { get; }

    // Stream bindings: which content stream channels update state live.
    public IReadOnlyList<StreamBinding> StreamBindings { get; }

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