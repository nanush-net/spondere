using Spondere.Core.Entities;

namespace Spondere.Server.Stores;

/// <summary>The outcome of publishing a bundle of related entities as one unit.</summary>
/// <remarks>
/// A bundle is an archetype and the instances that reference it, shared together so no shared instance is left
/// pointing at a private archetype. Publishing validates everything before anything moves; if a move fails partway
/// through, everything that moved is moved back.
/// </remarks>
public abstract record PublishBundleResult
{
    /// <summary>Everything in the bundle was published.</summary>
    /// <param name="Archetype">The published archetype, with its owner stamped.</param>
    /// <param name="Instances">The published instances, with their owners stamped.</param>
    public sealed record Published(Archetype Archetype, IReadOnlyList<Instance> Instances) : PublishBundleResult;

    /// <summary>Validation failed before anything moved. Nothing was published.</summary>
    /// <param name="Reason">What failed and why, in terms the person who acted can act on.</param>
    public sealed record Refused(string Reason) : PublishBundleResult;

    /// <summary>The publish failed partway and everything that had moved was moved back as if nothing was published.</summary>
    /// <param name="Reason">What failed and what was done about it.</param>
    public sealed record RolledBack(string Reason) : PublishBundleResult;

    /// <summary>The publish failed partway and rolling back did not complete. Some entities are still shared.</summary>
    /// <param name="Reason">What failed, and which entities may still be shared.</param>
    public sealed record RollbackFailed(string Reason) : PublishBundleResult;
}
