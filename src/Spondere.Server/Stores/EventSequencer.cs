using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// Server-global seq mint with a persistent cursor file. The cursor is the
// deletion-proof floor; at boot the composition derives the floor as the max of
// cursor and stream tips.
internal sealed class EventSequencer
{
    public const string CursorFileName = "seq.cursor";

    private readonly string _cursorPath;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    // The last minted seq (boot floor), not the next one.
    private long _last;

    public EventSequencer(string root, long floor)
    {
        _cursorPath = Path.Combine(root, CursorFileName);
        _last = floor;
    }

    // Missing or corrupt cursor returns 0 - the boot max closes the floor.
    public static long LoadCursor(string root)
    {
        string cursorPath = Path.Combine(root, CursorFileName);
        if (!File.Exists(cursorPath))
            return 0;

        return long.TryParse(File.ReadAllText(cursorPath).Trim(), out long seq) ? seq : 0;
    }

    // The gate keeps mint + cursor rewrite atomic across streams: once a mint
    // returns, the cursor already holds that seq or a higher one.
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