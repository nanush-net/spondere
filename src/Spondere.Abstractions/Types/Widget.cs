namespace Spondere.Abstractions.Types;

/// <summary>How a value is entered.</summary>
/// <remarks>
/// A type declares one widget per embedded field, and a pool type declares one per entry field, so a surface
/// renders the right control without knowing the type. The engine ignores this axis.
/// </remarks>
public enum Widget
{
    /// <summary>A single-line text field.</summary>
    TextField,

    /// <summary>A resizable text box for passages of text.</summary>
    TextBox,

    /// <summary>A markdown text field.</summary>
    MdBox,

    /// <summary>A check box.</summary>
    CheckBox,

    /// <summary>A single integer.</summary>
    IntField,

    /// <summary>A single decimal number.</summary>
    FloatField,

    /// <summary>A picker over another pool type's entries.</summary>
    /// <remarks>The field's <see cref="PoolEntryField.TargetTypeName"/> names the type whose entries are offered.</remarks>
    PoolEntry,

    /// <summary>A picker over the registered inference adapter keys.</summary>
    AdapterKey,

    /// <summary>A picker over the variable names a graph's variable nodes declare.</summary>
    /// <remarks>
    /// The options are graph data rather than a catalog, so the surface that holds the graph supplies them. A
    /// surface with no graph in reach, such as an instance profile, enters the name as text.
    /// </remarks>
    VariableName,

    /// <summary>A picker over a fixed list of string values.</summary>
    /// <remarks>The field's <see cref="EmbeddedField.SelectOptions"/> names the values. The stored value is one of them.</remarks>
    Select,

    /// <summary>A file path with a browse button that opens the system file picker.</summary>
    FilePath,

    /// <summary>A provider model id, with a fill-from-provider affordance.</summary>
    /// <remarks>The control offers a free-text field plus a fetch that asks the selected provider for its model list. The fetch runs where the provider's credential lives; the browser never sees it.</remarks>
    ModelList,
}
