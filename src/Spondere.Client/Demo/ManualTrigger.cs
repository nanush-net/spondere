using Spondere.Abstractions.Triggers;

namespace Spondere.Client.Demo;

public sealed class ManualTrigger : ITriggerDefinition
{
    public string TriggerId => "demo.manual";

    public string Kind => "manual";
}