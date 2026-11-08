using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Types.Resources;

/// <summary>An integer as an embedded, config-surfaced type.</summary>
/// <remarks>
/// A node uses the number for a counted or bounded input. The type accepts an embedded value, so a profile
/// supplies it, and the graph author decides whether it surfaces.
/// </remarks>
public sealed record IntValue : IGraphType
{
    /// <summary>The number's value.</summary>
    public int Value { get; init; }

    /// <summary>The type metadata for the number.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(IntValue),
            SupportsPool = false,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(Value), Widget = Widget.IntField }
            ]
        };
}