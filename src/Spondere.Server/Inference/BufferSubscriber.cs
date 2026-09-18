using System.Text;
using Spondere.Abstractions.Content;

namespace Spondere.Server.Inference;

// Reads from a ServerContentStream's shared buffer and writes lines to an
// output stream (HTTP response body). Each subscriber owns its own cursor -
// multiple subscribers read independently without interfering. The buffer
// is passive; the subscriber drives the read.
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

    // Read from the buffer at the cursor position, write lines to the output
    // stream. Waits for new data via Monitor signal. Exits on completion
    // (all lines drained) or client disconnect (IOException).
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
            // Client disconnected - subscriber exits, buffer lives on.
        }
    }
}
