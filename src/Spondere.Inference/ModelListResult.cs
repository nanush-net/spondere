namespace Spondere.Inference;

/// <summary>The outcome of a probe of a provider's model list endpoint.</summary>
/// <remarks>
/// A probe result, not an exception: a provider that is down, rejects its credential, or lacks a list
/// endpoint is an expected state of the world, so the caller branches on the outcome rather than catching.
/// The list is empty unless the outcome is <see cref="ModelListOutcome.Ok"/>. The reason, when present, is a
/// human-readable line safe to show to the user; it never carries the credential.
/// </remarks>
public sealed record ModelListResult
{
    /// <summary>The outcome of the probe.</summary>
    public required ModelListOutcome Outcome { get; init; }

    /// <summary>The provider-reported model ids. Empty unless <see cref="Outcome"/> is <see cref="ModelListOutcome.Ok"/>.</summary>
    public IReadOnlyList<string> Models { get; init; } = [];

    /// <summary>Why the probe failed, when it did. Null on success.</summary>
    public string? Reason { get; init; }

    /// <summary>A successful probe carrying the model ids it found.</summary>
    public static ModelListResult Found(IReadOnlyList<string> models)
        => new() { Outcome = ModelListOutcome.Ok, Models = models };

    /// <summary>A probe that failed, carrying a user-readable reason.</summary>
    public static ModelListResult Failed(ModelListOutcome outcome, string reason)
        => new() { Outcome = outcome, Reason = reason };
}
