using System.Threading;
using System.Threading.Tasks;
using Spondere.Abstractions.Infrastructure;

namespace Spondere.Abstractions.Types;

/// <summary>Defines how one pooled graph type resolves and which entry properties it declares.</summary>
/// <remarks>
/// A pooled type is a graph type whose config value is a reference into a pool: the profile stores a
/// <see cref="IPoolReference.PoolEntryId"/>, and resolution turns that id into a value the node can use.
/// This class holds the qualification check, the scope check, the membership check, and the failure messages,
/// so a type extends it and overrides only what its own pool data needs. A type without pool support reports
/// a null definition instead.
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

    /// <summary>The example id the entry editor shows for this type's entries.</summary>
    /// <remarks>
    /// The base value is generic, so a type that declares no placeholder still gets one. A type whose ids have a
    /// recognisable shape overrides it - an endpoint's ids are short handles, not addresses.
    /// </remarks>
    public virtual string EntryIdPlaceholder => "entry-id";

    /// <summary>Reports whether a key belongs to this type's field set.</summary>
    /// <param name="key">The property key to check.</param>
    /// <returns>True when the type declares the key.</returns>
    public bool IsDeclared(string key) => PoolEntryFields.Any(field => field.Key == key);

    /// <summary>Reads the reference's id, which is the match key against a pool entry.</summary>
    /// <remarks>Every pool reference exposes its id through <see cref="IPoolReference.PoolEntryId"/>, so the lookup needs no per-type code. The id is qualified, so the scope is read from it.</remarks>
    /// <param name="reference">The reference to read.</param>
    /// <returns>The qualified id to match on.</returns>
    protected string GetReferenceId(T reference) => reference.PoolEntryId;

    /// <summary>Validates a reference against the pool entries and resolves it.</summary>
    /// <remarks>This is the non-generic <see cref="IPoolTypeDefinition"/> entry point. It casts to <typeparamref name="T"/> and delegates to the typed overload. The cast is safe: the caller (ConfigResolver) passes the graph value materialized to the input's CLR type, which is <typeparamref name="T"/> by construction.</remarks>
    /// <param name="reference">The graph value to validate. For a pool input this is the reference: the type with its qualified pool entry id set and every pool-derived member empty.</param>
    /// <param name="context">The type being resolved, the scope it resolves in, its own entries, and a cross-type lookup.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>A valid result carrying the resolved value when the reference id matches an entry; otherwise an invalid result naming what the user must fix.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public Task<PoolValidationResult> ValidateAsync(
        object reference,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
        => ValidateAsync((T)reference, context, cancellationToken);

    /// <summary>Validates a typed reference against the pool entries and resolves it.</summary>
    /// <remarks>
    /// Three checks, in this order: the id is qualified, its scope matches the scope being resolved, and the
    /// entry exists in that scope. The scope check is the single place a cross-scope reference is refused, so
    /// a type that resolves a reference into another pool inherits it rather than repeating it.
    /// </remarks>
    /// <param name="reference">The reference to validate.</param>
    /// <param name="context">The resolution context.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>A valid result carrying the resolved value when the reference matches; otherwise an invalid result naming the defect.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    protected virtual Task<PoolValidationResult> ValidateAsync(
        T reference,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string qualifiedId = GetReferenceId(reference);

        if (!PoolReferenceId.TrySplit(qualifiedId, out ComponentScope referenceScope, out string entryId))
        {
            return Task.FromResult(PoolValidationResult.Invalid(
                $"'{qualifiedId}' is not a qualified pool reference. Expected 'client/<entry-id>' or 'server/<entry-id>'; pick the entry again from the pool list."));
        }

        if (referenceScope != context.Scope)
        {
            return Task.FromResult(PoolValidationResult.Invalid(
                $"'{qualifiedId}' names a {PoolReferenceId.ScopeToken(referenceScope)} entry, but this value resolves in the {PoolReferenceId.ScopeToken(context.Scope)} scope. Pick an entry from the same scope."));
        }

        PoolEntry? entry = context.Entries.FirstOrDefault(candidate => candidate.Id == entryId);

        if (entry is null)
        {
            return Task.FromResult(PoolValidationResult.Invalid(
                $"'{qualifiedId}' is not in the {PoolReferenceId.ScopeToken(context.Scope)} pool. Add the entry, or pick another."));
        }

        return ResolveAsync(reference, entry, context, cancellationToken);
    }

    /// <summary>Turns a matched reference into the value a node uses.</summary>
    /// <remarks>
    /// The reference carries intent only - the profile's qualified <see cref="IPoolReference.PoolEntryId"/> -
    /// so a node cannot use it until the pool data is attached. This is that step: it reads the matched
    /// entry's properties and returns the same type with its pool-derived members filled.
    /// The base returns the reference unchanged, which is correct for a type whose entry carries no functional
    /// data. A type that resolves a reference into another pool performs that lookup here, through
    /// <see cref="PoolResolutionContext.GetEntriesAsync"/>, which is why the hook is asynchronous.
    /// </remarks>
    /// <param name="reference">The reference being resolved: the profile's value with its pool-derived members empty. <see cref="ValidateAsync(object, PoolResolutionContext, CancellationToken)"/> produced it.</param>
    /// <param name="entry">The pool entry whose id matched the reference. Its properties carry the data to attach.</param>
    /// <param name="context">The resolution context, for a lookup into another type's pool.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>The resolved value. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    protected virtual Task<PoolValidationResult> ResolveAsync(
        T reference,
        PoolEntry entry,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
        => Task.FromResult(PoolValidationResult.Valid(reference));
}
