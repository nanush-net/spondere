using Spondere.Abstractions.Types;
using Spondere.Client.Config;
using Spondere.Client.Events;
using Spondere.Client.Hubs;
using Spondere.Client.Projections;
using Spondere.Client.Registries;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Pools;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Config;

/// <summary>Owns a stream's config end to end.</summary>
/// <remarks>
/// One service holds the pipeline that resolves a stream's config, the instance profile edits, and the stream
/// overrides. An instance's config edits the instance's profile directly, and that profile is shared by every
/// stream of the instance. A stream override is recorded on the stream's tape and never mutates the instance's
/// profile. The class is split into one file per concern, the same way the entity service is.
/// </remarks>
public sealed partial class ConfigService
{
    private readonly EntityService _entityService;
    private readonly NodeRegistry _nodeRegistry;
    private readonly GraphTypeRegistry _graphTypeRegistry;
    private readonly PoolService _poolService;
    private readonly ProjectionDefinitionRegistry _projectionDefinitionRegistry;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly EventBusRegistry _busRegistry;
    private readonly ILogger<ConfigService> _logger;

    internal ConfigService(
        EntityService entityService,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        PoolService poolService,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        IEventStreamStore eventStreamStore,
        EventBusRegistry busRegistry,
        ILogger<ConfigService> logger)
    {
        _entityService = entityService;
        _nodeRegistry = nodeRegistry;
        _graphTypeRegistry = graphTypeRegistry;
        _poolService = poolService;
        _projectionDefinitionRegistry = projectionDefinitionRegistry;
        _eventStreamStore = eventStreamStore;
        _busRegistry = busRegistry;
        _logger = logger;
    }

    private static ConfigIssue ArchetypeNotFoundIssue(string archetypeId) => new(
        archetypeId,
        "archetype-not-found",
        $"Archetype '{archetypeId}' was not found. It may have been deleted; reopen the instance.");

    private static ConfigIssue InstanceNotFoundIssue(string instanceId) => new(
        instanceId,
        "instance-not-found",
        $"Instance '{instanceId}' was not found. It may have been deleted; reopen it from the roster.");
}
