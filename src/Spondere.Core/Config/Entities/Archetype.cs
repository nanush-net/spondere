using Spondere.Core.Graphs;

namespace Spondere.Core.Config;

/// <summary>The topology definition of a graph.</summary>
/// <remarks>
/// An archetype carries the graph's nodes and edges, its config page layout, and its validation hash. It is
/// the graph definition in the entity model, and instances reference it.
/// An archetype is portable: it carries graph structure and authored UI organization only, no
/// machine-local type handles. The receiving machine must have the required node and type assemblies
/// installed, and a missing type surfaces as an issue rather than being pruned silently.
/// The config surface is not stored here; it is derived from the topology and the type registry on the
/// receiving machine.
/// </remarks>
public sealed record Archetype : ISpondereEntity
{
    /// <summary>The store-assigned entity id.</summary>
    public string Id { get; }

    /// <summary>The archetype's name.</summary>
    /// <value>Null when no name was set. Used for display and organization.</value>
    public string? Name { get; }

    /// <summary>The graph's topology.</summary>
    public ArchetypeGraph Graph { get; }

    /// <summary>The authored organization of the config page.</summary>
    public ConfigPageLayout Layout { get; }

    /// <summary>The graph's trigger bindings.</summary>
    /// <value>Null when the archetype binds no projection input control to a trigger node.</value>
    public TriggerBindings? TriggerBindings { get; }

    /// <summary>The graph's validation hash.</summary>
    public string ValidationHash { get; }

    /// <summary>Creates an archetype.</summary>
    /// <param name="id">Store-assigned entity id.</param>
    /// <param name="name">Archetype name, or null.</param>
    /// <param name="graph">Graph topology.</param>
    /// <param name="layout">Authored config page organization.</param>
    /// <param name="validationHash">Graph validation hash.</param>
    /// <param name="triggerBindings">Trigger bindings, or null when the archetype binds none.</param>
    public Archetype(
        string id,
        string? name,
        ArchetypeGraph graph,
        ConfigPageLayout layout,
        string validationHash,
        TriggerBindings? triggerBindings = null)
    {
        Id = id;
        Name = name;
        Graph = graph;
        Layout = layout;
        ValidationHash = validationHash;
        TriggerBindings = triggerBindings;
    }
}

/// <summary>The archetype's structural bindings from projection input controls to trigger nodes.</summary>
/// <remarks>
/// A binding is an authoring choice about the graph's structure, so it lives beside the config page layout
/// rather than on the graph or in an instance profile. It carries ids only, so it stays portable.
/// </remarks>
public sealed record TriggerBindings
{
    /// <summary>The trigger node bound to each projection input control.</summary>
    /// <value>Keyed by the projection input control's id, holding the bound trigger node's id. Empty when nothing is bound.</value>
    public IReadOnlyDictionary<string, string> ByControlId { get; }

    /// <summary>Creates a set of trigger bindings.</summary>
    /// <param name="byControlId">Trigger node ids keyed by projection input control id.</param>
    public TriggerBindings(IReadOnlyDictionary<string, string> byControlId)
    {
        ByControlId = byControlId;
    }
}
