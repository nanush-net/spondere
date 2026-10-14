using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Types.Resources;

// Boolean flag as a free-form, config-surfaced type (D-GE-058). A node uses it
// for on/off inputs (e.g. the extractor's inclusion flags). Surfacing = Auto so
// it config-surfaces itself; free-form so the profile can supply it.
public sealed record BoolFlag : IGraphType
{
    public required bool Value { get; init; }

    public static TypeDefinition TypeDefinition =>
        new()
        {
            TypeName = TypeNames.BoolFlag,
            ClrType = typeof(BoolFlag),
            Surfacing = Surfacing.Auto,
            SupportsPool = false,
            SupportsFreeForm = true,
            Widget = Widget.CheckBox
        };
}
