namespace Spondere.Abstractions.Types;

/// <summary>Validates a pooled value against its pool.</summary>
/// <remarks>Only a pool type implements a validator; a free-form type reports a null validator.</remarks>
public interface ITypeValidator
{
    /// <summary>The pool the validator validates against.</summary>
    string PoolName { get; }

    /// <summary>Validates a reference against a pool and resolves it.</summary>
    /// <param name="reference">The reference to validate.</param>
    /// <param name="context">The pool entries to validate against.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>A valid result carrying the resolved value, or an invalid result carrying an error. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<PoolValidationResult> ValidateAsync(
        object reference,
        PoolContext context,
        CancellationToken cancellationToken);

    /// <summary>Produces the functional identity of a resolved value.</summary>
    /// <param name="resolvedValue">The value returned by <see cref="ValidateAsync"/>.</param>
    /// <returns>The value's functional properties. Never null.</returns>
    FunctionalRepresentation GetFunctionalRepresentation(object resolvedValue);
}
