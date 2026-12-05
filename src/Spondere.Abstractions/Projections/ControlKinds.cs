namespace Spondere.Abstractions.Projections;

/// <summary>The control kind names the built-in vocabulary defines.</summary>
/// <remarks>
/// The kind set is open: a name outside this vocabulary maps to a runtime module the browser loads, so a user
/// defines a new kind without changing this assembly.
/// A projection declares the kind its control is rendered as, and a stream's viewport resolves the effective kind
/// from the trigger node the archetype binds the control to.
/// </remarks>
public static class ControlKinds
{
    /// <summary>The text control: one text box that produces a string payload.</summary>
    /// <value>Always "text-input".</value>
    public const string TextInput = "text-input";

    /// <summary>The compound control: one text box with an attachment button.</summary>
    /// <value>Always "multimodal-input".</value>
    public const string MultimodalInput = "multimodal-input";
}
