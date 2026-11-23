using Spondere.Client.Config;
using Spondere.Client.Engine.Runtime;
using Spondere.Client.Engine.Validation;
using Spondere.Client.Registries;
using Spondere.Abstractions.Events;
using Spondere.Client.Services.Projections;
using Spondere.Core.Content;
using Spondere.Core.Events;

namespace Spondere.Client.Services.Runs;

/// <summary>Constructs a stream's graph runtime from its inputs.</summary>
/// <remarks>
/// The factory is a pure function of its arguments: the bus, the validated graph, and the resolved config
/// values go in; a constructed, initialized runtime comes out. Construction has no expected failure, so the
/// product is returned directly rather than wrapped in a result.
/// The bus is an input rather than something the factory fetches, because the bus outlives construction:
/// the runtime's owner subscribes the stream's event handlers to it after the runtime is built.
/// </remarks>
internal sealed class GraphRuntimeFactory
{
    private readonly NodeRegistry _nodeRegistry;
    private readonly NodeCapabilityRegistry _nodeCapabilityRegistry;
    private readonly IContentStore _contentStore;
    private readonly ProjectionService _projectionService;
    private readonly ILoggerFactory _loggerFactory;

    internal GraphRuntimeFactory(
        NodeRegistry nodeRegistry,
        NodeCapabilityRegistry nodeCapabilityRegistry,
        IContentStore contentStore,
        ProjectionService projectionService,
        ILoggerFactory loggerFactory)
    {
        _nodeRegistry = nodeRegistry;
        _nodeCapabilityRegistry = nodeCapabilityRegistry;
        _contentStore = contentStore;
        _projectionService = projectionService;
        _loggerFactory = loggerFactory;
    }

    /// <summary>Creates and initializes a stream's graph runtime.</summary>
    /// <remarks>
    /// The projection callback is wired before the runtime is initialized, so a content stream the
    /// initialization produces reaches the projection service.
    /// </remarks>
    /// <param name="bus">The stream's event bus.</param>
    /// <param name="validatedGraph">The validated graph the runtime runs.</param>
    /// <param name="resolvedConfigValues">The resolved config values the runtime runs with.</param>
    /// <param name="eventStreamId">Id of the stream the runtime runs on.</param>
    /// <returns>The constructed, initialized runtime. Never null.</returns>
    internal GraphRuntime Create(
        IEventBus bus,
        IValidatedGraph validatedGraph,
        ConfigValues resolvedConfigValues,
        string eventStreamId)
    {
        GraphRuntime runtime = new(
            bus, _loggerFactory, validatedGraph, _nodeRegistry, _nodeCapabilityRegistry, _contentStore,
            eventStreamId, resolvedConfigValues);

        runtime.ContentStreamCreated += (contentStream, loopContext) =>
            _projectionService.OnContentStreamCreated(eventStreamId, contentStream, loopContext);

        runtime.Init();

        return runtime;
    }
}
