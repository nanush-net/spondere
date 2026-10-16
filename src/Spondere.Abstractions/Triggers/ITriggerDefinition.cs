namespace Spondere.Abstractions.Triggers;

/// <summary>A trigger a graph can be started by.</summary>
/// <remarks>
/// The trigger's kind selects the mechanism that fires it; the id identifies the trigger.
/// </remarks>
public interface ITriggerDefinition
{
    /// <summary>The trigger's identity.</summary>
    string TriggerId { get; }

    /// <summary>The trigger's kind.</summary>
    /// <value>The mechanism that fires the trigger.</value>
    string Kind { get; }
}
