namespace Spondere.Abstractions.Triggers;

/// <summary>The trigger keys built-in controls and callers stamp on trigger events.</summary>
/// <remarks>
/// A trigger key names what fired the trigger. Consumers match on the key to decide how the event reads,
/// not on the control or caller that carried it.
/// </remarks>
public static class TriggerKeys
{
    /// <summary>The chat projection's message input control.</summary>
    public const string MessageInput = "message-input";

    /// <summary>A message from another agent instance, stamped by the orchestrator's dispatch and reply path.</summary>
    public const string InstanceMessage = "instance-message";
}
