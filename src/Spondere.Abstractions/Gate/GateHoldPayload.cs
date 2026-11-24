namespace Spondere.Abstractions.Gate;

/// <summary>The details of a held request, ready for the UI to render without further parsing.</summary>
/// <param name="RequestId">Id that correlates the hold, the resolution, and the events.</param>
/// <param name="StreamId">Id of the stream the held call belongs to.</param>
/// <param name="HoldType">The kind of hold, which determines which controls the UI shows.</param>
/// <param name="ToolDisplayName">Humanized tool name for the modal title.</param>
/// <param name="Reason">The evaluator's prepared message explaining why the call is held.</param>
/// <param name="TriggerAction">Humanized action that triggered the hold ("Read", "Write"), or null.</param>
/// <param name="TriggerResource">Resource type that triggered the hold ("Path"), or null.</param>
/// <param name="Arguments">Every argument the agent sent, with humanized labels and the trigger marked.</param>
public sealed record GateHoldPayload(
    Guid RequestId,
    string StreamId,
    GateHoldType HoldType,
    string ToolDisplayName,
    string? Reason,
    string? TriggerAction,
    string? TriggerResource,
    IReadOnlyList<GateHoldArgument> Arguments);

/// <summary>One argument in a hold payload, ready for the UI to render.</summary>
/// <param name="Label">Humanized parameter name ("Start Line", "Path").</param>
/// <param name="Value">The argument value as a string.</param>
/// <param name="IsTrigger">True when this parameter carries the resource and action that triggered the hold.</param>
public sealed record GateHoldArgument(
    string Label,
    string Value,
    bool IsTrigger);
