using Spondere.Abstractions.Triggers;

namespace Spondere.Client.Triggers;

/// <summary>Holds the triggers available to graphs.</summary>
public sealed class TriggerRegistry : ITriggerRegistry
{
    private readonly Dictionary<string, ITriggerDefinition> _triggers = [];

    /// <summary>Registers a trigger.</summary>
    /// <param name="trigger">The trigger to register.</param>
    /// <exception cref="ArgumentException">A trigger is already registered under the id.</exception>
    public void Register(ITriggerDefinition trigger)
    {
        _triggers.Add(trigger.TriggerId, trigger);
    }

    /// <summary>Finds a registered trigger.</summary>
    /// <param name="triggerId">The trigger's identity.</param>
    /// <returns>The trigger, or null when the id is not registered.</returns>
    public ITriggerDefinition? Find(string triggerId)
    {
        _triggers.TryGetValue(triggerId, out ITriggerDefinition? trigger);
        return trigger;
    }
}
