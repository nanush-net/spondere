using Spondere.Core.Graphs;

namespace Spondere.Core.Config;

// The graph topology definition (D-GE-031). Carries the validated graph,
// config page layout, and the graph validation hash (D-GE-021). A Store<T>
// managed entity (D-CS-020). The "Graph" entity in the entity model.
//
// The config surface is not stored on the Archetype - it is derived from
// the graph topology + the type registry on the receiving machine via
// ConfigSurfaceExtractor. The Archetype is portable: it carries only
// graph structure and authored UI organization, no machine-local type
// handles (ClrType). The receiving machine must have the required node
// and type DLLs installed; missing types are surfaced as issues, not
// silently pruned.
public sealed record Archetype : ISpondereEntity
{
    public string Id { get; }                        // store-assigned entity ID

    public string? Name { get; }                     // UX/organizational name (D-CS-051)

    public ArchetypeGraph Graph { get; }             // node topology + edges + graph hash

    public ConfigPageLayout Layout { get; }          // authored config page organization

    public string ValidationHash { get; }            // graph validation hash (D-GE-021)

    public Archetype(
        string id,
        string? name,
        ArchetypeGraph graph,
        ConfigPageLayout layout,
        string validationHash)
    {
        Id = id;
        Name = name;
        Graph = graph;
        Layout = layout;
        ValidationHash = validationHash;
    }
}
