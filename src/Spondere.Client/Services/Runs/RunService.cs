using System.Collections.Concurrent;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Events;
using Spondere.Client.Projections;
using Spondere.Core.Content;
using Spondere.Core.Events;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Entities;
using Spondere.Client.Triggers;
using Spondere.Client.Config;
using Spondere.Core.Entities;
using Spondere.Client.Engine.Runtime;
using Spondere.Client.Gate;
using Spondere.Client.Registries;

namespace Spondere.Client.Services.Runs;

/// <summary>Owns the runtime lifecycle of every stream.</summary>
/// <remarks>
/// One instance manages all stream runtimes, keyed by stream id. Building a runtime reads the stream's instance,
/// the instance's archetype, the archetype's graph, and the archetype's control trigger bindings: fetch, verify the
/// graph hash, extract the config surface, reconstruct the effective profile, validate, resolve, then construct and
/// initialize the runtime and bind its catalog triggers.
/// A runtime is built on demand, when a trigger first fires, and every trigger path ensures it the same way. No
/// caller builds a runtime itself.
/// The service is the only seam the UI has onto the runtime, the trigger router, and the registries. The
/// registries are composed at the composition root and injected here; the service consumes them rather than
/// owning them.
/// </remarks>
public sealed partial class RunService
{
    private readonly EntityService _entityService;
    private readonly ProjectionDefinitionRegistry _projectionDefinitionRegistry;
    private readonly EventBusRegistry _busRegistry;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly IContentStore _contentStore;
    private readonly NodeRegistry _nodeRegistry;
    private readonly GraphTypeRegistry _graphTypeRegistry;
    private readonly TriggerRouter _triggerRouter;
    private readonly ConfigService _configService;
    private readonly GraphRuntimeFactory _graphRuntimeFactory;
    private readonly IGate _gate;
    private readonly ILogger<RunService> _logger;

    private readonly ConcurrentDictionary<string, StreamRuntime> _runtimes = [];
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _runtimeGuards = [];

    private readonly ConcurrentDictionary<string, string> _streamStatuses = [];
    private readonly ConcurrentDictionary<string, string?> _runInitiators = [];

    /// <summary>Raised on every run lifecycle transition for a stream.</summary>
    /// <remarks>Carries the stream id and the new status. The status vocabulary matches the projection's run status, so the roster and the viewport agree on the names.</remarks>
    public event Action<string, string>? RunStateChanged;

    /// <summary>Raised when a stream's runtime is created or released.</summary>
    /// <remarks>Carries the stream id and whether a runtime now exists. Global scope: the roster and catalog rows show the indicator for streams whose viewport is not open.</remarks>
    public event Action<string, bool>? RuntimeStateChanged;

    internal RunService(
        EntityService entityService,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        EventBusRegistry busRegistry,
        IEventStreamStore eventStreamStore,
        IContentStore contentStore,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        TriggerRouter triggerRouter,
        ConfigService configService,
        GraphRuntimeFactory graphRuntimeFactory,
        IGate gate,
        ILogger<RunService> logger)
    {
        _entityService = entityService;
        _projectionDefinitionRegistry = projectionDefinitionRegistry;
        _busRegistry = busRegistry;
        _eventStreamStore = eventStreamStore;
        _contentStore = contentStore;
        _nodeRegistry = nodeRegistry;
        _graphTypeRegistry = graphTypeRegistry;
        _triggerRouter = triggerRouter;
        _configService = configService;
        _graphRuntimeFactory = graphRuntimeFactory;
        _gate = gate;
        _logger = logger;

        _entityService.OnEventStreamDeleted += OnEventStreamDeleted;
        _entityService.OnArchetypeUpdated += OnArchetypeUpdated;
    }

    /// <summary>A stream's runtime, the archetype it was built from, and its subscriptions.</summary>
    /// <remarks>
    /// The archetype travels with the runtime because its control trigger bindings resolve control ids to node
    /// ids for that runtime. Reading the archetype again on a later fire could pair a changed archetype's
    /// bindings with a runtime built from the old graph, so the archetype a runtime was built from is the one
    /// kept.
    /// The subscriptions are held so releasing the runtime releases them with it. The two bus subscriptions are
    /// disposable handles; the instance-update handler is a delegate the entity service holds, released by
    /// unsubscribing the same delegate instance. A dropped subscription would leave the dead runtime subscribed.
    /// </remarks>
    private sealed record StreamRuntime(
        string EventStreamId,
        GraphRuntime Runtime,
        Archetype Archetype,
        IDisposable RunStatusSubscription,
        IDisposable ConfigSubscription,
        Action<Instance> InstanceConfigSubscription);

    /// <summary>Logs a failure and returns the error.</summary>
    /// <remarks>
    /// The one logging point for every fetch and resolution failure: the reason reaches the caller
    /// and the console through this one call site.
    /// </remarks>
    private string FailWithLog(LogLevel level, string error)
    {
        _logger.Log(level, "{Error}", error);
        return error;
    }

    /// <summary>Runs guarded work for a stream as its own fault-isolated task.</summary>
    /// <remarks>
    /// The work runs under the stream's guard, so it cannot interleave with a build or a release. The task is
    /// fire-and-forget: the caller cannot await it, so a fault has no caller to reach and is logged here. The
    /// guard is released in the inner scope, so it is released exactly once even when the work faults.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream the work runs for.</param>
    /// <param name="faultMessage">The message logged when the work faults; {EventStreamId} carries the stream id.</param>
    /// <param name="work">The work to run under the guard.</param>
    private async Task RunGuardedAsync(string eventStreamId, string faultMessage, Func<Task> work)
    {
        try
        {
            SemaphoreSlim guard = _runtimeGuards.GetOrAdd(eventStreamId, _ => new SemaphoreSlim(1, 1));

            await guard.WaitAsync();
            try
            {
                await work();
            }
            finally
            {
                guard.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, faultMessage, eventStreamId);
        }
    }
}
