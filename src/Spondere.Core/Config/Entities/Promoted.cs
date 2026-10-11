namespace Spondere.Core.Config;

// A per-user Store<T> entity referencing an Instance (D-CS-012/D-CS-022).
// Multiple users can share one Instance; each decides independently
// whether to promote it. The sidebar is client-side, per-user,
// per-device (D-CS-025). Promotion is a separate per-user layer, not
// part of duplication.
//
// Carries no display metadata: the instance's own Name (D-CS-051) is the
// single human-readable label, shared across every surface. The former
// per-user PromotedDisplay (D-CS-021) was dropped - two name sources for one
// instance diverged, and the shared name is what the UI shows everywhere.
public sealed record Promoted : ISpondereEntity
{
    public string Id { get; }                        // store-assigned entity ID

    public string UserId { get; }                    // who promoted

    public string InstanceRef { get; }               // reference to the Instance entity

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
