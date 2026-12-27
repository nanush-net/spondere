using Spondere.Core.Config;
using Spondere.Core.Graphs;

namespace Spondere.Core.Entities;

/// <summary>The topology definition of a graph.</summary>
/// <remarks>
/// An archetype carries the graph's nodes and edges, its config page layout, the projections it uses, and its
/// validation hash. It is the graph definition in the entity model, and instances reference it.
/// An archetype is portable: it carries graph structure and authored UI organization only, no
/// machine-local type handles. The receiving machine must have the required node and assembly types
/// installed, and a missing type surfaces as an issue rather than being pruned silently.
/// The config surface is not stored here; it is derived from the topology and the type registry on the
/// receiving machine.
/// </remarks>
public sealed record Archetype : IOwnedEntity
{
    /// <summary>The store-assigned entity id. An empty id at creation is replaced with a minted one.</summary>
    public string Id { get; }

    /// <summary>The archetype's name.</summary>
    /// <value>Null when no name was set. Used for display and organization.</value>
    public string? Name { get; }

    /// <summary>The graph's topology.</summary>
    public ArchetypeGraph Graph { get; }

    /// <summary>The authored organization of the config page.</summary>
    public ConfigPageLayout Layout { get; }

    /// <summary>The projections the archetype uses, by projection id.</summary>
    /// <value>
    /// Null or empty when the archetype declares no projection. The stream viewport then renders its live canvas
    /// and stream config only. No projection is assumed: an archetype that wants one declares it.
    /// </value>
    public IReadOnlyList<string>? Projections { get; }

    /// <summary>The bindings from projection input controls to trigger nodes.</summary>
    /// <value>Null when the archetype binds no projection input control to a trigger node.</value>
    public ControlTriggerBindings? ControlTriggerBindings { get; }

    /// <summary>The id of the trigger node the dispatcher invokes for the graph's entry payloads.</summary>
    /// <value>Null when the archetype declares no entry node. One node serves both dispatch and reply.</value>
    public string? EntryNodeId { get; }

    /// <summary>Author-placed notes on the canvas. Not part of the graph; validation and the engine ignore them.</summary>
    /// <value>Null when the archetype carries no notes.</value>
    public IReadOnlyList<ArchetypeNote>? Notes { get; }

    /// <summary>The graph's validation hash.</summary>
    public string ValidationHash { get; }

    /// <summary>The id of the user who published the archetype, or null when the archetype is private.</summary>
    /// <value>Null for a private archetype. Never null on an archetype in the shared store.</value>
    public string? OwnerId { get; }

    /// <summary>Creates an archetype.</summary>
    /// <param name="id">Store-assigned entity id.</param>
    /// <param name="name">Archetype name, or null.</param>
    /// <param name="graph">Graph topology.</param>
    /// <param name="layout">Authored config page organization.</param>
    /// <param name="validationHash">Graph validation hash.</param>
    /// <param name="projections">Projection ids the archetype uses, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="entryNodeId">The entry node's trigger node id, or null when the archetype declares none.</param>
    /// <param name="notes">Author-placed canvas notes, or null when the archetype carries none.</param>
    /// <param name="ownerId">The id of the user who published the archetype, or null for a private archetype.</param>
    public Archetype(
        string id,
        string? name,
        ArchetypeGraph graph,
        ConfigPageLayout layout,
        string validationHash,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        string? entryNodeId = null,
        IReadOnlyList<ArchetypeNote>? notes = null,
        string? ownerId = null)
    {
        Id = id;
        Name = name;
        Graph = graph;
        Layout = layout;
        ValidationHash = validationHash;
        Projections = projections;
        ControlTriggerBindings = controlTriggerBindings;
        EntryNodeId = entryNodeId;
        Notes = notes;
        OwnerId = ownerId;
    }

    /// <summary>Creates a copy with the owner id replaced.</summary>
    /// <param name="ownerId">The owner id to stamp, or null to clear it.</param>
    /// <returns>The copy. Never null.</returns>
    public IOwnedEntity WithOwnerId(string? ownerId)
        => new Archetype(Id, Name, Graph, Layout, ValidationHash, Projections, ControlTriggerBindings, EntryNodeId, Notes, ownerId);
}

/// <summary>The archetype's structural bindings from projection input controls to trigger nodes.</summary>
/// <remarks>
/// A binding is an authoring choice about the graph's structure, so it lives beside the config page layout
/// rather than on the graph or in an instance profile. It carries ids only, so it stays portable.
/// The bindings enter the graph's validation hash: adding a binding, retargeting one, or dropping one changes what
/// the graph means, so a stored archetype whose bindings changed is revalidated instead of running against a
/// structure validation never saw.
/// </remarks>
public sealed record ControlTriggerBindings
{
    /// <summary>The bindings, one per bound control.</summary>
    /// <value>Empty when nothing is bound. Never null.</value>
    public IReadOnlyList<ControlTriggerBinding> Bindings { get; }

    /// <summary>Creates a set of control trigger bindings.</summary>
    /// <param name="bindings">The bindings, one per bound control.</param>
    public ControlTriggerBindings(IReadOnlyList<ControlTriggerBinding> bindings)
    {
        Bindings = bindings;
    }
}

/// <summary>One projection input control bound to the trigger node that fires on it.</summary>
/// <remarks>
/// The control id refers to a projection control descriptor on a projection the archetype declares. The trigger
/// node id refers to a node in the archetype's graph. A node is bound at most once per projection, and may be
/// bound by several projections.
/// </remarks>
public sealed record ControlTriggerBinding
{
    /// <summary>The id of the projection input control the binding fires from.</summary>
    public string ControlId { get; }

    /// <summary>The id of the trigger node the binding fires.</summary>
    public string TriggerNodeId { get; }

    /// <summary>Creates a control trigger binding.</summary>
    /// <param name="controlId">Id of the projection input control.</param>
    /// <param name="triggerNodeId">Id of the trigger node the control fires.</param>
    public ControlTriggerBinding(string controlId, string triggerNodeId)
    {
        ControlId = controlId;
        TriggerNodeId = triggerNodeId;
    }
}
