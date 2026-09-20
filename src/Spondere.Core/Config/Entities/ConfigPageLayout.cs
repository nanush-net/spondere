namespace Spondere.Core.Config;

// Authored organization of a node's config page (D-GE-018). Layout =
// organization only: never widget choice (D-UI-019), never surfacing
// choices (D-GE-018), never values (Profile). Lives on the Archetype,
// inherited by all instances.
//
// MVP primitives: sections (collapsible) + explicit ordering + label
// overrides. The schema is designed to extend to tabs/groups/indentation/
// collapsible sections/tables post-MVP without a rewrite.
public sealed record ConfigPageLayout
{
    public IReadOnlyList<LayoutSection> Sections { get; }

    public ConfigPageLayout(IReadOnlyList<LayoutSection> sections)
    {
        Sections = sections;
    }
}