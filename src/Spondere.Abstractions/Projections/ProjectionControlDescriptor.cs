namespace Spondere.Abstractions.Projections;

/// <summary>One control a projection declares: its identity and the payload type it produces.</summary>
/// <remarks>
/// Plugin-facing declaration data. The definition declares what controls exist; the browser resolves
/// <see cref="Kind"/> to a component and renders it. The control kind is an open set: a kind outside the built-in
/// vocabulary maps to a runtime module the browser loads, so a user creates a new kind without changing this
/// assembly.
/// The descriptor is the referent for a control trigger binding's control id, and <see cref="PayloadTypeName"/> is
/// what the binding's payload compatibility check compares against the bound trigger node's output port type name.
/// The descriptor declares the control. A stream's viewport resolves the effective kind from the trigger node its
/// archetype binds the control to, so a control bound to a trigger that accepts attachments renders as the
/// compound control.
/// </remarks>
public sealed record ProjectionControlDescriptor
{
    /// <summary>The control's identifier, unique across the projections an archetype declares.</summary>
    /// <value>Matched by a control trigger binding's control id. Never null.</value>
    public required string Id { get; init; }

    /// <summary>The control kind the browser resolves to a rendering component.</summary>
    /// <value>An open-set name. The built-in text control is <c>text-input</c>; the compound control, a text box with an attachment button, is <c>multimodal-input</c>. Never null.</value>
    public required string Kind { get; init; }

    /// <summary>The wire type name of the payload the control produces.</summary>
    /// <value>A graph type's name, as an output port carries it. Never null.</value>
    public required string PayloadTypeName { get; init; }

    /// <summary>The semantic key this control's trigger events carry.</summary>
    /// <value>
    /// When set, the engine passes this key to the trigger node via <see cref="Spondere.Abstractions.Nodes.INodeContext.TriggerKey"/>,
    /// and the trigger node includes it in the <c>TriggerInputReceived</c> event payload. When null, the
    /// control's <see cref="Id"/> is used as the key.
    /// </value>
    public string? TriggerKey { get; init; }
}
