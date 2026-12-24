using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Owns folder operations that span a stream and its owning instance's folder registry.</summary>
/// <remarks>
/// A folder is named in two places: the instance's registry holds the name, and each filed stream carries it.
/// A rename has to rewrite both, so it runs here as one server-side operation rather than as two client-side
/// calls that can drift apart.
/// The instance is read and written through the layered store, so a folder rename on a shared instance works
/// for its owner or an admin and is refused for anyone else. Streams are per-user, so the stream sweep rewrites
/// only the caller's streams; other users' streams keep the old folder name.
/// </remarks>
internal sealed class StreamFolderService
{
    private readonly StoreRegistry _storeRegistry;
    private readonly ILogger<StreamFolderService> _logger;

    public StreamFolderService(StoreRegistry storeRegistry, ILogger<StreamFolderService> logger)
    {
        _storeRegistry = storeRegistry;
        _logger = logger;
    }

    /// <summary>Renames a folder in an instance's registry and rewrites every stream filed under it.</summary>
    /// <remarks>
    /// Reads the instance, replaces <paramref name="from"/> with <paramref name="to"/> in the registry, then
    /// rewrites every stream whose folder is <paramref name="from"/>. A rename whose source is absent is a no-op
    /// that returns the current instance when <paramref name="to"/> is already present, so a retried rename is
    /// not an error; the stream sweep still runs so a half-finished rename self-heals.
    /// The stream rewrites are not transactional with the registry write. A crash mid-sweep leaves some streams
    /// on the old name; re-running the rename repairs them.
    /// </remarks>
    /// <param name="userId">Id of the user the instance belongs to.</param>
    /// <param name="instanceId">Id of the instance whose registry holds the folder.</param>
    /// <param name="from">The current folder name, as it appears in the registry.</param>
    /// <param name="to">The new folder name. Trimmed, non-empty, at most 64 characters, and not a case-insensitive duplicate of another entry.</param>
    /// <param name="isAdmin">Whether the caller holds the admin role. Required to rename a folder on a shared instance the caller does not own.</param>
    /// <param name="cancellationToken">Cancels the read and the writes.</param>
    /// <returns>The outcome of the rename, carrying the updated instance when one was written or found.</returns>
    /// <exception cref="SharedEntityForbiddenException">The instance lives in the shared store and the caller is neither its owner nor an admin.</exception>
    internal async ValueTask<FolderRenameResult> RenameAsync(
        string userId,
        string instanceId,
        string from,
        string to,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        string fromName = (from ?? string.Empty).Trim();
        string toTrimmed = (to ?? string.Empty).Trim();

        IEntityStore<Instance> instanceStore = new LayeredEntityStore<Instance>(
            _storeRegistry.GetInstanceStore(userId),
            _storeRegistry.GetSharedInstanceStore(),
            userId,
            isAdmin);
        Instance? instance = await instanceStore.ReadAsync(instanceId, cancellationToken);

        if (instance is null)
            return new FolderRenameResult(FolderRenameOutcome.InstanceNotFound, null);

        int fromIndex = IndexOf(instance.StreamFolders, fromName);
        bool toPresent = IndexOf(instance.StreamFolders, toTrimmed) >= 0;

        if (!IsValidName(instance.StreamFolders, fromName, toTrimmed))
            return new FolderRenameResult(FolderRenameOutcome.InvalidName, null);

        Instance? updated = null;
        if (fromIndex >= 0)
        {
            List<string> renamed = [.. instance.StreamFolders];
            renamed[fromIndex] = toTrimmed;
            updated = await instanceStore.UpdateAsync(WithFolders(instance, renamed), cancellationToken);
        }
        else if (toPresent)
        {
            updated = instance;
        }
        else
        {
            return new FolderRenameResult(FolderRenameOutcome.SourceNotFound, null);
        }

        // The sweep runs whether or not the registry write did, so a half-finished
        // rename from an earlier call heals here.
        IEntityStore<EventStream> streamStore = _storeRegistry.GetEventStreamStore(userId);
        IReadOnlyList<EventStream> streams = await streamStore.ListAsync(
            new EntityStoreFilter(new Dictionary<string, string> { ["instance_ref"] = instanceId }),
            cancellationToken);

        int rewritten = 0;
        foreach (EventStream stream in streams)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!string.Equals(stream.Folder, fromName, StringComparison.OrdinalIgnoreCase))
                continue;

            await streamStore.UpdateAsync(
                new EventStream(
                    stream.Id, stream.Name, stream.InstanceRef, stream.ProjectRef,
                    stream.PaneLayout, stream.LastEventDateTime, toTrimmed, stream.Unread),
                cancellationToken);
            rewritten++;
        }

        _logger.LogInformation(
            "Renamed folder {From} to {To} on instance {InstanceId}; rewrote {StreamCount} streams",
            fromName, toTrimmed, instanceId, rewritten);

        return new FolderRenameResult(FolderRenameOutcome.Renamed, updated);
    }

    private static int IndexOf(IReadOnlyList<string> folders, string name)
    {
        for (int i = 0; i < folders.Count; i++)
        {
            if (string.Equals(folders[i], name, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    // The new name is valid when it is non-empty, at most 64 characters, not a case-insensitive
    // duplicate of any entry other than the one being renamed, and not a case-insensitive
    // duplicate of another entry when the source is absent. A rename that keeps the casing of
    // the source is always fine.
    private static bool IsValidName(IReadOnlyList<string> folders, string from, string to)
    {
        if (to.Length == 0 || to.Length > 64)
            return false;

        bool renaming = IndexOf(folders, from) >= 0;

        foreach (string entry in folders)
        {
            if (!string.Equals(entry, to, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isSource = string.Equals(entry, from, StringComparison.OrdinalIgnoreCase);
            if (!(renaming && isSource))
                return false;
        }

        return true;
    }

    private static Instance WithFolders(Instance instance, IReadOnlyList<string> folders) =>
        new(
            instance.Id,
            instance.Name,
            instance.ArchetypeRef,
            instance.Profile,
            instance.IsPublic,
            instance.Description,
            instance.Category,
            instance.Tags,
            folders,
            instance.OwnerId);
}

/// <summary>The outcome of renaming a folder.</summary>
internal enum FolderRenameOutcome
{
    /// <summary>The registry and every referencing stream now carry the new name. A retried rename lands here without writing.</summary>
    Renamed,

    /// <summary>No instance carries the requested id.</summary>
    InstanceNotFound,

    /// <summary>Neither the old nor the new name is in the registry.</summary>
    SourceNotFound,

    /// <summary>The new name is empty, longer than 64 characters, or a case-insensitive duplicate of another registry entry.</summary>
    InvalidName,
}

/// <summary>The result of a folder rename.</summary>
/// <param name="Outcome">Which of the outcomes occurred.</param>
/// <param name="Instance">The instance carrying the post-rename registry. Null when <see cref="Outcome"/> is <see cref="FolderRenameOutcome.InstanceNotFound"/>, <see cref="FolderRenameOutcome.SourceNotFound"/>, or <see cref="FolderRenameOutcome.InvalidName"/>.</param>
internal sealed record FolderRenameResult(FolderRenameOutcome Outcome, Instance? Instance);
