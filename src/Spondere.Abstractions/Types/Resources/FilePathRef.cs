namespace Spondere.Abstractions.Types.Resources;

/// <summary>A file path reference: which file a node should read.</summary>
/// <remarks>
/// A profile carries intent only: the qualified entry id. Pool validation fills the path from the matched
/// entry, so the resolved value is the complete file location. The reading node consumes nothing else.
/// </remarks>
public sealed record FilePathRef : IGraphType, IPoolReference
{
    /// <summary>The qualified id of the file path pool entry this reference names.</summary>
    /// <value><c>client/&lt;entry-id&gt;</c> or <c>server/&lt;entry-id&gt;</c>. Empty when the value is not a reference.</value>
    public required string PoolEntryId { get; init; }

    /// <summary>The file's path.</summary>
    /// <value>Filled by pool validation. Empty in a profile.</value>
    public string Path { get; init; } = "";

    /// <summary>The type metadata for the reference.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(FilePathRef),
            DisplayName = "File Paths",
            SupportsPool = true,
            SupportsEmbedded = true,
            Fields =
            [
                new EmbeddedField {Name = nameof(Path), Widget = Widget.TextField }
            ]
        };

    /// <summary>Formats the reference as its qualified entry id.</summary>
    /// <returns>The qualified entry id. Never null.</returns>
    public override string ToString() => PoolEntryId;
}
