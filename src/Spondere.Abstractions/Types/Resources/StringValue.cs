namespace Spondere.Abstractions.Types.Resources;

/// <summary>A string carried on a port or held as a config value.</summary>
/// <remarks>
/// Both a pool type and an embedded type: a value can be picked from a pool of strings or written directly
/// in a profile, and the profile entry's config source selects which.
/// <see cref="PoolEntryId"/> identifies the pool entry and <see cref="Text"/> is the string itself, so the two
/// are independent: the same text can sit under different entries, and an entry's id survives a value edit.
/// The type declares the single-line text box widget.
/// </remarks>
public sealed record StringValue : IGraphType, IPoolReference
{
    /// <summary>The string's value.</summary>
    /// <value>Empty on a pool reference, which carries no value until the pool resolves it.</value>
    public string Text { get; init; } = "";

    /// <summary>The id of the pool entry this value references.</summary>
    /// <value>Empty when the value is embedded rather than picked from a pool.</value>
    public string PoolEntryId { get; init; } = "";

    /// <summary>The type metadata for the string.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(StringValue),
            SupportsPool = true,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(Text), Widget = Widget.TextBox }
            ]
        };
}
