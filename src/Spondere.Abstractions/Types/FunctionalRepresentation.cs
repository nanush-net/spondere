namespace Spondere.Abstractions.Types;

/// <summary>A snapshot of a resolved value's properties.</summary>
/// <remarks>
/// The snapshot feeds cache hashing. The hash itself is not computed yet; the type exists so the
/// foundation is in place.
/// </remarks>
public sealed record FunctionalRepresentation
{
    /// <summary>The resolved value's functional properties.</summary>
    /// <value>Key and value pairs that identify the value's function.</value>
    public required IReadOnlyDictionary<string, string> Properties { get; init; }
}
