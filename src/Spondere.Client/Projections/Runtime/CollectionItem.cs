using System.Collections.Generic;

namespace Spondere.Client.Projections;

/// <summary>One item in a collection slot: a bag of named field values.</summary>
/// <remarks>The UI reads an item's field values to render it.</remarks>
public sealed class CollectionItem
{
    /// <summary>The item's field values, keyed by field name.</summary>
    public Dictionary<string, object?> Fields { get; } = [];

    /// <summary>Reads a field value.</summary>
    /// <param name="name">The field's name.</param>
    /// <returns>The field's value, or null when the item holds no such field.</returns>
    public object? GetField(string name) =>
        Fields.TryGetValue(name, out object? value) ? value : null;

    /// <summary>Sets a field value.</summary>
    /// <param name="name">The field's name.</param>
    /// <param name="value">The value to set, or null.</param>
    public void SetField(string name, object? value) => Fields[name] = value;
}
