namespace Spondere.Abstractions.Types;

// D-UI-019: the widget axis - how a field renders in the UI. A type declares
// its default widget here; absent (null on TypeDefinition) means the
// CLR-default widget. This is the type-level default, overridable per field by
// attribute once that axis lands (post-alpha). UI consumes, engine ignores
// (D-GE-008). CLR-default resolution is to be decided.
public enum Widget
{
    TextBox,
    MdBox,
    CheckBox,
    NumberFields
}
