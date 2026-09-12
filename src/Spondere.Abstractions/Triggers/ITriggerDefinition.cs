namespace Spondere.Abstractions.Triggers;

public interface ITriggerDefinition
{
    string TriggerId { get; }

    string Kind { get; }
}