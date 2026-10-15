using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Triggers;
using Spondere.Abstractions.Types.Resources;
using Spondere.Client.Configuration;
using Spondere.Client.Demo;
using Spondere.Client.Demo.Nodes;
using Spondere.Client.Events;
using Spondere.Client.Hubs;
using Spondere.Client.Projections;
using Spondere.Client.Server;
using Spondere.Client.Triggers;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Core.Content;
using Spondere.Core.Events;
using Spondere.Core.Persistence;
using Spondere.Engine.Registries;
using Spondere.Engine.Runtime;
using Spondere.Inference;
using Spondere.Nodes;

namespace Spondere.Client.Services;

// Client-side DI registration. Lives in Spondere.Client because the transport
// and remote stores are internal to this assembly - the UI composes through
// this extension and never sees them.
public static class ClientServiceCollectionExtensions
{
    public static IServiceCollection AddSpondereClient(this IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(settings);

        AddTransport(services, settings);
        AddEntityStores(services, settings);
        AddLocalFileServices(services);
        AddConfigServices(services);
        AddProjectionInfrastructure(services, settings);
        AddInference(services, settings);
        AddRuntimeRegistries(services);
        AddNotifiers(services);

        return services;
    }

    // Shared HTTP transport - entity stores and projection stores route
    // through one transport. Registered as a singleton, not trapped inside
    // a single service factory.
    private static void AddTransport(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(_ => new ServerTransport(
            new HttpClient { BaseAddress = new Uri(settings.ServerUrl) },
            settings.UserId));
    }

    // Entity stores (server-backed).
    private static void AddEntityStores(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(sp =>
        {
            ServerTransport transport = sp.GetRequiredService<ServerTransport>();
            IEntityStore<Archetype> archetypes = new RemoteEntityStore<Archetype>(transport, "archetypes", a => a.Id);
            IEntityStore<Instance> instances = new RemoteEntityStore<Instance>(transport, "instances", i => i.Id);
            IEntityStore<Promoted> promoted = new RemoteEntityStore<Promoted>(transport, "promoted", p => p.Id);
            RemoteEventStreamService eventStreamService = new(transport);

            return new EntityService(archetypes, instances, promoted, eventStreamService, settings.UserId);
        });
    }

    private static void AddLocalFileServices(IServiceCollection services)
    {
        // Local pool store (D-CS-040). Per-device JSON files under ~/.spondere/pools.
        services.AddSingleton(sp => new PoolService(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".spondere", "pools"),
            sp.GetRequiredService<ILogger<PoolService>>()));

        // Crash draft + backup files (D-UI-024). Per-device, under ~/.spondere.
        services.AddSingleton(sp =>
        {
            string spondereDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".spondere");
            return new CrashDraftService(
                Path.Combine(spondereDir, "drafts"),
                Path.Combine(spondereDir, "backups"),
                sp.GetRequiredService<ILogger<CrashDraftService>>());
        });
    }

    // Config services: instance profile edits (ConfigService) and stream
    // config overrides + effective-profile reconstruction (StreamConfigService).
    private static void AddConfigServices(IServiceCollection services)
    {
        services.AddSingleton(sp => new ConfigService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<NodeRegistry>(),
            sp.GetRequiredService<TypeRegistry>(),
            sp.GetRequiredService<ILogger<ConfigService>>()));

        services.AddSingleton(sp => new StreamConfigService(
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<ConfigService>(),
            sp.GetRequiredService<ILogger<StreamConfigService>>()));
    }

    // Projection infrastructure (server-backed stores + caches + bus).
    private static void AddProjectionInfrastructure(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(sp => new RemoteContentStore(sp.GetRequiredService<ServerTransport>()));
        services.AddSingleton(sp => new RemoteEventStreamStore(sp.GetRequiredService<ServerTransport>()));
        services.AddSingleton<IContentStore>(sp => sp.GetRequiredService<RemoteContentStore>());
        services.AddSingleton<IEventStreamStore>(sp => sp.GetRequiredService<RemoteEventStreamStore>());
        services.AddSingleton(sp => new EventBusRegistry(sp.GetRequiredService<IEventStreamStore>()));
        services.AddSingleton(sp => new StateCache(
            settings.CacheDir,
            sp.GetRequiredService<ILogger<StateCache>>()));
        services.AddSingleton(sp => new ContentCache(
            sp.GetRequiredService<IContentStore>(),
            Path.Combine(settings.CacheDir, "content"),
            sp.GetRequiredService<ILogger<ContentCache>>()));
    }

    // Inference dispatcher (shared across all runs, supports concurrent
    // inference via shared HttpClient). Provider endpoint from ClientSettings.
    private static void AddInference(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton<IInferenceDispatcher>(sp => new InferenceDispatcher(
            new HttpClient(),
            settings.ProviderEndpoint,
            new OpenAIAdapter(sp.GetRequiredService<ILogger<OpenAIAdapter>>()),
            sp.GetRequiredService<ILogger<InferenceDispatcher>>()));
    }

    // Runtime infrastructure registries. Created once, shared across all
    // runs. Populated here in the composition root, not inside RunService.
    private static void AddRuntimeRegistries(IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            NodeRegistry nodeRegistry = new();
            nodeRegistry.Register(new ChatEntryNode());
            nodeRegistry.Register(new LlmNode());
            nodeRegistry.Register(new ChatExtractorNode());
            nodeRegistry.Register(new RequestBuilderNode());
            return nodeRegistry;
        });

        services.AddSingleton(sp =>
        {
            TypeRegistry typeRegistry = new();

            typeRegistry.Register<ModelRef>();
            typeRegistry.Register<SystemPrompt>();
            typeRegistry.Register<UserMessage>();
            typeRegistry.Register<LlmInferenceResponse>();
            typeRegistry.Register<LlmContext>();
            typeRegistry.Register<LlmInferenceRequest>();
            typeRegistry.Register<InferenceParameters>();
            typeRegistry.Register<BoolFlag>();

            typeRegistry.RegisterValidator(new ModelPoolValidator());
            return typeRegistry;
        });

        services.AddSingleton(sp =>
        {
            CapabilityRegistry capabilityRegistry = new();

            IInferenceDispatcher dispatcher = sp.GetRequiredService<IInferenceDispatcher>();
            capabilityRegistry.RegisterApplication<IInferenceDispatcher>(dispatcher);

            capabilityRegistry.RegisterNode<IContentStream>(
                (run, node) => new ContentStream(node.NodeId, node.NodeType, run.RunId));

            capabilityRegistry.RegisterRun<IRunControl>(
                run => new RunControlProvider(run));

            // The two stores are captured in the factory closure at composition
            // time; the factory reads the stream id off the run (D-GE-064).
            IEventStreamStore eventStreamStore = sp.GetRequiredService<IEventStreamStore>();
            IContentStore contentStore = sp.GetRequiredService<IContentStore>();
            capabilityRegistry.RegisterRun<IEventStreamAccess>(
                run => new EventStreamAccess(run.StreamId, eventStreamStore, contentStore));

            return capabilityRegistry;
        });

        services.AddSingleton(sp =>
        {
            TriggerRouter triggerRouter = new(new TriggerRegistry());
            triggerRouter.Register(new ManualTrigger());
            return triggerRouter;
        });
    }

    // Stream notifier - bridges ProjectionService events to hub push.
    private static void AddNotifiers(IServiceCollection services)
    {
        services.AddSingleton<StreamNotifier>();
        services.AddSingleton<RosterNotifier>();
        services.AddSingleton<RunNotifier>();
    }

    // Registers ProjectionService. The dispatch callback will be replaced by
    // SignalR hub push when the web UI migration lands (D-UI-044, D-UI-045).
    // The service constructor stays internal; only this assembly can construct it.
    public static IServiceCollection AddProjectionService(
        this IServiceCollection services,
        Action<Action> dispatch)
    {
        services.AddSingleton(sp => new ProjectionService(
            sp.GetRequiredService<EventBusRegistry>(),
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<StateCache>(),
            sp.GetRequiredService<ContentCache>(),
            dispatch,
            sp.GetRequiredService<ILogger<ProjectionService>>()));

        return services;
    }

    // Registers RunService - the runtime lifecycle owner. Singleton: one
    // instance manages all stream runtimes, keyed by EventStreamId. Receives
    // the infrastructure registries from DI (composed in AddSpondereClient).
    public static IServiceCollection AddRunService(this IServiceCollection services)
    {
        services.AddSingleton(sp => new RunService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<EventBusRegistry>(),
            sp.GetRequiredService<IContentStore>(),
            sp.GetRequiredService<ProjectionService>(),
            sp.GetRequiredService<NodeRegistry>(),
            sp.GetRequiredService<CapabilityRegistry>(),
            sp.GetRequiredService<TypeRegistry>(),
            sp.GetRequiredService<TriggerRouter>(),
            sp.GetRequiredService<PoolService>(),
            sp.GetRequiredService<StreamConfigService>(),
            sp.GetRequiredService<ILoggerFactory>(),
            sp.GetRequiredService<ILogger<RunService>>()));

        return services;
    }
}
