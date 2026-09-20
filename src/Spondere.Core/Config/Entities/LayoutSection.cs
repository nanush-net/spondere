namespace Spondere.Core.Config;

// One section in a config page layout. Collapsible container holding
// ordered config items. Label falls back to the node display name;
// overridable here (D-GE-018).
public sealed record LayoutSection
{
    public string Id { get; }                        // node-id this section renders

    public string? LabelOverride { get; }            // null = fall back to node display name

    public bool Collapsible { get; }

    public IReadOnlyList<LayoutItem> Items { get; }

    public LayoutSection(
        string id,
        string? labelOverride,
        bool collapsible,
        IReadOnlyList<LayoutItem> items)
    {
        Id = id;
        LabelOverride = labelOverride;
        Collapsible = collapsible;
        Items = items;
    }
}