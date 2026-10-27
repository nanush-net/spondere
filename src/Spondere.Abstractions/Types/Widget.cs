namespace Spondere.Abstractions.Types;

/// <summary>How a value is entered.</summary>
/// <remarks>
/// A type declares one widget per embedded field, and a pool type declares one per entry field, so a surface
/// renders the right control without knowing the type. The engine ignores this axis.
/// </remarks>
public enum Widget
{
    /// <summary>A single-line text box.</summary>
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
}
