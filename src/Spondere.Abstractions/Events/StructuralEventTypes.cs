namespace Spondere.Abstractions.Events;

/// <summary>The event type names the engine emits to report graph structure.</summary>
/// <remarks>
/// Structural events are engine-emitted and describe the run's lifecycle. They are distinct from the
/// semantic events a node emits of its own choice. Both sets live on the plugin boundary so a node can
/// name any event it may encounter on the stream.
/// </remarks>
public static class StructuralEventTypes
{
    /// <summary>Emitted when an event stream is created.</summary>
    public const string StreamCreated = "Spondere.StreamCreated";

    /// <summary>Emitted when a run starts.</summary>
    public const string RunStarted = "Spondere.RunStarted";

    /// <summary>Emitted when a node starts.</summary>
    public const string NodeStarted = "Spondere.NodeStarted";

    /// <summary>Emitted when a node reaches a result, whether the result is a completion or a failure.</summary>
    public const string NodeCompleted = "Spondere.NodeCompleted";

    /// <summary>Emitted when a node is cancelled before it reaches a result.</summary>
    public const string NodeAborted = "Spondere.NodeAborted";

    /// <summary>Emitted when a run is stopped. Carries the stop reason.</summary>
    public const string RunAborted = "Spondere.RunAborted";

    /// <summary>Emitted when a run completes.</summary>
    public const string RunCompleted = "Spondere.RunCompleted";

    /// <summary>Emitted when stream config changes.</summary>
    public const string ConfigChanged = "Spondere.ConfigChanged";

    /// <summary>Emitted when a stream's tool policy changes.</summary>
    public const string ToolPolicyChanged = "Spondere.ToolPolicyChanged";

    /// <summary>Every structural type name.</summary>
    /// <value>Built from the constants above, so the names have one source. Never null.</value>
    public static IReadOnlySet<string> Names { get; } = new HashSet<string>
    {
        StreamCreated,
        RunStarted,
        NodeStarted,
        NodeCompleted,
        NodeAborted,
        RunAborted,
        RunCompleted,
        ConfigChanged,
        ToolPolicyChanged,
    };

    /// <summary>Reports whether an event type name is one the engine emits.</summary>
    /// <remarks>
    /// Both event families are namespaced <c>Spondere.*</c>, so the name alone does not say who emits it. A
    /// reader that distinguishes them asks here rather than keeping its own copy of the names.
    /// </remarks>
    /// <param name="type">The event type name to test.</param>
    /// <returns>True when the name is a structural type; false otherwise.</returns>
    public static bool IsStructural(string type) => Names.Contains(type);
}
