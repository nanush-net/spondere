namespace Spondere.Core.Config;

/// <summary>One config input placed in a layout section.</summary>
/// <remarks>The label falls back to the input name and is overridable here.</remarks>
public sealed record LayoutItem
{
    /// <summary>The config key of the input.</summary>
    /// <value>The node id and the input name, joined by a dot.</value>
    public string Key { get; }

    /// <summary>The label shown for the input.</summary>
    /// <value>Null falls back to the input name.</value>
    public string? LabelOverride { get; }

    /// <summary>Creates a layout item.</summary>
    /// <param name="key">Config key of the input.</param>
    /// <param name="labelOverride">Label for the input, or null to fall back to the input name.</param>
    public LayoutItem(string key, string? labelOverride)
    {
        Key = key;
        LabelOverride = labelOverride;
    }
}
