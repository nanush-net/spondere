using Spondere.Core.Config;

namespace Spondere.Server.Stores;

/// <summary>The outcome of publishing an entity to the shared store.</summary>
public abstract record PublishResult
{
    /// <summary>The entity was published and now lives in the shared store.</summary>
    /// <param name="Entity">The published entity, with its owner stamped. Never null.</param>
    public sealed record Published(ISpondereEntity Entity) : PublishResult;

    /// <summary>The publish was refused because the profile references client-scope pool entries.</summary>
    /// <param name="OffendingKeys">The profile keys whose values reference client-scope pool entries. One per offending key, in profile order.</param>
    public sealed record RefusedLocalPoolRefs(IReadOnlyList<string> OffendingKeys) : PublishResult;

    /// <summary>No private entity holds the requested id.</summary>
    public sealed record NotFound : PublishResult;

    /// <summary>The private entity carries an owner id that names a different user.</summary>
    public sealed record NotOwner : PublishResult;

    /// <summary>The publish failed mid-commit. Carries a message for the person who acted.</summary>
    /// <param name="Reason">What failed, whether everything was rolled back, and what to do next.</param>
    public sealed record Failed(string Reason) : PublishResult;
}
