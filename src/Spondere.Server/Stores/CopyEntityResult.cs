using Spondere.Core.Config;

namespace Spondere.Server.Stores;

/// <summary>The outcome of copying a shared entity into the caller's private store.</summary>
public abstract record CopyEntityResult
{
    /// <summary>The entity was copied. The copy lives in the caller's private store with a fresh id.</summary>
    /// <param name="Entity">The private copy. Never null.</param>
    public sealed record Copied(ISpondereEntity Entity) : CopyEntityResult;

    /// <summary>No shared entity holds the requested id.</summary>
    public sealed record NotFound : CopyEntityResult;
}
