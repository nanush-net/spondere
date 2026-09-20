namespace Spondere.Abstractions.Types;

public sealed record PoolValidationResult
{
    public required bool IsValid { get; init; }

    public object? ResolvedValue { get; init; }

    public string? Error { get; init; }

    public static PoolValidationResult Valid(object resolvedValue) =>
        new() { IsValid = true, ResolvedValue = resolvedValue };

    public static PoolValidationResult Invalid(string error) =>
        new() { IsValid = false, Error = error };
}