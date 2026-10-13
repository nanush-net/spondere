using System.Threading;
using System.Threading.Tasks;

namespace Spondere.Abstractions.Types;

// D-CS-042: abstract base. Generic membership check against pool entries.
// Pool types extend this, override GetReferenceId (~3 lines).
// Free-form types return null validator on ITypeProvider - zero validation code.
public abstract class PoolValidator : ITypeValidator
{
    public abstract string PoolName { get; }

    protected abstract string GetReferenceId(object reference);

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

    // Enriches the matched entry into the resolved value. Default returns the
    // reference unchanged; pool types override to attach provider bindings.
    protected virtual object ResolveValue(object reference, PoolEntry entry) => reference;

    // Default functional identity is the reference ID; override for
    // type-specific properties (model_id, pool, capabilities).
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