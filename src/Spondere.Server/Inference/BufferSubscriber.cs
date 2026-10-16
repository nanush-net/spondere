using System.Text;
using Spondere.Abstractions.Content;

namespace Spondere.Server.Inference;

/// <summary>Drains a content stream's shared buffer to an output stream.</summary>
/// <remarks>
/// Each subscriber owns its cursor, so several subscribers read the same buffer independently without
/// interfering. The buffer is passive; the subscriber drives the read.
/// Draining ends when the buffer is complete and every line is drained, or when the client disconnects.
/// </remarks>
internal sealed class BufferSubscriber
{
    private readonly ServerContentStream _stream;
    private readonly Stream _output;
    private int _cursor;

    internal BufferSubscriber(ServerContentStream stream, Stream output, int cursor)
    {
        _stream = stream;
        _output = output;
        _cursor = cursor;
    }

    /// <summary>Writes every line from the cursor onward to the output stream.</summary>
    /// <remarks>Waits for new data between reads, and exits when the buffer completes or the client disconnects. A client disconnect leaves the buffer in place.</remarks>
    /// <param name="cancellationToken">Cancels the drain. A cancelled drain is the client-disconnect case and returns normally.</param>
    internal async Task DrainAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                (List<string> lines, int newCursor, bool completed) = _stream.ReadFrom(_cursor);
                _cursor = newCursor;

                foreach (string line in lines)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                    await _output.WriteAsync(bytes, cancellationToken);
                    await _output.FlushAsync(cancellationToken);
                }

                if (completed)
                    break;

                _stream.WaitForData(_cursor, TimeSpan.FromSeconds(1));
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
