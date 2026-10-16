namespace Spondere.Core.Config;

/// <summary>One section of a config page layout.</summary>
/// <remarks>
/// A collapsible container holding config items in display order. The label falls back to the node's
/// display name and is overridable here.
/// </remarks>
public sealed record LayoutSection
{
    /// <summary>The id of the node the section renders.</summary>
    public string Id { get; }

    /// <summary>The label shown for the section.</summary>
    /// <value>Null falls back to the node's display name.</value>
    public string? LabelOverride { get; }

    /// <summary>Whether the section is collapsible.</summary>
    public bool Collapsible { get; }

    /// <summary>The section's config items, in display order.</summary>
    public IReadOnlyList<LayoutItem> Items { get; }

    /// <summary>Creates a layout section.</summary>
    /// <param name="id">Id of the node the section renders.</param>
    /// <param name="labelOverride">Label for the section, or null to fall back to the node's display name.</param>
    /// <param name="collapsible">Whether the section is collapsible.</param>
    /// <param name="items">Config items, in display order.</param>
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
