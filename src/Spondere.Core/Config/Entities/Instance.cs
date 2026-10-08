namespace Spondere.Core.Config;

// Archetype ref + Profile (D-CS-017). A Store<T> managed entity (D-CS-020).
// Can be public or private (D-CS-009). Author metadata (description,
// category, tags) is queryable. An instance can exist without promotion
// metadata - usable via File/Open, just doesn't appear in any catalog.
public sealed record Instance : ISpondereEntity
{
    public string Id { get; }                        // store-assigned entity ID

    public string? Name { get; }                     // UX/organizational name (D-CS-051)

    public string ArchetypeRef { get; }              // store-assigned archetype entity ID

    public Profile Profile { get; }                  // value map for config-surfaced inputs

    public bool IsPublic { get; }                    // visibility (D-CS-009)

    public string? Description { get; }              // author-set, queryable

    public string? Category { get; }                 // author-set, queryable

    public IReadOnlyList<string> Tags { get; }       // author-set, queryable

    public Instance(
        string id,
        string? name,
        string archetypeRef,
        Profile profile,
        bool isPublic,
        string? description,
        string? category,
        IReadOnlyList<string> tags)
    {
        Id = id;
        Name = name;
        ArchetypeRef = archetypeRef;
        Profile = profile;
        IsPublic = isPublic;
        Description = description;
        Category = category;
        Tags = tags;
    }
}
