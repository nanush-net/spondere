namespace Spondere.Core.Config;

// A per-user Store<T> entity referencing an Instance (D-CS-012/D-CS-022).
// Multiple users can share one Instance; each decides independently
// whether to promote it. The sidebar is client-side, per-user,
// per-device (D-CS-025). Promotion is a separate per-user layer, not
// part of duplication.
public sealed record Promoted : ISpondereEntity
{
    public string Id { get; }                        // store-assigned entity ID

    public string UserId { get; }                    // who promoted

    public string InstanceRef { get; }               // reference to the Instance entity

    public PromotedDisplay Display { get; }          // personal display metadata

    public Promoted(
        string id,
        string userId,
        string instanceRef,
        PromotedDisplay display)
    {
        Id = id;
        UserId = userId;
        InstanceRef = instanceRef;
        Display = display;
    }
}
