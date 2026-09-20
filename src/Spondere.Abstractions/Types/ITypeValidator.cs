using System.Threading;
using System.Threading.Tasks;

namespace Spondere.Abstractions.Types;

// D-GE-057: pool validation behavior. Only pool types implement one.
// Free-form types return null validator on their ITypeProvider.
public interface ITypeValidator
{
    string PoolName { get; }

    Task<PoolValidationResult> ValidateAsync(
        object reference,
        PoolContext context,
        CancellationToken cancellationToken);

    FunctionalRepresentation GetFunctionalRepresentation(object resolvedValue);
}