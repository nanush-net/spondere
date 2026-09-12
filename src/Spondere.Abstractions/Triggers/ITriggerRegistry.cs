using Spondere.Abstractions.Triggers;

namespace Spondere.Abstractions.Triggers;

public interface ITriggerRegistry
{
    void Register(ITriggerDefinition trigger);

    ITriggerDefinition? Find(string triggerId);
}