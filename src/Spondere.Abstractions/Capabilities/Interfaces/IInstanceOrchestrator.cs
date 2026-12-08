namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Dispatches work to a worker instance and delivers its reply to the calling graph.</summary>
/// <remarks>
/// The implementation is application-scope: one instance holds the open dispatch cycles of every stream.
/// The calling tool passes its stream id per call.
/// A dispatch opens one cycle. The cycle closes when the worker's run completes or aborts.
/// A dispatch to a stream with a cycle in flight fails; the worker handles one cycle at a time.
/// The dispatched work is stamped "[Message from {instance} ID: {id}, stream: {name}, stream ID: {id}]"; the worker's reply is stamped "[Reply from ...]" the same way. Both carry the `instance-message` trigger key.
/// A worker run that produces no reply content, or aborts, delivers a failure reply to the manager.
/// The gate authorizes the dispatch; the orchestrator does not re-check policy.
/// </remarks>
public interface IInstanceOrchestrator : IToolCapability
{
    /// <summary>Dispatches a work payload to a worker.</summary>
    /// <remarks>
    /// Exactly one of the target ids must be set; both or neither fail the dispatch.
    /// An instance target gets a new stream named "Task from {manager stream name}".
    /// A stream target accepts a full stream id or a substring of one; the first granted stream whose id contains the substring is used.
    /// A substring contained in no granted stream fails.
    /// </remarks>
    /// <param name="managerStreamId">Id of the stream the tool runs on.</param>
    /// <param name="request">The target and the work payload.</param>
    /// <param name="cancellationToken">Cancels the dispatch.</param>
    /// <returns>The dispatch outcome. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<DispatchResult> DispatchAsync(string managerStreamId, DispatchRequest request, CancellationToken cancellationToken);

    /// <summary>Lists the instances the manager may dispatch to.</summary>
    /// <remarks>Reads the manager instance's dispatch grants. Instances that no longer resolve are omitted. Each target carries the instance's description when one is set.</remarks>
    /// <param name="managerStreamId">Id of the stream the grants are read for.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The dispatch targets, one per granted instance. Empty when the manager holds no grant. Never null.</returns>
    Task<IReadOnlyList<DispatchTarget>> ListDispatchTargetsAsync(string managerStreamId, CancellationToken cancellationToken);
}

/// <summary>A request to dispatch work to a worker.</summary>
/// <remarks>Exactly one of <see cref="TargetInstanceId"/> and <see cref="TargetStreamId"/> must be set.</remarks>
public sealed record DispatchRequest
{
    /// <summary>Id of the instance to dispatch to. A new stream is created for it. Set when targeting an instance.</summary>
    public string? TargetInstanceId { get; init; }

    /// <summary>Id of an existing stream to dispatch to. A full stream id, or a substring of one. Set when targeting a stream.</summary>
    public string? TargetStreamId { get; init; }

    /// <summary>The work payload, delivered to the worker's entry node as its trigger payload.</summary>
    public required string Work { get; init; }
}

/// <summary>The outcome of a dispatch.</summary>
public sealed record DispatchResult
{
    /// <summary>The outcome's status.</summary>
    public required DispatchStatus Status { get; init; }

    /// <summary>The worker instance's display name (its instance name, or its id when no name is set). Set when the worker instance could be resolved.</summary>
    public string? InstanceName { get; init; }

    /// <summary>The worker instance's id, untruncated. Set when the worker instance could be resolved.</summary>
    public string? InstanceId { get; init; }

    /// <summary>The worker stream's id, truncated to 6 characters. Set when <see cref="Status"/> is <see cref="DispatchStatus.Dispatched"/>.</summary>
    public string? StreamId { get; init; }

    /// <summary>The worker stream's display name. Set when <see cref="Status"/> is <see cref="DispatchStatus.Dispatched"/>.</summary>
    public string? StreamName { get; init; }

    /// <summary>Why the dispatch did not happen. Set when <see cref="Status"/> is <see cref="DispatchStatus.Failed"/>; null otherwise.</summary>
    public string? Error { get; init; }
}

/// <summary>The outcome of a dispatch.</summary>
public enum DispatchStatus
{
    /// <summary>The worker was provisioned and its entry node was invoked.</summary>
    Dispatched,

    /// <summary>The dispatch did not happen. See <see cref="DispatchResult.Error"/>.</summary>
    Failed,
}

/// <summary>An instance the manager may dispatch to.</summary>
public sealed record DispatchTarget
{
    /// <summary>The instance's id.</summary>
    public required string InstanceId { get; init; }

    /// <summary>The instance's display name.</summary>
    public required string Name { get; init; }

    /// <summary>The instance's author-set description, so the caller can tell the agents apart. Null when the author set none.</summary>
    public string? Description { get; init; }
}
