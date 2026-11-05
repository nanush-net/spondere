namespace Spondere.Client.Gate;

/// <summary>The resource type names the gate routes to its evaluators.</summary>
/// <remarks>
/// One source for the names a tool mapping's resource field can carry: a name without a registered evaluator
/// denies the call loudly. New resource types land alongside the evaluator that governs them.
/// </remarks>
internal static class GateResourceTypes
{
    /// <summary>The tool invocation itself: every call touches it, so its evaluator runs on every request.</summary>
    public const string Tool = "Tool";

    /// <summary>A filesystem path a tool parameter names, whether a single path or a scope root.</summary>
    public const string Path = "Path";

    /// <summary>Every resource type name the gate routes by.</summary>
    /// <value>Built from the constants above, so the names have one source. Never null.</value>
    public static IReadOnlySet<string> Names { get; } = new HashSet<string>
    {
        Tool,
        Path,
    };
}
