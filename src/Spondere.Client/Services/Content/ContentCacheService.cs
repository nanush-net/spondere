using System.IO;
using Microsoft.Extensions.Logging;
using Spondere.Core.Content;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Content;

/// <summary>Caches content the client displays, in memory and on disk.</summary>
/// <remarks>
/// Two layers over the content store: an in-memory least-recently-used cache and a disk cache. Both are shared by
/// every consumer of content: the projection engines and the hub that resolves content for the browser. A read
/// caches the bytes it returns, and a miss refetches them from the server, which lets the client display content
/// without the server.
/// A content reference an active projection uses is pinned, so it is evicted last and only under capacity pressure.
/// Pins are held per owner, an owner being one active projection, so a reference two projections display stays pinned
/// while either still uses it. A projection pins after activation and on a state change, and releases its own pins on
/// deactivation without touching another projection's.
/// Both layers are bounded: the memory layer by entry count and by total bytes, the disk layer by total bytes.
/// The memory layer, the LRU order, its byte counter, and the pin sets are one compound structure guarded by a
/// single lock; disk I/O never runs under it. The disk byte counter uses interlocked operations.
/// </remarks>
public sealed class ContentCacheService
{
    private readonly IContentStore _contentStore;
    private readonly string _diskCacheDirectory;
    private readonly ILogger<ContentCacheService> _logger;
    private readonly int _maxMemoryEntries;
    private readonly long _maxMemoryBytes;
    private readonly long _maxDiskBytes;

    private readonly Lock _lock = new();
    private readonly LinkedList<string> _lruOrder = [];
    private readonly Dictionary<string, (LinkedListNode<string> Node, ReadOnlyMemory<byte> Content)> _memoryCache = [];
    private readonly Dictionary<string, HashSet<string>> _pinnedRefsByOwner = [];

    private long _memoryBytes;
    private long _diskBytes;

    internal ContentCacheService(
        IContentStore contentStore,
        string diskCacheDirectory,
        ILogger<ContentCacheService> logger,
        int maxMemoryEntries,
        long maxMemoryBytes,
        long maxDiskBytes = 256 * 1024 * 1024)
    {
        _contentStore = contentStore;
        _diskCacheDirectory = diskCacheDirectory;
        _logger = logger;
        _maxMemoryEntries = maxMemoryEntries;
        _maxMemoryBytes = maxMemoryBytes;
        _maxDiskBytes = maxDiskBytes;
    }

    /// <summary>Gets content by reference, caching it in both layers.</summary>
    /// <remarks>Checks the memory cache, then the disk cache, then the content store. A read failure on the disk layer falls through to the store.</remarks>
    /// <param name="contentRef">Reference to resolve.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content bytes. Never null.</returns>
    /// <exception cref="InvalidOperationException">The reference resolves to nothing, which means the caller holds a dangling content reference.</exception>
    internal async Task<ReadOnlyMemory<byte>> GetAsync(string contentRef, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_memoryCache.TryGetValue(contentRef, out (LinkedListNode<string> Node, ReadOnlyMemory<byte> Content) entry))
            {
                _lruOrder.Remove(entry.Node);
                _lruOrder.AddFirst(entry.Node);
                return entry.Content;
            }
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
                $"Content '{contentRef}' not found; the reference is dangling.");

        await PutAsync(contentRef, content.Value, cancellationToken);
        return content.Value;
    }

    /// <summary>Adds content to both cache layers.</summary>
    /// <param name="contentRef">Reference to cache the content under.</param>
    /// <param name="content">Content bytes to cache.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    private async Task PutAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        PutMemory(contentRef, content);
        await PutDiskAsync(contentRef, content, cancellationToken);
    }

    /// <summary>Marks a content reference as eviction-ordered last on behalf of an owner.</summary>
    /// <param name="contentRef">Reference to pin.</param>
    /// <param name="owner">The projection that displays the reference.</param>
    internal void Pin(string contentRef, string owner)
    {
        lock (_lock)
        {
            if (!_pinnedRefsByOwner.TryGetValue(owner, out HashSet<string>? pinnedRefs))
            {
                pinnedRefs = [];
                _pinnedRefsByOwner[owner] = pinnedRefs;
            }

            pinnedRefs.Add(contentRef);
        }
    }

    /// <summary>Removes one owner's pin on a content reference, making it eligible for eviction when no other owner holds it.</summary>
    /// <param name="contentRef">Reference to unpin.</param>
    /// <param name="owner">The projection releasing the reference.</param>
    internal void Unpin(string contentRef, string owner)
    {
        lock (_lock)
        {
            if (_pinnedRefsByOwner.TryGetValue(owner, out HashSet<string>? pinnedRefs))
                pinnedRefs.Remove(contentRef);
        }
    }

    /// <summary>Removes every pin an owner holds.</summary>
    /// <remarks>A projection that deactivates releases only its own pins, so a reference another active projection still displays stays pinned.</remarks>
    /// <param name="owner">The projection releasing its pins.</param>
    internal void UnpinAll(string owner)
    {
        lock (_lock)
            _pinnedRefsByOwner.Remove(owner);
    }

    /// <summary>Reports whether any owner holds a pin on a content reference. Caller holds the lock.</summary>
    /// <param name="contentRef">Reference to check.</param>
    /// <returns>True when at least one owner pins the reference; false otherwise.</returns>
    private bool IsPinnedLocked(string contentRef)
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
        lock (_lock)
        {
            if (_memoryCache.TryGetValue(contentRef, out (LinkedListNode<string> Node, ReadOnlyMemory<byte> Content) existing))
            {
                _memoryBytes += content.Length - existing.Content.Length;
                _lruOrder.Remove(existing.Node);
                _memoryCache[contentRef] = (existing.Node, content);
                _lruOrder.AddFirst(existing.Node);
                EvictMemoryLocked();
                return;
            }

            LinkedListNode<string> node = _lruOrder.AddFirst(contentRef);
            _memoryCache[contentRef] = (node, content);
            _memoryBytes += content.Length;

            EvictMemoryLocked();
        }
    }

    /// <summary>Evicts the least recently used entries until the memory layer is within both of its limits. Caller holds the lock.</summary>
    /// <remarks>Pinned entries are evicted only after every unpinned entry is gone; the loop always terminates.</remarks>
    private void EvictMemoryLocked()
    {
        while (_memoryCache.Count > _maxMemoryEntries || _memoryBytes > _maxMemoryBytes)
        {
            LinkedListNode<string>? victim = FindEvictionCandidateLocked();
            if (victim is null)
                return;

            _lruOrder.Remove(victim);
            _memoryBytes -= _memoryCache[victim.Value].Content.Length;
            _memoryCache.Remove(victim.Value);
        }
    }

    /// <summary>Finds the eviction candidate: the oldest unpinned entry, or the oldest entry when every entry is pinned. Caller holds the lock.</summary>
    private LinkedListNode<string>? FindEvictionCandidateLocked()
    {
        for (LinkedListNode<string>? node = _lruOrder.Last; node is not null; node = node.Previous)
        {
            if (!IsPinnedLocked(node.Value))
                return node;
        }

        return _lruOrder.Last;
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
                Interlocked.Add(ref _diskBytes, -existingInfo.Length);
            }
            catch (IOException)
            {
            }
        }

        await AtomicWrite.WriteAllBytesAsync(path, content, cancellationToken);
        Interlocked.Add(ref _diskBytes, content.Length);

        await EvictDiskAsync(cancellationToken);
    }

    private Task EvictDiskAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Read(ref _diskBytes) <= _maxDiskBytes)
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
            if (Interlocked.Read(ref _diskBytes) <= _maxDiskBytes)
                break;

            string refName = Path.GetFileNameWithoutExtension(file.Name);

            lock (_lock)
            {
                if (IsPinnedLocked(refName))
                    continue;
            }

            try
            {
                Interlocked.Add(ref _diskBytes, -file.Length);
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
