using Spondere.Abstractions.Triggers;

namespace Spondere.Client.Demo;

/// <summary>A trigger a user fires by hand.</summary>
public sealed class ManualTrigger : ITriggerDefinition
{
    /// <summary>The trigger's identity.</summary>
    public string TriggerId => "demo.manual";

    /// <summary>The trigger's kind.</summary>
    public string Kind => "manual";
}
