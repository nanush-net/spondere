namespace Spondere.Abstractions.Events;

/// <summary>The payload field names Spondere's built-in nodes and projection definitions share.</summary>
/// <remarks>
/// Semantic events carry a data payload whose field names are agreed between the emitter (a node) and the
/// consumer (a projection reducer rule or an extractor's <c>MapItem</c>). This class collects those names so
/// both sides share one source, preventing drift between emit and consume.
/// Sibling to <see cref="SemanticEventTypes"/>: event type names identify the event; data field names identify
/// the fields inside the event's payload.
/// </remarks>
public static class EventDataFields
{
    /// <summary>The content reference field on a content-bearing event's payload.</summary>
    public const string ContentRef = "content_ref";

    /// <summary>The trigger key field on a trigger event's payload.</summary>
    /// <remarks>
    /// Carries the semantic key from the control that activated the trigger (see
    /// <see cref="Spondere.Abstractions.Projections.ProjectionControlDescriptor.TriggerKey"/>).
    /// Absent when the trigger was not activated by a control.
    /// </remarks>
    public const string TriggerKey = "trigger_key";
}