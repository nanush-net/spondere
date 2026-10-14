using System.IO;
using Microsoft.Extensions.Logging;
using Spondere.Core.Content;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

// Client content cache (D-ES-019). Two-layer: in-memory LRU + disk persistence.
// Shared across all projections. Written when content arrives (live stream or
// server fetch). Refetch from server on miss. Enables offline view.
//
// Pinning: content refs referenced by an active projection are pinned - they
// are never evicted from either layer. This prevents displayed content from
// disappearing mid-view. The engine pins after activate/state change and
// unpins on deactivate.
//
// Single reader/writer for alpha: the client displays one projection per stream
// at a time. No locks needed.
internal sealed class ContentCache
{
    private readonly IContentStore _contentStore;
    private readonly string _diskCacheDirectory;
    private readonly ILogger<ContentCache> _logger;
    private readonly int _maxMemoryEntries;
    private readonly long _maxDiskBytes;

    // In-memory LRU: content_ref -> bytes, ordered by last access.
    private readonly LinkedList<string> _lruOrder = [];
    private readonly Dictionary<string, (LinkedListNode<string> Node, ReadOnlyMemory<byte> Content)> _memoryCache = [];

    // Pinned refs: never evicted from either layer.
    private readonly HashSet<string> _pinnedRefs = [];

    // Tracked disk usage for eviction decisions.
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

    // Get content by ref. Checks in-memory LRU, then disk, then server.
    // Caches the result in both layers. Returns bytes.
    internal async Task<ReadOnlyMemory<byte>> GetAsync(string contentRef, CancellationToken cancellationToken)
    {
        // Layer 1: in-memory.
        if (_memoryCache.TryGetValue(contentRef, out (LinkedListNode<string> Node, ReadOnlyMemory<byte> Content) entry))
        {
            _lruOrder.Remove(entry.Node);
            _lruOrder.AddFirst(entry.Node);
            return entry.Content;
        }

        // Layer 2: disk.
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
                // Disk read failed - fall through to server fetch.
                _logger.LogWarning("Disk cache read failed for {ContentRef}, fetching from server", contentRef);
            }
        }

        // Layer 3: server. Absence here is a defect - the projection is displaying
        // a content_ref the store does not have (dangling ref), not missing data.
        ReadOnlyMemory<byte>? content = await _contentStore.GetAsync(contentRef, cancellationToken);
        if (content is null)
            throw new InvalidOperationException(
                $"Content '{contentRef}' not found; the projection references a dangling content_ref.");

        await PutAsync(contentRef, content.Value, cancellationToken);
        return content.Value;
    }

    // Add content to the cache (when it arrives from live stream or server fetch).
    // Writes to both in-memory and disk.
    internal async Task PutAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        PutMemory(contentRef, content);
        await PutDiskAsync(contentRef, content, cancellationToken);
    }

    // Mark a content ref as non-evictable. Pinned refs are skipped by both
    // in-memory and disk eviction.
    internal void Pin(string contentRef)
    {
        _pinnedRefs.Add(contentRef);
    }

    // Remove pin. A ref that is no longer pinned becomes eligible for eviction.
    internal void Unpin(string contentRef)
    {
        _pinnedRefs.Remove(contentRef);
    }

    // Unpin all refs.
    internal void UnpinAll()
    {
        _pinnedRefs.Clear();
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

    private void EvictMemory()
    {
        while (_memoryCache.Count > _maxMemoryEntries)
        {
            LinkedListNode<string>? oldest = _lruOrder.Last;
            if (oldest is null)
                return;

            if (_pinnedRefs.Contains(oldest.Value))
            {
                // Pinned: move to front, skip eviction. Try next oldest.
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

        // Track size delta: if file exists, subtract old size first.
        if (File.Exists(path))
        {
            try
            {
                FileInfo existingInfo = new(path);
                _diskBytes -= existingInfo.Length;
            }
            catch (IOException)
            {
                // File may have been deleted between Exists and Length - proceed.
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

    private async Task EvictDiskCoreAsync(CancellationToken cancellationToken)
    {
        DirectoryInfo directory = new(_diskCacheDirectory);
        if (!directory.Exists)
            return;

        // Sort files by last write time (oldest first), evict non-pinned until under limit.
        FileInfo[] files = directory.GetFiles("*.bin");
        Array.Sort(files, static (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));

        foreach (FileInfo file in files)
        {
            if (_diskBytes <= _maxDiskBytes)
                break;

            string refName = Path.GetFileNameWithoutExtension(file.Name);
            if (_pinnedRefs.Contains(refName))
                continue;

            try
            {
                _diskBytes -= file.Length;
                file.Delete();
            }
            catch (IOException)
            {
                // File may have been deleted by another process - proceed.
            }
        }
    }

    private string DiskFilePath(string contentRef)
    {
        return Path.Combine(_diskCacheDirectory, $"{contentRef}.bin");
    }
}