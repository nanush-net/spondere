namespace Spondere.Abstractions.Events;

// Base service on INodeContext - every node can emit semantic events.
// The engine provides it; the node does not declare it.
// When contentRef and content are non-null, the emitter uploads to IContentStore
// (store verifies ref == SHA-256(content)) then appends the event.
// The node computes contentRef via ContentHasher before calling.
public interface IEventEmitter
{
    ValueTask EmitAsync(string type, object? data, string? contentRef, ReadOnlyMemory<byte>? content, CancellationToken cancellationToken);
}