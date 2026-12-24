namespace Spondere.Server.Stores;

/// <summary>The caller may not modify or archive the shared entity.</summary>
/// <remarks>
/// Raised when a write targets an entity that lives in the shared store and the caller is neither the entity's
/// owner nor an admin. The endpoint layer maps this to a refusal response.
/// </remarks>
internal sealed class SharedEntityForbiddenException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What the caller attempted and why it was refused.</param>
    internal SharedEntityForbiddenException(string message)
        : base(message)
    {
    }
}
