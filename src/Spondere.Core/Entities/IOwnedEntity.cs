using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>Marks an entity whose visibility is governed by an owner id.</summary>
/// <remarks>
/// An entity with a null owner id is private to its store. A non-null owner id names the user who published the
/// entity to the shared store. Entities without this marker never leave their user's store.
/// </remarks>
public interface IOwnedEntity : ISpondereEntity
{
    /// <summary>The store-assigned entity id.</summary>
    string Id { get; }

    /// <summary>The id of the user who published the entity, or null when the entity is private.</summary>
    string? OwnerId { get; }
}
