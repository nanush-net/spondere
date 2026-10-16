using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Mints sequence numbers for every event stream on the server.</summary>
/// <remarks>
/// One sequence order spans all streams. The last minted number is persisted to a cursor file, which is the
/// deletion-proof floor: at boot the composition derives the floor as the higher of the cursor and the stream
/// tips.
/// </remarks>
internal sealed class EventSequencer
{
    /// <summary>The name of the cursor file.</summary>
    public const string CursorFileName = "seq.cursor";

    private readonly string _cursorPath;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    private long _last;

    public EventSequencer(string root, long floor)
    {
        _cursorPath = Path.Combine(root, CursorFileName);
        _last = floor;
    }

    /// <summary>Reads the persisted cursor.</summary>
    /// <param name="root">The data root the cursor file lives under.</param>
    /// <returns>The last minted sequence number, or 0 when the cursor is absent or unreadable. The boot maximum closes the floor.</returns>
    public static long LoadCursor(string root)
    {
        string cursorPath = Path.Combine(root, CursorFileName);
        if (!File.Exists(cursorPath))
            return 0;

        return long.TryParse(File.ReadAllText(cursorPath).Trim(), out long seq) ? seq : 0;
    }

    /// <summary>Mints the next sequence number.</summary>
    /// <remarks>
    /// Minting and rewriting the cursor are one atomic step across streams: once this returns, the cursor holds
    /// that number or a higher one.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the mint.</param>
    /// <returns>The next sequence number. Never less than the boot floor.</returns>
    public async ValueTask<long> Next(CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            long next = _last + 1;
            _last = next;
            await AtomicWrite.WriteAllTextAsync(_cursorPath, next.ToString(), cancellationToken);
            return next;
        }
        finally
        {
            _writeGate.Release();
        }
    }
}
