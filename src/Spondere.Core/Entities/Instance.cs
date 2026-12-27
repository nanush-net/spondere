using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>An archetype reference together with a profile.</summary>
/// <remarks>
/// An instance references the archetype it is built from and holds the values for that archetype's
/// config-surfaced inputs.
/// An instance can be public or private, and its author metadata is queryable. An instance can exist
/// without promotion metadata: it is usable through the file surface, and does not appear in a
/// catalog.
/// </remarks>
public sealed record Instance : IOwnedEntity
{
    /// <summary>The store-assigned entity id. An empty id at creation is replaced with a minted one.</summary>
    public string Id { get; }

    /// <summary>The instance's name.</summary>
    /// <value>Null when no name was set. Used for display and organization.</value>
    public string? Name { get; }

    /// <summary>The store-assigned id of the archetype the instance is built from.</summary>
    public string ArchetypeRef { get; }

    /// <summary>The values for the archetype's config-surfaced inputs.</summary>
    public Profile Profile { get; }

    /// <summary>Whether the instance is public.</summary>
    public bool IsPublic { get; }

    /// <summary>The author-set description.</summary>
    /// <value>Null when unset. Queryable.</value>
    public string? Description { get; }

    /// <summary>The author-set category.</summary>
    /// <value>Null when unset. Queryable.</value>
    public string? Category { get; }

    /// <summary>The author-set tags.</summary>
    /// <value>Empty when the author set none. Queryable.</value>
    public IReadOnlyList<string> Tags { get; }

    /// <summary>The instance's folder registry.</summary>
    /// <value>Empty when the instance has no folders. Names are unique case-insensitively, in creation order, and include folders with no streams filed under them.</value>
    public IReadOnlyList<string> StreamFolders { get; }

    /// <summary>The id of the user who published the instance, or null when the instance is private.</summary>
    /// <value>Null for a private instance. Never null on an instance in the shared store.</value>
    public string? OwnerId { get; }

    /// <summary>Creates an instance.</summary>
    /// <param name="id">Store-assigned entity id.</param>
    /// <param name="name">Instance name, or null.</param>
    /// <param name="archetypeRef">Id of the archetype the instance is built from.</param>
    /// <param name="profile">Values for the archetype's config-surfaced inputs.</param>
    /// <param name="isPublic">Whether the instance is public.</param>
    /// <param name="description">Author-set description, or null.</param>
    /// <param name="category">Author-set category, or null.</param>
    /// <param name="tags">Author-set tags.</param>
    /// <param name="streamFolders">The folder registry, or null for an empty registry.</param>
    /// <param name="ownerId">The id of the user who published the instance, or null for a private instance.</param>
    public Instance(
        string id,
        string? name,
        string archetypeRef,
        Profile profile,
        bool isPublic,
        string? description,
        string? category,
        IReadOnlyList<string> tags,
        IReadOnlyList<string>? streamFolders = null,
        string? ownerId = null)
    {
        Id = id;
        Name = name;
        ArchetypeRef = archetypeRef;
        Profile = profile;
        IsPublic = isPublic;
        Description = description;
        Category = category;
        Tags = tags;
        StreamFolders = streamFolders ?? [];
        OwnerId = ownerId;
    }

    /// <summary>Creates a copy with the owner id replaced.</summary>
    /// <param name="ownerId">The owner id to stamp, or null to clear it.</param>
    /// <returns>The copy. Never null.</returns>
    public IOwnedEntity WithOwnerId(string? ownerId)
        => new Instance(Id, Name, ArchetypeRef, Profile, IsPublic, Description, Category, Tags, StreamFolders, ownerId);
}
