namespace Spondere.Abstractions.Types;

/// <summary>How a pool entry field's value is entered.</summary>
/// <remarks>
/// A type declares each entry field's widget, so the entry editor renders the right control without knowing
/// the type. The engine ignores this axis.
/// </remarks>
public enum Widget
{
    /// <summary>A single-line text box.</summary>
    TextBox,

    /// <summary>A markdown text field.</summary>
    MdBox,

    /// <summary>A check box.</summary>
    CheckBox,

    /// <summary>A set of numeric fields.</summary>
    NumberFields,

    /// <summary>A picker over another pool type's entries.</summary>
    /// <remarks>The field's <see cref="PoolEntryField.TargetTypeName"/> names the type whose entries are offered.</remarks>
    PoolEntry,

    /// <summary>A picker over the registered inference adapter keys.</summary>
    AdapterKey,
}
