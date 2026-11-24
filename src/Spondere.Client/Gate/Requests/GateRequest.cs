using Spondere.Abstractions.Tools;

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
    /// <param name="toolDisplayName">Humanized tool name for the UI, from the tool descriptor.</param>
    /// <param name="arguments">Argument values, verbatim.</param>
    /// <param name="streamId">The ID of the stream the call belongs to</param>
    /// <param name="runId">The ID of the run the call belongs to</param>
    /// <param name="declarations">The tool's declared parameters, or null when the catalog does not know the tool.</param>
    internal GateRequest(
        string toolName,
        string toolDisplayName,
        IReadOnlyDictionary<string, object> arguments,
        string streamId,
        string runId,
        IReadOnlyList<ToolParameterDeclaration>? declarations)
    {
        RequestId = Guid.CreateVersion7();
        ToolName = toolName;
        ToolDisplayName = toolDisplayName;
        Arguments = arguments;
        StreamId = streamId;
        RunId = runId;
        Declarations = declarations;
    }

    /// <summary>Id minted at submission; correlates the hold, the resolution, and the events.</summary>
    internal Guid RequestId { get; }

    /// <summary>Name of the tool called, verbatim.</summary>
    internal string ToolName { get; }

    /// <summary>Humanized tool name for the UI, from the tool descriptor.</summary>
    internal string ToolDisplayName { get; }

    /// <summary>Argument value for each declared parameters</summary>
    internal IReadOnlyDictionary<string, object> Arguments { get; }

    ///<summary>The ID of the stream the call belongs to</summary>
    internal string StreamId { get; }

    ///<summary>The ID of the Run the call belongs to</summary>
    internal string RunId { get; }

    /// <summary>The tool's declared parameters, or null when the catalog does not know the tool.</summary>
    internal IReadOnlyList<ToolParameterDeclaration>? Declarations { get; }
}
