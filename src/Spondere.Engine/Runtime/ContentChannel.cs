using System.Text;
using Spondere.Abstractions.Content;

namespace Spondere.Engine.Runtime;

// Named sub-channel of ContentStream. StringBuilder accumulates tokens.
// WriteToken fires TokenWritten for projection stream-binding.
internal sealed class ContentChannel : IContentChannel
{
    private readonly StringBuilder _content = new();
    private bool _closed;

    internal ContentChannel(string kind)
    {
        Kind = kind;
    }

    public string Kind { get; }

    public string Content => _content.ToString();

    public void WriteToken(string token)
    {
        _content.Append(token);
        TokenWritten?.Invoke(token);
    }

    public void Close()
    {
        if (_closed)
            return;

        _closed = true;
        Closed?.Invoke();
    }

    public event Action<string>? TokenWritten;

    public event Action? Closed;
}