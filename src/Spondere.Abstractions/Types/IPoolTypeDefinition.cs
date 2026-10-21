namespace Spondere.Abstractions.Types;

/// <summary>Defines a pooled graph type: its entry fields and how a reference resolves.</summary>
/// <remarks>
/// Only a pool type has a definition; a type without pool support reports none.
/// <para>
/// Two consumers, two parts. The entry editor reads <see cref="PoolEntryFields"/> so a user never enters a raw
/// property key. The config resolver calls <see cref="ValidateAsync"/>, which checks the reference against the
/// pool entries and resolves it.
/// </para>
/// </remarks>
public interface IPoolTypeDefinition
{
    /// <summary>The entry properties this type declares.</summary>
    /// <remarks>
    /// This is the type's whole entry contract: the entry editor renders exactly these properties, and the
    /// pool facade rejects an entry carrying any other key. A type that includes
    /// <see cref="PoolEntryField.DisplayName"/> offers a friendly entry label; one that does not shows entries
    /// by id only.
    /// </remarks>
    IReadOnlyList<PoolEntryField> PoolEntryFields { get; }

    /// <summary>The example id the entry editor shows for this type's entries.</summary>
    /// <remarks>
    /// An entry id is the one field whose role is not obvious: it is the key a profile binds to, not a value the
    /// type reads. The placeholder is where a type says what its ids look like, so the field teaches its role
    /// instead of relying on its label. Every value is a deliberate non-example - a plausible id would be typed
    /// literally.
    /// </remarks>
    string EntryIdPlaceholder { get; }

    /// <summary>Reports whether a key belongs to this type's field set.</summary>
    /// <param name="key">The property key to check.</param>
    /// <returns>True when the type declares the key.</returns>
    bool IsDeclared(string key);

    /// <summary>Validates a reference against the pool entries and resolves it.</summary>
    /// <param name="reference">The graph value to validate. For a pool input this is the reference: the type with its qualified pool entry id set and every pool-derived member empty.</param>
    /// <param name="context">The type being resolved, the scope it resolves in, its own entries, and a cross-type lookup.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>A valid result carrying the resolved value, or an invalid result carrying an error naming what the user must fix. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<PoolValidationResult> ValidateAsync(
        object reference,
        PoolResolutionContext context,
        CancellationToken cancellationToken);
}
