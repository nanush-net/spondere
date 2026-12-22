using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.PoolTypes;

/// <summary>Defines the file path pool: its entry fields and how a path reference resolves.</summary>
/// <remarks>
/// A path entry carries the file path. A profile stores only the entry id, so resolution reads the
/// entry's <c>path</c> and attaches it to the reference.
/// </remarks>
public sealed class FilePathRefPoolTypeDefinition : PoolTypeDefinition<FilePathRef>
{
    private static readonly PoolEntryField PathField = new()
    {
        Key = "path",
        Label = "File path",
        Tooltip = "The file path a reference resolves to.",
        Widget = Widget.FilePath
    };

    /// <summary>The entry properties a path entry declares.</summary>
    /// <remarks>Declared in display order: the friendly label first, then the file path.</remarks>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName, PathField];

    /// <summary>The example id the entry editor shows.</summary>
    public override string EntryIdPlaceholder => "system-prompt-file";

    /// <summary>Rejects a reference to a server-scoped entry before the base checks run.</summary>
    /// <remarks>
    /// A file path names a location on one machine, so a server-scoped entry is never a valid target.
    /// </remarks>
    /// <param name="reference">The reference to validate.</param>
    /// <param name="context">The resolution context.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>An invalid result when the reference names a server-scoped entry; otherwise the base validation.</returns>
    protected override Task<PoolValidationResult> ValidateAsync(
        FilePathRef reference,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        if (PoolReferenceId.TrySplit(reference.PoolEntryId, out ComponentScope scope, out _)
            && scope == ComponentScope.Server)
        {
            return Task.FromResult(PoolValidationResult.Invalid(
                "File path references are client-scope only. Pick an entry from the client pool."));
        }

        return base.ValidateAsync(reference, context, cancellationToken);
    }

    /// <summary>Attaches the pool entry's path to a matched path reference.</summary>
    /// <remarks>
    /// The path comes from the matched entry's properties and falls back to the entry's id when absent, so a
    /// pool whose entries carry no path property still resolves to something readable.
    /// </remarks>
    /// <param name="reference">The reference being resolved, carrying only the pool entry id.</param>
    /// <param name="entry">The pool entry whose id matched the reference.</param>
    /// <param name="context">The resolution context. A path entry resolves from its own pool, so the context is unused.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>A valid result carrying the reference with its path set. Never null.</returns>
    protected override Task<PoolValidationResult> ResolveAsync(
        FilePathRef reference,
        PoolEntry entry,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        FilePathRef resolved = reference with
        {
            Path = entry.Properties?.GetValueOrDefault(PathField.Key) ?? entry.Id
        };

        return Task.FromResult(PoolValidationResult.Valid(resolved));
    }
}
