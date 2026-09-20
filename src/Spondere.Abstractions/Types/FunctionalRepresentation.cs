namespace Spondere.Abstractions.Types;

// D-CS-037: snapshot of a resolved resource's properties for cache hashing.
// Hash computation lands with per-stream cache (CP3+); the method and its
// implementation exist now so the foundation is in place.
public sealed record FunctionalRepresentation
{
    public required IReadOnlyDictionary<string, string> Properties { get; init; }
}
