namespace Spondere.Core.Config;

/// <summary>The authored organization of a graph's config page.</summary>
/// <remarks>
/// Layout is organization only: it carries no widget choice, no surfacing choice, and no values.
/// The layout lives on the archetype and is inherited by every instance of it.
/// The primitives are sections, explicit ordering, and label overrides. The schema extends to tabs,
/// groups, indentation, and tables without a rewrite.
/// </remarks>
public sealed record ConfigPageLayout
{
    /// <summary>The layout's sections, in display order.</summary>
    public IReadOnlyList<LayoutSection> Sections { get; }

    /// <summary>Creates a config page layout.</summary>
    /// <param name="sections">Layout sections, in display order.</param>
    public ConfigPageLayout(IReadOnlyList<LayoutSection> sections)
    {
        Sections = sections;
    }
}
