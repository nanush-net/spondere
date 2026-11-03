namespace Spondere.Client.Services.KnowledgeBase;

/// <summary>The outcome of a knowledge base slot operation.</summary>
/// <remarks>
/// A refusal carries its reason in words, because every surface that reads the result displays the reason rather
/// than acting on its kind. One bool plus an optional message, the shape the pool validation result uses.
/// </remarks>
public sealed record KnowledgeBaseBindResult
{
    /// <summary>Whether the operation took effect.</summary>
    public bool Succeeded { get; }

    /// <summary>What went wrong, for display.</summary>
    /// <value>Set on a refusal; null on success.</value>
    public string? Message { get; }

    private KnowledgeBaseBindResult(bool succeeded, string? message)
    {
        Succeeded = succeeded;
        Message = message;
    }

    /// <summary>An operation that took effect.</summary>
    /// <returns>The result. Never null.</returns>
    public static KnowledgeBaseBindResult Applied() => new(succeeded: true, message: null);

    /// <summary>An operation that did not take effect.</summary>
    /// <param name="message">What went wrong and what to do about it.</param>
    /// <returns>The result. Never null.</returns>
    public static KnowledgeBaseBindResult Refused(string message) => new(succeeded: false, message);
}
