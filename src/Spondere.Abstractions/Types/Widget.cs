namespace Spondere.Abstractions.Types;

/// <summary>The widget axis: how a field of a type renders in the UI.</summary>
/// <remarks>
/// A type declares its default widget here; no widget on the definition means the CLR-default widget. The
/// UI reads this axis and the engine ignores it. This is the type-level default; a per-field override is
/// not built yet.
/// </remarks>
public enum Widget
{
    /// <summary>A single-line text field.</summary>
    TextBox,

    /// <summary>A markdown text field.</summary>
    MdBox,

    /// <summary>A check box.</summary>
    CheckBox,

    /// <summary>A set of numeric fields.</summary>
    NumberFields
}
