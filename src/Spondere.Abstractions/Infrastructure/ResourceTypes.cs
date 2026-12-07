namespace Spondere.Abstractions.Infrastructure;

/// <summary>The resource type names a tool declaration's resource field can carry.</summary>
/// <remarks>
/// One source for the names: a name without a registered evaluator denies the call and names the resource type.
/// New resource types land alongside the evaluator that governs them.
/// </remarks>
public static class ResourceTypes
{
    /// <summary>The tool invocation itself: every call touches it, so its evaluator runs on every request.</summary>
    public const string Tool = "Tool";

    /// <summary>A filesystem path a tool parameter names, whether a single path or a scope root.</summary>
    public const string Path = "Path";

    /// <summary>An instance or one of its streams that a dispatch targets.</summary>
    public const string Instance = "Instance";

    /// <summary>Every resource type name a declaration can carry.</summary>
    /// <value>Built from the constants above, so the names have one source. Never null.</value>
    public static IReadOnlySet<string> Names { get; } = new HashSet<string>
    {
        Tool,
        Path,
        Instance,
    };
}
