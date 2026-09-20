namespace Spondere.Core.Config;

// User-set, personal display metadata for a promoted instance (D-CS-021).
// Not queryable by other users.
public sealed record PromotedDisplay
{
    public string Name { get; }                      // human-readable name in this user's UI

    public string? Icon { get; }                     // icon identifier

    public PromotedDisplay(string name, string? icon)
    {
        Name = name;
        Icon = icon;
    }
}