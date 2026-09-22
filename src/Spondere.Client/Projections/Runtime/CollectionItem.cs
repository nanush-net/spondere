using System.Collections.Generic;

namespace Spondere.Client.Projections;

// A single item in a collection slot. A bag of named field values.
// The UI reads field values to render (message content, status, etc.).
internal sealed class CollectionItem
{
    public Dictionary<string, object?> Fields { get; } = [];

    public object? GetField(string name) =>
        Fields.TryGetValue(name, out object? value) ? value : null;

    public void SetField(string name, object? value) => Fields[name] = value;
}