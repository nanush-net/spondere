using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services;
using Spondere.Client.Services.Runs;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for a stream's runtime and run state.</summary>
[Authorize]
public sealed class RunHub : Hub
{
    private readonly RunService _runService;

    public RunHub(RunService runService)
    {
        _runService = runService;
    }

    /// <summary>Gets the latest run status per stream.</summary>
    public Task<IReadOnlyDictionary<string, string>> GetStreamStatuses()
        => Task.FromResult(_runService.GetStreamStatuses());

    /// <summary>Gets the streams that have a runtime.</summary>
    public Task<IReadOnlyList<string>> GetRuntimeStreams()
        => Task.FromResult(_runService.GetRuntimeStreamIds());

    /// <summary>Gets the streams whose runtime was built from an archetype that changed since.</summary>
    public Task<IReadOnlyList<string>> GetStaleStreams()
        => Task.FromResult(_runService.GetStaleStreamIds());

    /// <summary>Creates a stream's runtime.</summary>
    public Task<RuntimeProvisionReport> CreateRuntime(string streamId)
        => _runService.CreateRuntimeAsync(streamId, Context.ConnectionAborted);

    /// <summary>Releases a stream's runtime.</summary>
    /// <remarks>Releasing a runtime whose run is in flight abandons that run.</remarks>
    public Task<RuntimeProvisionReport> DisposeRuntime(string streamId)
        => _runService.DisposeRuntimeAsync(streamId, Context.ConnectionAborted);

    /// <summary>Reports whether a stream's runtime has a run in flight.</summary>
    public Task<bool> HasActiveRun(string streamId)
        => Task.FromResult(_runService.HasActiveRun(streamId));
}
