using System.Threading;
using System.Threading.Tasks;

namespace Spondere.Abstractions.Types;

/// <summary>Validates a reference by membership against a pool's entries.</summary>
/// <remarks>
/// A pool type extends this class and overrides the reference lookup, which is a few lines. The base holds
/// the membership check and the failure message. A free-form type reports a null validator instead, so it
/// needs no validation code.
/// </remarks>
public abstract class PoolValidator : ITypeValidator
{
    /// <summary>The pool the validator validates against.</summary>
    public abstract string PoolName { get; }

    /// <summary>Reads the reference's id, which is the match key against a pool entry.</summary>
    /// <param name="reference">The reference to read.</param>
    /// <returns>The id to match on.</returns>
    protected abstract string GetReferenceId(object reference);

    /// <summary>Validates a reference against a pool and resolves it.</summary>
    /// <param name="reference">The reference to validate.</param>
    /// <param name="context">The pool entries to validate against.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>A valid result carrying the resolved value when the reference id matches an entry; otherwise an invalid result naming the pool and the id.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public Task<PoolValidationResult> ValidateAsync(
        object reference,
        PoolContext context,
        CancellationToken cancellationToken)
    {
        string referenceId = GetReferenceId(reference);
        PoolEntry? entry = context.Entries.FirstOrDefault(e => e.Id == referenceId);

        if (entry is null)
            return Task.FromResult(PoolValidationResult.Invalid($"'{referenceId}' not found in pool '{PoolName}'"));

        return Task.FromResult(PoolValidationResult.Valid(ResolveValue(reference, entry)));
    }

    /// <summary>Enriches a matched entry into the resolved value.</summary>
    /// <remarks>The base returns the reference unchanged; a pool type overrides this to attach provider bindings.</remarks>
    /// <param name="reference">The validated reference.</param>
    /// <param name="entry">The entry the reference matched.</param>
    /// <returns>The resolved value. Never null.</returns>
    protected virtual object ResolveValue(object reference, PoolEntry entry) => reference;

    /// <summary>Produces the functional identity of a resolved value.</summary>
    /// <remarks>The base reports the reference id; a pool type overrides this to report type-specific properties.</remarks>
    /// <param name="resolvedValue">The value returned by <see cref="ValidateAsync"/>.</param>
    /// <returns>A representation holding the resolved value's id. Never null.</returns>
    public virtual FunctionalRepresentation GetFunctionalRepresentation(object resolvedValue)
    {
        return new FunctionalRepresentation
        {
            Properties = new Dictionary<string, string>
            {
                ["id"] = GetReferenceId(resolvedValue)
            }
        };
    }
}
