namespace Spondere.Client.Gate;

/// <summary>The whole tool call as the gate receives it.</summary>
/// <remarks>
/// The unit of evaluation: one tool call, not a pre-decomposed set of operations. The LLM controls the tool name
/// and argument values; every other field is attached by trusted system code or resolved by the gate itself.
/// Parallel tool calls arrive as separate requests.
/// </remarks>
internal sealed class GateRequest
{
    /// <summary>Creates a gate request.</summary>
    /// <remarks>The request id is minted at submission, so the hold, its resolution, and the emitted events correlate on one value.</remarks>
    /// <param name="toolName">Name of the tool called, verbatim.</param>
    /// <param name="arguments">Argument values, verbatim.</param>
    /// <param name="context">Stream, run, node, and loop context attached by the tool execution node.</param>
    internal GateRequest(string toolName, IReadOnlyDictionary<string, object?> arguments, GateCallContext context)
    {
        RequestId = Guid.CreateVersion7();
        ToolName = toolName;
        Arguments = arguments;
        Context = context;
    }

    /// <summary>Id minted at submission; correlates the hold, the resolution, and the events.</summary>
    internal Guid RequestId { get; }

    /// <summary>Name of the tool called, verbatim.</summary>
    internal string ToolName { get; }

    /// <summary>Argument value for each declared parameters</summary>
    internal IReadOnlyDictionary<string, object?> Arguments { get; }

    /// <summary>Stream, run, node, and loop context attached by the node.</summary>
    internal GateCallContext Context { get; }
}
