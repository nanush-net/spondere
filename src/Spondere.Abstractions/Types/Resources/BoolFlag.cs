using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Types.Resources;

/// <summary>A boolean flag as an embedded, config-surfaced type.</summary>
/// <remarks>
/// A node uses the flag for an on or off input. The type accepts an embedded value, so a profile supplies
/// it, and the graph author decides whether it surfaces.
/// </remarks>
public sealed record BoolFlag : IGraphType
{
    /// <summary>The flag's value.</summary>
    public bool Value { get; init; }

    /// <summary>The type metadata for the flag.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(BoolFlag),
            SupportsPool = false,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(Value), Widget = Widget.CheckBox }
            ]
        };
}
