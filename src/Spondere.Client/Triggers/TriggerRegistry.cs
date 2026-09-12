using Spondere.Abstractions.Triggers;

namespace Spondere.Client.Triggers;

public sealed class TriggerRegistry : ITriggerRegistry
{
    private readonly Dictionary<string, ITriggerDefinition> _triggers = [];

    public void Register(ITriggerDefinition trigger)
    {
        _triggers.Add(trigger.TriggerId, trigger);
    }

    public ITriggerDefinition? Find(string triggerId)
    {
        _triggers.TryGetValue(triggerId, out ITriggerDefinition? trigger);
        return trigger;
    }
}