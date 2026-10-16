namespace Spondere.Abstractions.Triggers;

/// <summary>Holds the triggers available to graphs.</summary>
public interface ITriggerRegistry
{
    /// <summary>Registers a trigger.</summary>
    /// <param name="trigger">The trigger to register.</param>
    void Register(ITriggerDefinition trigger);

    /// <summary>Finds a registered trigger.</summary>
    /// <param name="triggerId">The trigger's identity.</param>
    /// <returns>The trigger, or null when the id is not registered.</returns>
    ITriggerDefinition? Find(string triggerId);
}
