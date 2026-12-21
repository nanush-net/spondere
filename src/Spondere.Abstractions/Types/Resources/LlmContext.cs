using Spondere.Abstractions.Inference;

namespace Spondere.Abstractions.Types.Resources;

/// <summary>The conversation history for an inference request.</summary>
/// <remarks>
/// A pure context window: it carries runs and items only. The system prompt, tools, and parameters live on
/// <see cref="LlmInferenceRequest"/>, not here. Produced by an extractor node and consumed by a request
/// builder node.
/// </remarks>
public sealed record LlmContext : IGraphType
{
    /// <summary>The runs in the context window.</summary>
    /// <value>Empty when the window holds no run.</value>
    public required IReadOnlyList<LlmContextRun> Runs { get; init; }

    /// <summary>The window's measured token size.</summary>
    /// <value>Set by the extractor on every build; transforms update it by arithmetic. Includes the request overhead carried by the provider report the size anchors to.</value>
    public required int TokenCount { get; init; }

    /// <summary>The portion of <see cref="TokenCount"/> attributable to items no measured report has settled.</summary>
    /// <value>Null until the extractor measures the window. A transform that removes items nulls it; a transform that leaves the measured items intact keeps it.</value>
    public int? EstimatedTokenCount { get; init; }

    /// <summary>The window's image part count.</summary>
    /// <value>Set by the extractor on every build; transforms update it by arithmetic.</value>
    public required int ImageCount { get; init; }

    /// <summary>The type metadata for the context window.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(LlmContext),
            SupportsPool = false,
            SupportsEmbedded = false
        };
}

/// <summary>One turn through the graph, as it appears in the context window.</summary>
/// <remarks>The run carries its identity and the sequence where it started, which supports pruning by turn or by item.</remarks>
public sealed record LlmContextRun
{
    /// <summary>The run's id.</summary>
    /// <value>The run id as a string, or empty when the events carried no run id.</value>
    public required string RunId { get; init; }

    /// <summary>The sequence number where the run starts.</summary>
    /// <value>The sequence of the run's first remaining item; recomputed when trimming removes leading items. Null for a run not built from tape events.</value>
    public required int? StartSeq { get; init; }

    /// <summary>The run's items, ordered by sequence.</summary>
    /// <value>Never empty; a run with no mapped item is dropped.</value>
    public required IReadOnlyList<LlmContextItem> Items { get; init; }
}

/// <summary>One item in the context window.</summary>
/// <remarks>
/// <see cref="Type"/> is a conventional string the extractor and the adapter agree on; the engine stays
/// semantically blind to it. See <see cref="LlmContextItemTypes"/> for the conventional values.
/// </remarks>
public sealed record LlmContextItem
{
    /// <summary>The item's type.</summary>
    /// <value>A conventional type string, for example "user_input" or "assistant_response".</value>
    public required string Type { get; init; }

    /// <summary>The item's position on the stream.</summary>
    /// <value>The tape sequence, or null when the item is not on the tape (for example, a turn appended into the context window by a node).</value>
    public required int? Seq { get; init; }

    /// <summary>The item's content.</summary>
    public required IReadOnlyList<InferenceContentPart> Content { get; init; }

    /// <summary>The innermost loop iteration the item was produced in.</summary>
    /// <value>The iteration when the event came from inside a loop; null otherwise.</value>
    public int? LoopIteration { get; init; }

    /// <summary>The item's type-specific structured fields.</summary>
    /// <value>Null when the item carries none. An open bag: an unknown key passes through.</value>
    public IReadOnlyDictionary<string, object?>? Properties { get; init; }

    /// <summary>The item's measured token cost.</summary>
    /// <value>Set by the extractor on every build; the walk settles it against the provider reports. Subtracted from the window's token count when a transform drops the item or an image part.</value>
    public required int TokenCost { get; init; }
}
