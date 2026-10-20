using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>A per-user record that references an instance.</summary>
/// <remarks>
/// Several users can share one instance, and each decides independently whether to promote it. The
/// promoted list is per-user and per-device. Promotion is a separate per-user layer, not part of
/// duplication.
/// The record carries no display metadata: the instance's own name is the single human-readable label,
/// shared across every surface.
/// </remarks>
public sealed record Promoted : ISpondereEntity
{
    /// <summary>The store-assigned entity id.</summary>
    public string Id { get; }

    /// <summary>The id of the user who promoted the instance.</summary>
    public string UserId { get; }

    /// <summary>The id of the referenced instance.</summary>
    public string InstanceRef { get; }

    /// <summary>Creates a promotion record.</summary>
    /// <param name="id">Store-assigned entity id.</param>
    /// <param name="userId">Id of the user who promoted the instance.</param>
    /// <param name="instanceRef">Id of the referenced instance.</param>
    public Promoted(
        string id,
        string userId,
        string instanceRef)
    {
        Id = id;
        UserId = userId;
        InstanceRef = instanceRef;
    }
}
