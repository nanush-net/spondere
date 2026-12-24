using Microsoft.Extensions.Logging;
using Spondere.Client.Auth;
using Spondere.Client.Server;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Hubs;

/// <summary>The capability flags a caller holds for an entity.</summary>
/// <remarks>
/// A shared entity is editable by its owner and by an admin. The archive flag is set only for an admin
/// looking at a shared entity, since archiving is the admin-only exit for shared entities.
/// </remarks>
internal readonly record struct ViewerFlags(bool IsShared, bool CanEdit, bool CanArchive);

/// <summary>The caller a view is stamped for.</summary>
/// <remarks>
/// Built per hub call from the signed-in session. The user id is the string form of the user id, matching how
/// the server writes <c>OwnerId</c> on shared entities. The role is the role the server reports at sign-in.
/// </remarks>
internal sealed record ViewerContext(string? UserId, string? Role)
{
    /// <summary>The admin role as the server reports it.</summary>
    private const string AdminRole = "admin";

    /// <summary>Whether the caller holds the admin role.</summary>
    internal bool IsAdmin => string.Equals(Role, AdminRole, StringComparison.Ordinal);

    /// <summary>Computes the flags for an entity owned by the given owner.</summary>
    /// <param name="ownerId">The entity's owner id, or null when the entity is private.</param>
    /// <returns>The flags for the caller. Never null.</returns>
    internal ViewerFlags Flags(string? ownerId)
    {
        bool isShared = ownerId is not null;
        bool isOwner = ownerId is not null
            && string.Equals(ownerId, UserId, StringComparison.Ordinal);

        return new ViewerFlags(
            isShared,
            !isShared || isOwner || IsAdmin,
            IsAdmin && isShared);
    }

    /// <summary>Builds the context for the signed-in caller of this hub.</summary>
    /// <param name="auth">The client's auth service.</param>
    /// <returns>The caller's context. Never null.</returns>
    internal static ViewerContext From(AuthService auth) => new(auth.GetUserId()?.ToString(), auth.GetRole());
}

/// <summary>An instance as the browser sees it.</summary>
/// <remarks>
/// Flattened replacement for the entity: carries the entity's fields plus the viewer's capabilities.
/// <c>OwnerName</c> is the display name of the user who published a shared entity, or null for a private one.
/// The owner's id stays off the wire; the name is all the browser shows.
/// </remarks>
public sealed record InstanceView(
    string Id,
    string? Name,
    string ArchetypeRef,
    Profile Profile,
    bool IsPublic,
    string? Description,
    string? Category,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> StreamFolders,
    string? OwnerName,
    bool IsShared,
    bool CanEdit,
    bool CanArchive);

/// <summary>An archetype as the browser sees it.</summary>
/// <remarks>
/// Flattened replacement for the entity: carries the entity's fields plus the viewer's capabilities.
/// <c>OwnerName</c> is the display name of the user who published a shared entity, or null for a private one.
/// The owner's id stays off the wire; the name is all the browser shows.
/// </remarks>
public sealed record ArchetypeView(
    string Id,
    string? Name,
    ArchetypeGraph Graph,
    ConfigPageLayout Layout,
    string ValidationHash,
    IReadOnlyList<string>? Projections,
    ControlTriggerBindings? ControlTriggerBindings,
    string? EntryNodeId,
    IReadOnlyList<ArchetypeNote>? Notes,
    string? OwnerName,
    bool IsShared,
    bool CanEdit,
    bool CanArchive);

/// <summary>Resolves the display names for the owner ids in a batch of entities.</summary>
/// <remarks>
/// One directory read per call, not one per entity. A directory failure degrades to "no names" rather than
/// failing the entity read: the catalog must still work when the directory is unreachable.
/// </remarks>
internal static class OwnerNameResolution
{
    /// <summary>Reads the display names for the given entities' owners.</summary>
    /// <param name="directory">The server's display-name directory.</param>
    /// <param name="ownerIds">The owner ids of the entities being shown; nulls and repeats are fine.</param>
    /// <param name="logger">The log for a directory failure. Entity reads degrade to nameless, they do not fail.</param>
    /// <param name="cancellationToken">Cancels the directory read.</param>
    /// <returns>A map from owner id to display name. Never null; empty on failure.</returns>
    internal static async Task<IReadOnlyDictionary<string, string>> ResolveAsync(
        UserDirectoryClient directory,
        IEnumerable<string?> ownerIds,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        string[] ids = ownerIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (ids.Length == 0)
            return new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            return await directory.GetDisplayNamesAsync(ids, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            logger.LogWarning(exception, "Resolving {Count} shared-owner display names failed; entities will render without names", ids.Length);
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    /// <summary>Looks up the display name for one owner id.</summary>
    /// <param name="ownerId">The owner id, or null for a private entity.</param>
    /// <param name="ownerNames">The names resolved for this call.</param>
    /// <returns>The display name, or null when private or unresolved.</returns>
    internal static string? NameOf(string? ownerId, IReadOnlyDictionary<string, string> ownerNames) =>
        ownerId is null ? null : ownerNames.GetValueOrDefault(ownerId);
}

/// <summary>Projects an instance onto its wire view for a given caller.</summary>
internal static class InstanceViewMapper
{
    /// <summary>Builds the view, stamping the viewer's capabilities.</summary>
    /// <param name="entity">The instance to project.</param>
    /// <param name="viewer">The caller the flags describe.</param>
    /// <param name="ownerNames">Display names for owner ids seen by the caller. Missing ids stamp null.</param>
    /// <returns>The view. Never null.</returns>
    public static InstanceView From(
        Instance entity,
        ViewerContext viewer,
        IReadOnlyDictionary<string, string> ownerNames)
    {
        ViewerFlags flags = viewer.Flags(entity.OwnerId);

        return new InstanceView(
            entity.Id,
            entity.Name,
            entity.ArchetypeRef,
            entity.Profile,
            entity.IsPublic,
            entity.Description,
            entity.Category,
            entity.Tags,
            entity.StreamFolders,
            OwnerNameResolution.NameOf(entity.OwnerId, ownerNames),
            flags.IsShared,
            flags.CanEdit,
            flags.CanArchive);
    }
}

/// <summary>Projects an archetype onto its wire view for a given caller.</summary>
internal static class ArchetypeViewMapper
{
    /// <summary>Builds the view, stamping the viewer's capabilities.</summary>
    /// <param name="entity">The archetype to project.</param>
    /// <param name="viewer">The caller the flags describe.</param>
    /// <param name="ownerNames">Display names for owner ids seen by the caller. Missing ids stamp null.</param>
    /// <returns>The view. Never null.</returns>
    public static ArchetypeView From(
        Archetype entity,
        ViewerContext viewer,
        IReadOnlyDictionary<string, string> ownerNames)
    {
        ViewerFlags flags = viewer.Flags(entity.OwnerId);

        return new ArchetypeView(
            entity.Id,
            entity.Name,
            entity.Graph,
            entity.Layout,
            entity.ValidationHash,
            entity.Projections,
            entity.ControlTriggerBindings,
            entity.EntryNodeId,
            entity.Notes,
            OwnerNameResolution.NameOf(entity.OwnerId, ownerNames),
            flags.IsShared,
            flags.CanEdit,
            flags.CanArchive);
    }
}
