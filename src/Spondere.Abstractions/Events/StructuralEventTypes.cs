namespace Spondere.Abstractions.Events;

public static class StructuralEventTypes
{
    public const string StreamCreated = "Spondere.StreamCreated";

    public const string RunStarted = "Spondere.RunStarted";

    public const string NodeStarted = "Spondere.NodeStarted";

    public const string NodeCompleted = "Spondere.NodeCompleted";

    public const string NodeAborted = "Spondere.NodeAborted";

    public const string RunAborted = "Spondere.RunAborted";

    public const string RunCompleted = "Spondere.RunCompleted";

    public const string ConfigChanged = "Spondere.ConfigChanged";
}
