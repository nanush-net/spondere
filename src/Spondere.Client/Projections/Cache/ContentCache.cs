using System.IO;
using Microsoft.Extensions.Logging;
using Spondere.Core.Content;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

/// <summary>Caches content the client displays, in memory and on disk.</summary>
/// <remarks>
/// Two layers over the content store: an in-memory least-recently-used cache and a disk cache. Both are shared
/// across projections. Content is cached when it arrives, whether from a live stream or a server fetch, and a
/// miss refetches it from the server, which lets the client display content without the server.
/// A content reference an active projection uses is pinned, so it is never evicted from either layer and
/// displayed content does not disappear mid-view. Pins are held per owner, an owner being one active projection,
/// so a reference two projections display stays pinned while either still uses it. A projection pins after
/// activation and on a state change, and releases its own pins on deactivation without touching another
/// projection's.
/// The cache is not synchronized: it is driven from the engine's thread.
/// </remarks>
internal sealed class ContentCache
{
    private readonly IContentStore _contentStore;
    private readonly string _diskCacheDirectory;
    private readonly ILogger<ContentCache> _logger;
    private readonly int _maxMemoryEntries;
    private readonly long _maxDiskBytes;

    private readonly LinkedList<string> _lruOrder = [];
    private readonly Dictionary<string, (LinkedListNode<string> Node, ReadOnlyMemory<byte> Content)> _memoryCache = [];

    private readonly Dictionary<string, HashSet<string>> _pinnedRefsByOwner = [];

    private long _diskBytes;

    internal ContentCache(
        IContentStore contentStore,
        string diskCacheDirectory,
        ILogger<ContentCache> logger,
        int maxMemoryEntries = 100,
        long maxDiskBytes = 256 * 1024 * 1024)
    {
        _contentStore = contentStore;
        _diskCacheDirectory = diskCacheDirectory;
        _logger = logger;
        _maxMemoryEntries = maxMemoryEntries;
        _maxDiskBytes = maxDiskBytes;
    }

    /// <summary>Gets content by reference, caching it in both layers.</summary>
    /// <remarks>Checks the memory cache, then the disk cache, then the content store. A read failure on the disk layer falls through to the store.</remarks>
    /// <param name="contentRef">Reference to resolve.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content bytes. Never null.</returns>
    /// <exception cref="InvalidOperationException">The reference resolves to nothing, which means a projection holds a dangling content reference.</exception>
    internal async Task<ReadOnlyMemory<byte>> GetAsync(string contentRef, CancellationToken cancellationToken)
    {
        if (_memoryCache.TryGetValue(contentRef, out (LinkedListNode<string> Node, ReadOnlyMemory<byte> Content) entry))
        {
            _lruOrder.Remove(entry.Node);
            _lruOrder.AddFirst(entry.Node);
            return entry.Content;
        }

        string diskPath = DiskFilePath(contentRef);
        if (File.Exists(diskPath))
        {
            try
            {
                byte[] bytes = await File.ReadAllBytesAsync(diskPath, cancellationToken);
                PutMemory(contentRef, bytes);
                File.SetLastWriteTimeUtc(diskPath, DateTime.UtcNow);
                return bytes;
            }
            catch (IOException)
            {
                _logger.LogWarning("Disk cache read failed for {ContentRef}, fetching from server", contentRef);
            }
        }

        ReadOnlyMemory<byte>? content = await _contentStore.GetAsync(contentRef, cancellationToken);
        if (content is null)
            throw new InvalidOperationException(
                $"Content '{contentRef}' not found; the projection references a dangling content_ref.");

        await PutAsync(contentRef, content.Value, cancellationToken);
        return content.Value;
    }

    /// <summary>Adds content to both cache layers.</summary>
    /// <param name="contentRef">Reference to cache the content under.</param>
    /// <param name="content">Content bytes to cache.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    internal async Task PutAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        PutMemory(contentRef, content);
        await PutDiskAsync(contentRef, content, cancellationToken);
    }

    /// <summary>Marks a content reference as never evicted on behalf of an owner.</summary>
    /// <param name="contentRef">Reference to pin.</param>
    /// <param name="owner">The projection that displays the reference.</param>
    internal void Pin(string contentRef, string owner)
    {
        if (!_pinnedRefsByOwner.TryGetValue(owner, out HashSet<string>? pinnedRefs))
        {
            pinnedRefs = [];
            _pinnedRefsByOwner[owner] = pinnedRefs;
        }

        pinnedRefs.Add(contentRef);
    }

    /// <summary>Removes one owner's pin on a content reference, making it eligible for eviction when no other owner holds it.</summary>
    /// <param name="contentRef">Reference to unpin.</param>
    /// <param name="owner">The projection releasing the reference.</param>
    internal void Unpin(string contentRef, string owner)
    {
        if (_pinnedRefsByOwner.TryGetValue(owner, out HashSet<string>? pinnedRefs))
            pinnedRefs.Remove(contentRef);
    }

    /// <summary>Removes every pin an owner holds.</summary>
    /// <remarks>A projection that deactivates releases only its own pins, so a reference another active projection still displays stays pinned.</remarks>
    /// <param name="owner">The projection releasing its pins.</param>
    internal void UnpinAll(string owner)
    {
        _pinnedRefsByOwner.Remove(owner);
    }

    /// <summary>Reports whether any owner holds a pin on a content reference.</summary>
    /// <param name="contentRef">Reference to check.</param>
    /// <returns>True when at least one owner pins the reference; false otherwise.</returns>
    private bool IsPinned(string contentRef)
    {
        foreach (HashSet<string> pinnedRefs in _pinnedRefsByOwner.Values)
        {
            if (pinnedRefs.Contains(contentRef))
                return true;
        }

        return false;
    }

    private void PutMemory(string contentRef, ReadOnlyMemory<byte> content)
    {
        if (_memoryCache.TryGetValue(contentRef, out (LinkedListNode<string> Node, ReadOnlyMemory<byte> Content) existing))
        {
            _lruOrder.Remove(existing.Node);
            _memoryCache[contentRef] = (existing.Node, content);
            _lruOrder.AddFirst(existing.Node);
            return;
        }

        LinkedListNode<string> node = _lruOrder.AddFirst(contentRef);
        _memoryCache[contentRef] = (node, content);

        EvictMemory();
    }

    /// <summary>Evicts the least recently used entries until the memory layer is within its limit.</summary>
    /// <remarks>A pinned entry moves to the front and is skipped rather than evicted.</remarks>
    private void EvictMemory()
    {
        while (_memoryCache.Count > _maxMemoryEntries)
        {
            LinkedListNode<string>? oldest = _lruOrder.Last;
            if (oldest is null)
                return;

            if (IsPinned(oldest.Value))
            {
                _lruOrder.RemoveLast();
                _lruOrder.AddFirst(oldest);
                continue;
            }

            _lruOrder.RemoveLast();
            _memoryCache.Remove(oldest.Value);
        }
    }

    private async Task PutDiskAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_diskCacheDirectory);

        string path = DiskFilePath(contentRef);

        if (File.Exists(path))
        {
            try
            {
                FileInfo existingInfo = new(path);
                _diskBytes -= existingInfo.Length;
            }
            catch (IOException)
            {
            }
        }

        await AtomicWrite.WriteAllBytesAsync(path, content, cancellationToken);
        _diskBytes += content.Length;

        await EvictDiskAsync(cancellationToken);
    }

    private Task EvictDiskAsync(CancellationToken cancellationToken)
    {
        if (_diskBytes <= _maxDiskBytes)
            return Task.CompletedTask;

        return EvictDiskCoreAsync(cancellationToken);
    }

    /// <summary>Evicts the oldest disk entries until the disk layer is within its limit.</summary>
    /// <remarks>A pinned entry is skipped rather than deleted. A file another process already deleted is skipped.</remarks>
    /// <param name="cancellationToken">Cancels the eviction.</param>
    private async Task EvictDiskCoreAsync(CancellationToken cancellationToken)
    {
        DirectoryInfo directory = new(_diskCacheDirectory);
        if (!directory.Exists)
            return;

        FileInfo[] files = directory.GetFiles("*.bin");
        Array.Sort(files, static (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));

        foreach (FileInfo file in files)
        {
            if (_diskBytes <= _maxDiskBytes)
                break;

            string refName = Path.GetFileNameWithoutExtension(file.Name);
            if (IsPinned(refName))
                continue;

            try
            {
                _diskBytes -= file.Length;
                file.Delete();
            }
            catch (IOException)
            {
            }
        }
    }

    private string DiskFilePath(string contentRef)
    {
        return Path.Combine(_diskCacheDirectory, $"{contentRef}.bin");
    }
}
