namespace Spondere.Client.Projections;

/// <summary>How a content stream channel's live tokens populate projection state.</summary>
/// <remarks>
/// A stream binding bypasses the rules, because tokens are not events.
/// When a token arrives, the engine looks for items in the target collection that match every match condition.
/// A match has the token appended to its content field. When no item matches, the engine creates one from the
/// create fields and then appends the token, which covers a channel that has no start event.
/// A matching item whose status is no longer Streaming is left alone: the stream is late and its content is
/// already settled.
/// </remarks>
internal sealed record StreamBinding
{
    /// <summary>The channel kind the binding listens to.</summary>
    /// <value>For example "response", "thinking", or "tool_call".</value>
    public string ChannelKind { get; }

    /// <summary>The name of the target collection slot.</summary>
    public string TargetSlot { get; }

    /// <summary>The item field that receives the live token content.</summary>
    public string ContentItemField { get; }

    /// <summary>The node type the bound streams must come from.</summary>
    /// <value>Null binds streams from every node type.</value>
    public string? NodeTypeFilter { get; }

    /// <summary>The conditions that find the matching item.</summary>
    /// <value>One mapping per item field that must equal a value from a source, combined with AND.</value>
    public IReadOnlyList<FieldMapping> MatchConditions { get; }

    /// <summary>The fields for an item the binding creates when nothing matches.</summary>
    public IReadOnlyList<FieldMapping> CreateFields { get; }

    /// <summary>Creates a stream binding.</summary>
    /// <param name="channelKind">Channel kind the binding listens to.</param>
    /// <param name="targetSlot">Name of the target collection slot.</param>
    /// <param name="contentItemField">Item field that receives the live token content.</param>
    /// <param name="matchConditions">Conditions that find the matching item.</param>
    /// <param name="createFields">Fields for an item created when nothing matches.</param>
    /// <param name="nodeTypeFilter">Node type the bound streams must come from, or null for every node type.</param>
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
