namespace Spondere.Client.Projections;

// Stream binding: how live tokens from an IContentStream channel populate
// projection state. Bypasses rules because tokens are not events (D-ES-007).
// (D-ES-017 layer 2, D-GE-056)
//
// GetOrCreate semantics: when a token arrives, the engine searches the target
// collection for items matching MatchConditions. If found, appends the token to
// ContentItemField. If not found, creates a new item using CreateFields, then
// appends. This handles channels that have no start event (e.g., thinking).
//
// If the matching item has status != Streaming (e.g., Final), the token is
// ignored - the stream is late, content already finalized.
internal sealed record StreamBinding
{
    // Channel kind: "response", "thinking", "tool_call", etc.
    public string ChannelKind { get; }

    // Target collection slot name.
    public string TargetSlot { get; }

    // Which item field receives the live token content.
    public string ContentItemField { get; }

    // Only bind to streams from nodes of this type. Null = all nodes.
    public string? NodeTypeFilter { get; }

    // Conditions to find the matching item in the collection.
    // Each mapping says: item field X must equal value from source Y.
    public IReadOnlyList<FieldMapping> MatchConditions { get; }

    // Fields for auto-created items when no match is found (GetOrCreate).
    public IReadOnlyList<FieldMapping> CreateFields { get; }

    public StreamBinding(
        string channelKind,
        string targetSlot,
        string contentItemField,
        IReadOnlyList<FieldMapping> matchConditions,
        IReadOnlyList<FieldMapping> createFields,
        string? nodeTypeFilter = null)
    {
        ChannelKind = channelKind;
        TargetSlot = targetSlot;
        ContentItemField = contentItemField;
        MatchConditions = matchConditions;
        CreateFields = createFields;
        NodeTypeFilter = nodeTypeFilter;
    }
}