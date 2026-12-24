using Spondere.Core.Entities;

namespace Spondere.Client.Services.Entities;

public sealed partial class EntityService // Stream folders
{
    /// <summary>Adds a folder to an instance's registry.</summary>
    /// <remarks>The registry write is a client-side read-modify-write, like the instance rename path. Raises the instance-updated event so browsers refetch the instance.</remarks>
    /// <param name="instanceId">Id of the instance whose registry gains the folder.</param>
    /// <param name="name">The folder name. Trimmed, non-empty, at most 64 characters, not a case-insensitive duplicate of an existing entry.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The updated instance, or null when the instance does not exist.</returns>
    /// <exception cref="ArgumentException">The name is empty, longer than 64 characters, or a case-insensitive duplicate of an existing entry.</exception>
    public async Task<Instance?> AddStreamFolderAsync(
        string instanceId,
        string name,
        CancellationToken cancellationToken)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > 64)
            throw new ArgumentException("The folder name must be 1-64 characters after trimming.", nameof(name));

        Instance? existing = await _instances.ReadAsync(instanceId, cancellationToken).AsTask();
        if (existing is null)
            return null;

        if (existing.StreamFolders.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException($"The folder \"{trimmed}\" already exists.", nameof(name));

        Instance updated = new(
            existing.Id,
            existing.Name,
            existing.ArchetypeRef,
            existing.Profile,
            existing.IsPublic,
            existing.Description,
            existing.Category,
            existing.Tags,
            [.. existing.StreamFolders, trimmed],
            existing.OwnerId);

        return await UpdateInstanceAsync(updated, cancellationToken);
    }

    /// <summary>Removes a folder from an instance's registry.</summary>
    /// <remarks>
    /// Refuses while any stream of the instance is filed under the folder; the caller unfiles or archives those streams first.
    /// The registry write is a client-side read-modify-write, like the instance rename path. Raises the instance-updated event so browsers refetch the instance.
    /// </remarks>
    /// <param name="instanceId">Id of the instance whose registry loses the folder.</param>
    /// <param name="name">The folder name to remove.</param>
    /// <param name="cancellationToken">Cancels the reads and the write.</param>
    /// <returns>The updated instance, or null when the instance does not exist, the folder is absent, or a stream is still filed under it.</returns>
    public async Task<Instance?> RemoveStreamFolderAsync(
        string instanceId,
        string name,
        CancellationToken cancellationToken)
    {
        Instance? existing = await _instances.ReadAsync(instanceId, cancellationToken).AsTask();
        if (existing is null)
            return null;

        if (!existing.StreamFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
            return null;

        IReadOnlyList<EventStream> streams = await _eventStreamService.ListAsync(instanceId, null, cancellationToken);
        if (streams.Any(stream => string.Equals(stream.Folder, name, StringComparison.OrdinalIgnoreCase)))
            return null;

        Instance updated = new(
            existing.Id,
            existing.Name,
            existing.ArchetypeRef,
            existing.Profile,
            existing.IsPublic,
            existing.Description,
            existing.Category,
            existing.Tags,
            existing.StreamFolders
                .Where(folder => !string.Equals(folder, name, StringComparison.OrdinalIgnoreCase))
                .ToList(),
            existing.OwnerId);

        return await UpdateInstanceAsync(updated, cancellationToken);
    }

    /// <summary>Files a stream under a folder, or unfiles it.</summary>
    /// <remarks>Raises the stream-folder-changed event so browsers can merge the folder into the roster cache.</remarks>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="folder">The folder to file the stream under, or null to clear it. Must name an entry in the owning instance's registry.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated stream, or null when the stream does not exist.</returns>
    public async Task<EventStream?> SetStreamFolderAsync(
        string eventStreamId,
        string? folder,
        CancellationToken cancellationToken)
    {
        EventStream? updated = await _streamFolders.SetStreamFolderAsync(eventStreamId, folder, cancellationToken);
        if (updated is not null)
            OnEventStreamFolderChanged?.Invoke(updated);
        return updated;
    }

    /// <summary>Renames a folder and rewrites every stream filed under it.</summary>
    /// <remarks>The rename is one server-side operation, so the registry and the streams cannot drift apart. Raises the instance-updated event when the server returns the renamed instance, so every browser refreshes the registry; the caller invalidates the roster for the folder names carried by the streams.</remarks>
    /// <param name="instanceId">Id of the instance whose registry holds the folder.</param>
    /// <param name="from">The current folder name.</param>
    /// <param name="to">The new folder name. Trimmed, non-empty, at most 64 characters, not a case-insensitive duplicate of another entry.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated instance, or null when neither the old nor the new name is in the registry.</returns>
    public async Task<Instance?> RenameStreamFolderAsync(
        string instanceId,
        string from,
        string to,
        CancellationToken cancellationToken)
    {
        Instance? renamed = await _streamFolders.RenameFolderAsync(instanceId, from, to, cancellationToken);
        if (renamed is not null)
            OnInstanceUpdated?.Invoke(renamed);

        return renamed;
    }
}
