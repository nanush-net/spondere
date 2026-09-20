namespace Spondere.Core.Config;

// One config input in a layout section. Label falls back to the input
// name; overridable here (D-GE-018).
public sealed record LayoutItem
{
    public string Key { get; }                       // <node-id>.<input-name>

    public string? LabelOverride { get; }            // null = fall back to input name

    public LayoutItem(string key, string? labelOverride)
    {
        Key = key;
        LabelOverride = labelOverride;
    }
}