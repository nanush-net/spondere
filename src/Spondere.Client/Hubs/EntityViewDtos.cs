using Spondere.Client.Auth;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Hubs;

/// <summary>The capability flags a caller holds for an entity.</summary>
/// <remarks>
/// A shared entity is editable by its owner and by an admin. The archive flag is set only for an admin
/// looking at a shared entity, since archiving is the admin-only exit for shared entities.
/// </remarks>
/// <param name="IsShared">True when the entity lives in the shared store.</param>
/// <param name="CanEdit">True when the caller may edit the entity.</param>
/// <param name="CanArchive">True when the caller may archive the entity.</param>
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
/// <c>OwnerId</c> is the id of the user who published a shared entity, or null for a private one;
/// it tells the browser whose public copy it is looking at.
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
    string? OwnerId,
    bool IsShared,
    bool CanEdit,
    bool CanArchive);

/// <summary>An archetype as the browser sees it.</summary>
/// <remarks>
/// Flattened replacement for the entity: carries the entity's fields plus the viewer's capabilities.
/// <c>OwnerId</c> is the id of the user who published a shared entity, or null for a private one;
/// it tells the browser whose public copy it is looking at.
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
    string? OwnerId,
    bool IsShared,
    bool CanEdit,
    bool CanArchive);

/// <summary>Projects an instance onto its wire view for a given caller.</summary>
internal static class InstanceViewMapper
{
    /// <summary>Builds the view, stamping the viewer's capabilities.</summary>
    /// <param name="entity">The instance to project.</param>
    /// <param name="viewer">The caller the flags describe.</param>
    /// <returns>The view. Never null.</returns>
    public static InstanceView From(Instance entity, ViewerContext viewer)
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
            entity.OwnerId,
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
    /// <returns>The view. Never null.</returns>
    public static ArchetypeView From(Archetype entity, ViewerContext viewer)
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
            entity.OwnerId,
            flags.IsShared,
            flags.CanEdit,
            flags.CanArchive);
    }
}
