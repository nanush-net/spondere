using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

/// <summary>Dispatches work to a worker instance, or lists the agents the calling instance may dispatch to.</summary>
/// <remarks>
/// No parameters lists the dispatchable agents. One target and a message dispatches the work.
/// An instance target creates a new worker stream; a stream target accepts a full stream id or a substring of one.
/// The gate authorizes the target against the calling instance's dispatch grants before the tool runs.
/// </remarks>
public class DispatchTool : ITool
{
    /// <summary>The tool's declaration: identity, parameters, gate declarations, and required capability.</summary>
    public ToolDescriptor Descriptor { get; } = new(
        ToolName: "dispatch",
        DisplayName: "Dispatch",
        Description: "Dispatch work to another agent (instance) or session (stream). Dispatch is fire-and-forget: the reply arrives later as a new message in this conversation, not as the tool result. Call with no parameters to list the available agents.",
        Parameters:
        [
            new ToolParameterDeclaration(
                "target_instance_id",
                "Create a new session(stream) for the provided target instance. Set this or target_stream_id, never both.",
                typeof(string).FullName!,
                false,
                ResourceTypes.Instance,
                "dispatch"),
            new ToolParameterDeclaration(
                "target_stream_id",
                "The id of an existing stream to dispatch to. Set this or target_instance_id, never both.",
                typeof(string).FullName!,
                false,
                ResourceTypes.Instance,
                "dispatch"),
            new ToolParameterDeclaration(
                "message",
                "The message to send.",
                typeof(string).FullName!,
                false)
        ],
        Category: "Orchestration",
        Capabilities: Capability.Use<IInstanceOrchestrator>());

    /// <summary>Dispatches the message to the targeted worker, or lists the available agents.</summary>
    /// <remarks>
    /// The gate rejects a call with both targets, a target without a message, or a message without a target
    /// before this runs; an empty call lists the dispatchable agents. Whitespace-only values are treated as absent.
    /// </remarks>
    /// <param name="toolContext">The calling tool's context: parameters, capabilities, and the calling stream.</param>
    /// <param name="cancellationToken">Cancels the dispatch.</param>
    /// <returns>The worker stream's id and name on dispatch; the available agents on an empty call; otherwise the failure reason.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetOptional("target_instance_id", out string? targetInstanceId)
            .GetOptional("target_stream_id", out string? targetStreamId)
            .GetOptional("message", out string? message);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        string? instance = string.IsNullOrWhiteSpace(targetInstanceId) ? null : targetInstanceId.Trim();
        string? stream = string.IsNullOrWhiteSpace(targetStreamId) ? null : targetStreamId.Trim();
        string? text = string.IsNullOrWhiteSpace(message) ? null : message.Trim();

        if (!toolContext.TryGetCapability(out IInstanceOrchestrator? orchestrator))
            return ToolResult.Fail("could not get the InstanceOrchestrator capability");

        if (instance is null && stream is null)
            return await ListTargetsAsync(orchestrator!, toolContext.StreamId, cancellationToken);

        DispatchResult result = await orchestrator!.DispatchAsync(
            toolContext.StreamId,
            new DispatchRequest
            {
                TargetInstanceId = instance,
                TargetStreamId = stream,
                Work = text ?? string.Empty,
            },
            cancellationToken);

        return result.Status == DispatchStatus.Dispatched
            ? ToolResult.Success($"Dispatched to `{result.InstanceName}` (`{result.InstanceId}`), stream `{result.StreamName}` (`{result.StreamId}`). The reply will arrive as a new message - do not dispatch again to this stream. If you have other work that does not depend on the reply, continue it now; otherwise, end your turn and wait.")
            : ToolResult.Fail(result.Error ?? "The dispatch failed.");
    }

    /// <summary>Lists the agents the calling instance may dispatch to.</summary>
    /// <param name="orchestrator">The orchestrator the tool received from the run.</param>
    /// <param name="streamId">The calling stream's id.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The available agents, one per line as "name (instance id)" plus the description when set, or a notice that none are available.</returns>
    private static async Task<ToolResult> ListTargetsAsync(IInstanceOrchestrator orchestrator, string streamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<DispatchTarget> targets = await orchestrator.ListDispatchTargetsAsync(streamId, cancellationToken);
        if (targets.Count == 0)
            return ToolResult.Success("No agents are available to dispatch to.");

        StringBuilder listing = new();
        listing.AppendLine("Available agents:");
        foreach (DispatchTarget target in targets)
        {
            listing.AppendLine(string.IsNullOrWhiteSpace(target.Description)
                ? $"- {target.Name} ({target.InstanceId})"
                : $"- {target.Name} ({target.InstanceId}): {target.Description.Trim()}");
        }

        return ToolResult.Success(listing.ToString().TrimEnd());
    }
}
