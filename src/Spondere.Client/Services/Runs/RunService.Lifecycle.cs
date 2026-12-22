namespace Spondere.Client.Services.Runs;

public sealed partial class RunService // Lifecycle
{
    /// <summary>Creates a stream's runtime, building it on the first call.</summary>
    /// <remarks>
    /// Idempotent: a stream that already has a runtime returns it rather than building a second.
    /// This is the one creation path. A trigger firing and a UI action both call it, so a stream cannot acquire
    /// two runtimes through two different routes.
    /// The check and the build are one atomic scope per stream, because two fires can arrive together and both
    /// find no runtime. The scope is held across the store reads: building a runtime happens once per stream, so
    /// the contention is a rare event, not a hot path.
    /// The effective profile is the instance's profile with the stream's recorded config overrides applied, so a
    /// stream override never mutates the instance. Pool entries are resolved by the config resolver through the
    /// pool service.
    /// A trigger node is a graph node whose descriptor declares <c>IsTrigger</c>. Each one binds to the trigger
    /// definition its resolved config values name, so a graph with several trigger nodes binds each to its own
    /// definition.
    /// The archetype is verified against its recorded hash together with its projections and control trigger
    /// bindings, so an archetype whose bindings changed is revalidated instead of running against a structure
    /// validation never saw.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to run on.</param>
    /// <param name="cancellationToken">Cancels the reads and the resolution.</param>
    /// <returns>Exists when the stream has a runtime, or Failed with the reason. Never null.</returns>
    public async Task<RuntimeProvisionReport> CreateRuntimeAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        SemaphoreSlim guard = _runtimeGuards.GetOrAdd(eventStreamId, _ => new SemaphoreSlim(1, 1));

        await guard.WaitAsync(cancellationToken);
        try
        {
            if (_runtimes.ContainsKey(eventStreamId))
                return RuntimeProvisionReport.Exists;

            return await BuildRuntimeAsync(eventStreamId, cancellationToken);
        }
        finally
        {
            guard.Release();
        }
    }

    /// <summary>Releases a stream's runtime.</summary>
    /// <remarks>
    /// The one release path: it drops the stream's routes, disposes the bus subscription, and disposes the runtime,
    /// so nothing keeps a reference to a runtime that no longer runs.
    /// Releasing a runtime whose run is in flight abandons that run. The caller asks the user first; this method
    /// does not stop the run on the user's behalf, because stopping and releasing are different intents.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream whose runtime is released.</param>
    /// <param name="cancellationToken">Cancels the release.</param>
    /// <returns>Absent when the stream has no runtime, or Failed with the reason. Never null.</returns>
    public async Task<RuntimeProvisionReport> DisposeRuntimeAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        SemaphoreSlim guard = _runtimeGuards.GetOrAdd(eventStreamId, _ => new SemaphoreSlim(1, 1));

        await guard.WaitAsync(cancellationToken);
        try
        {
            if (!TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
                return RuntimeProvisionReport.Absent;

            ReleaseRuntime(eventStreamId, streamRuntime);
            return RuntimeProvisionReport.Absent;
        }
        finally
        {
            guard.Release();
        }
    }

    /// <summary>Drops a deleted stream's runtime and its guard.</summary>
    /// <remarks>
    /// A deleted stream's runtime is never reached again, so it is released with the stream rather than left in
    /// the tables. The guard goes with it, because a stream id is not reused.
    /// The release runs as its own task under the stream's guard: the delete event's handler cannot await, and
    /// a release that waits for the guard cannot double-release with a concurrent dispose. A build that is in
    /// flight when the delete arrives completes first, and the runtime it stored is released by this task -
    /// the stream is deleted, so nothing keeps it.
    /// The removed guard is not disposed: the async wait never allocates a kernel handle, and a waiter can
    /// still hold a removed guard, so disposing it would throw for that waiter.
    /// </remarks>
    /// <param name="eventStreamId">Id of the deleted stream.</param>
    private void OnEventStreamDeleted(string eventStreamId)
    {
        _ = RunGuardedAsync(
            eventStreamId,
            "Releasing the runtime of deleted stream {EventStreamId} failed",
            () => ReleaseDeletedStreamRuntimeAsync(eventStreamId));
    }

    /// <summary>Releases a deleted stream's runtime and clears its table rows.</summary>
    /// <remarks>
    /// Runs under the stream's guard, which the caller holds. The guard is removed from the table while it is
    /// held: a caller that arrives after the removal creates a fresh guard, and this one is released by the
    /// guard helper.
    /// </remarks>
    /// <param name="eventStreamId">Id of the deleted stream.</param>
    private Task ReleaseDeletedStreamRuntimeAsync(string eventStreamId)
    {
        if (TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
            ReleaseRuntime(eventStreamId, streamRuntime);

        _runtimeGuards.TryRemove(eventStreamId, out SemaphoreSlim? _);
        _streamStatuses.TryRemove(eventStreamId, out _);
        _runInitiators.TryRemove(eventStreamId, out _);

        return Task.CompletedTask;
    }

    /// <summary>Releases one stream runtime and raises the lifecycle event.</summary>
    /// <remarks>
    /// The single release path, called by the dispose action and by stream deletion, so a runtime is never
    /// released halfway. The teardown is shared with the build failure path; only the lifecycle event is
    /// specific to a runtime that was published.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream whose runtime is released.</param>
    /// <param name="streamRuntime">The runtime to release.</param>
    private void ReleaseRuntime(string eventStreamId, StreamRuntime streamRuntime)
    {
        TeardownRuntime(eventStreamId, streamRuntime);

        _logger.LogInformation("Runtime released for stream {EventStreamId}", eventStreamId);
        RuntimeStateChanged?.Invoke(eventStreamId, false);
    }

    /// <summary>Tears down a runtime's routes, subscriptions, and runtime, and drops it from the table.</summary>
    /// <remarks>
    /// The shared teardown for the release path and the build failure path. The order matters: the routes go
    /// first, so nothing can fire into the runtime while it is being torn down; then the subscriptions, so no
    /// further event reaches the run state handler; then the runtime itself. Raises no event: a runtime that
    /// failed to build was never published.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream whose runtime is torn down.</param>
    /// <param name="streamRuntime">The runtime to tear down.</param>
    private void TeardownRuntime(string eventStreamId, StreamRuntime streamRuntime)
    {
        _triggerRouter.Unbind(eventStreamId);
        streamRuntime.ConfigSubscription.Dispose();
        streamRuntime.RunStatusSubscription.Dispose();
        _entityService.OnInstanceUpdated -= streamRuntime.InstanceConfigSubscription;
        streamRuntime.Runtime.Dispose();

        _runtimes.Remove(eventStreamId, out _);
        ClearStaleRuntime(eventStreamId);
    }
}
