namespace Spondere.Client.Gate;

/// <summary>The ambient context a tool execution node attaches to a gate submission.</summary>
/// <remarks>
/// All fields are engine-assigned and relayed from the node's runtime context; the LLM authors none of them.
/// </remarks>
internal sealed class GateCallContext
{
    /// <summary>Creates the ambient context for one tool call.</summary>
    /// <param name="streamId">Id of the stream the call belongs to.</param>
    /// <param name="runId">Id of the run the call belongs to.</param>
    /// <param name="nodeId">Id of the node that submitted the call.</param>
    /// <param name="loopContext">Loop iteration that produced the call, or null outside a loop.</param>
    internal GateCallContext(Guid streamId, Guid runId, string nodeId, int? loopContext)
    {
        StreamId = streamId;
        RunId = runId;
        NodeId = nodeId;
        LoopContext = loopContext;
    }

    /// <summary>Id of the stream the call belongs to.</summary>
    internal Guid StreamId { get; }

    /// <summary>Id of the run the call belongs to.</summary>
    internal Guid RunId { get; }

    /// <summary>Id of the node that submitted the call.</summary>
    internal string NodeId { get; }

    /// <summary>Loop iteration that produced the call, or null outside a loop.</summary>
    internal int? LoopContext { get; }
}
