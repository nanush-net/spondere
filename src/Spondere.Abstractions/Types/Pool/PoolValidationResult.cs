namespace Spondere.Abstractions.Types;

/// <summary>The outcome of validating one pooled value.</summary>
public sealed record PoolValidationResult
{
    /// <summary>Whether the reference resolved.</summary>
    public required bool IsValid { get; init; }

    /// <summary>The resolved value.</summary>
    /// <value>Set on a valid result; null on an invalid result.</value>
    public object? ResolvedValue { get; init; }

    /// <summary>The validation error.</summary>
    /// <value>Set on an invalid result; null on a valid result.</value>
    public string? Error { get; init; }

    /// <summary>Creates a valid result.</summary>
    /// <param name="resolvedValue">The value the reference resolved to.</param>
    /// <returns>A valid result carrying the resolved value. Never null.</returns>
    public static PoolValidationResult Valid(object resolvedValue) =>
        new() { IsValid = true, ResolvedValue = resolvedValue };

    /// <summary>Creates an invalid result.</summary>
    /// <param name="error">The validation error.</param>
    /// <returns>An invalid result carrying the error. Never null.</returns>
    public static PoolValidationResult Invalid(string error) =>
        new() { IsValid = false, Error = error };
}
