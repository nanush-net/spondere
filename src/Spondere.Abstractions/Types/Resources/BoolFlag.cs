using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Types.Resources;

/// <summary>A boolean flag as a free-form, config-surfaced type.</summary>
/// <remarks>
/// A node uses the flag for an on or off input. The type surfaces itself and accepts a free-form value, so
/// a profile supplies it.
/// </remarks>
public sealed record BoolFlag : IGraphType
{
    /// <summary>The flag's value.</summary>
    public required bool Value { get; init; }

    /// <summary>The type metadata for the flag.</summary>
    public static TypeDefinition TypeDefinition =>
        new()
        {
            ClrType = typeof(BoolFlag),
            Surfacing = Surfacing.Auto,
            SupportsPool = false,
            SupportsFreeForm = true,
            Widget = Widget.CheckBox
        };
}
