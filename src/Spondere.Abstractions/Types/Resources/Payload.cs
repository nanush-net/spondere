namespace Spondere.Abstractions.Types.Resources;

/// <summary>A trigger's payload carried on a port.</summary>
/// <remarks>
/// A runtime payload rather than config: the type is neither pooled nor embedded, so it never surfaces in
/// the configuration surface. The engine routes the payload and a parser node interprets it; the type
/// itself imposes no shape on the data.
/// </remarks>
public sealed record Payload : IGraphType
{
    /// <summary>The payload's data.</summary>
    /// <value>Null when the trigger fired without a payload. The node that interprets the payload decides what shapes it accepts.</value>
    public object? Data { get; init; }

    /// <summary>The type metadata for the payload.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(Payload),
            SupportsPool = false,
            SupportsEmbedded = false
        };
}
