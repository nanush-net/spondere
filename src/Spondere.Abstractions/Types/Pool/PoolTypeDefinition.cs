using System.Threading;
using System.Threading.Tasks;

namespace Spondere.Abstractions.Types;

/// <summary>Defines how one pooled graph type resolves and which entry properties it declares.</summary>
/// <remarks>
/// A pooled type is a graph type whose config value is a reference into a pool: the profile stores a
/// <see cref="IPoolReference.PoolEntryId"/>, and resolution turns that id into a value the node can use.
/// This class holds the membership check, the reference lookup, and the failure message, so a type extends it
/// and overrides only what its own pool data needs. A free-form type reports a null definition instead.
/// <para>
/// A type's <see cref="PoolEntryFields"/> is its whole entry contract: the entry editor renders exactly these
/// properties, and the pool facade rejects an entry carrying any other key. A type that declares the
/// framework's <see cref="PoolEntryField.DisplayName"/> field offers a friendly label; one that does not
/// shows entries by id only.
/// </para>
/// </remarks>
public abstract class PoolTypeDefinition<T> : IPoolTypeDefinition where T : IGraphType, IPoolReference
{
    /// <summary>The entry properties this type declares.</summary>
    /// <remarks>
    /// The base declares none, so a type that stores no functional data needs no declaration. A type that
    /// wants a friendly entry label includes <see cref="PoolEntryField.DisplayName"/> in its list.
    /// </remarks>
    public virtual IReadOnlyList<PoolEntryField> PoolEntryFields => [];

    /// <summary>Reports whether a key belongs to this type's field set.</summary>
    /// <param name="key">The property key to check.</param>
    /// <returns>True when the type declares the key.</returns>
    public bool IsDeclared(string key) => PoolEntryFields.Any(field => field.Key == key);

    /// <summary>Reads the reference's id, which is the match key against a pool entry.</summary>
    /// <remarks>Every pool reference exposes its id through <see cref="IPoolReference.PoolEntryId"/>, so the lookup needs no per-type code.</remarks>
    /// <param name="reference">The reference to read.</param>
    /// <returns>The id to match on.</returns>
    protected string GetReferenceId(T reference) => reference.PoolEntryId;

    /// <summary>Validates a reference against pool entries and resolves it.</summary>
    /// <remarks>This is the non-generic <see cref="IPoolTypeDefinition"/> entry point. It casts to <typeparamref name="T"/> and delegates to the typed overload. The cast is safe: the caller (ConfigResolver) passes the graph value materialized to the input's CLR type, which is <typeparamref name="T"/> by construction.</remarks>
    /// <param name="reference">The graph value to validate. For a pool input this is the reference: the type with <see cref="IPoolReference.PoolEntryId"/> set and every pool-derived member empty.</param>
    /// <param name="entries">The pool entries to validate against.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>A valid result carrying the resolved value when the reference id matches an entry; otherwise an invalid result naming the id.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public Task<PoolValidationResult> ValidateAsync(
        object reference,
        IReadOnlyList<PoolEntry> entries,
        CancellationToken cancellationToken)
        => ValidateAsync((T)reference, entries, cancellationToken);

    /// <summary>Validates a typed reference against pool entries and resolves it.</summary>
    /// <param name="reference">The reference to validate.</param>
    /// <param name="entries">The pool entries to validate against.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>A valid result carrying the resolved value when the reference id matches an entry; otherwise an invalid result naming the id.</returns>
    protected virtual Task<PoolValidationResult> ValidateAsync(
        T reference,
        IReadOnlyList<PoolEntry> entries,
        CancellationToken cancellationToken)
    {
        string referenceId = GetReferenceId(reference);
        PoolEntry? entry = entries.FirstOrDefault(e => e.Id == referenceId);

        if (entry is null)
            return Task.FromResult(PoolValidationResult.Invalid($"'{referenceId}' not found in pool"));

        return Task.FromResult(PoolValidationResult.Valid(ResolveFromPoolEntry(reference, entry)));
    }

    /// <summary>Turns a matched reference into the value a node uses.</summary>
    /// <remarks>
    /// The reference carries intent only - the profile's <see cref="IPoolReference.PoolEntryId"/> - so a
    /// node cannot use it until the pool data is attached. This is that step: it reads the matched entry's
    /// properties and returns the same type with its pool-derived members filled. The base returns the
    /// reference unchanged, which is correct for a type whose entry carries no functional data.
    /// </remarks>
    /// <param name="reference">The reference being resolved: the profile's value with its pool-derived members empty. <see cref="ValidateAsync"/> produced it.</param>
    /// <param name="entry">The pool entry whose id matched the reference. Its properties carry the data to attach.</param>
    /// <returns>The resolved value. Never null.</returns>
    protected virtual T ResolveFromPoolEntry(T reference, PoolEntry entry) => reference;
}
