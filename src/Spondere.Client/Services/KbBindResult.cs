namespace Spondere.Client.Services;

/// <summary>The outcome of a knowledge base bind or unbind.</summary>
/// <remarks>
/// A refusal carries its reason in words, because every surface that reads the result displays the reason rather
/// than acting on its kind. One bool plus an optional message, the shape the pool validation result uses.
/// </remarks>
public sealed record KbBindResult
{
    /// <summary>Whether the operation took effect.</summary>
    public bool Succeeded { get; }

    /// <summary>What went wrong, for display.</summary>
    /// <value>Set on a refusal; null on success.</value>
    public string? Message { get; }

    private KbBindResult(bool succeeded, string? message)
    {
        Succeeded = succeeded;
        Message = message;
    }

    /// <summary>A bind or unbind that took effect.</summary>
    /// <returns>The result. Never null.</returns>
    public static KbBindResult Applied() => new(succeeded: true, message: null);

    /// <summary>A bind or unbind that did not take effect.</summary>
    /// <param name="message">What went wrong and what to do about it.</param>
    /// <returns>The result. Never null.</returns>
    public static KbBindResult Refused(string message) => new(succeeded: false, message);
}
