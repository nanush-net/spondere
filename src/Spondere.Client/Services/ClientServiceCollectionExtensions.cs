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
using Spondere.Client.Stores;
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

/// <summary>Registers the client's services.</summary>
/// <remarks>
/// The transport and the remote stores are internal to the client assembly, so the host composes through this
/// extension and never sees them.
/// </remarks>
public static class ClientServiceCollectionExtensions
{
    /// <summary>Registers the client's services.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The client's configuration.</param>
    /// <returns>The service collection, for chaining. Never null.</returns>
    public static IServiceCollection AddSpondereClient(this IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(settings);

        AddTransport(services, settings);
        AddEntityStores(services, settings);
        AddPoolServices(services);
        AddLocalFileServices(services);
        AddConfigServices(services);
        AddProjectionInfrastructure(services, settings);
        AddInference(services, settings);
        AddRuntimeRegistries(services);
        AddNotifiers(services);

        return services;
    }

    /// <summary>Registers the shared HTTP transport.</summary>
    /// <remarks>Every entity store and projection store routes through this one transport, which is registered as a singleton rather than built inside one service factory.</remarks>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The client's configuration.</param>
    private static void AddTransport(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(_ => new ServerTransport(
            new HttpClient { BaseAddress = new Uri(settings.ServerUrl) },
            settings.UserId));
    }

    /// <summary>Registers the server-backed entity stores and the entity service.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The client's configuration.</param>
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

    /// <summary>Registers the pool stores and facade.</summary>
    /// <remarks>
    /// The local pool store lives per device under the user's home directory. The server pool store lives in
    /// the server data path, mirroring the server's own data root. The facade merges across both stores.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddPoolServices(IServiceCollection services)
    {
        services.AddSingleton(sp => new LocalPoolStore(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".spondere", "pools"),
            sp.GetRequiredService<ILogger<LocalPoolStore>>()));

        services.AddSingleton(sp => new ServerPoolStore(
            Path.Combine(AppContext.BaseDirectory, "../../artifacts/server-data/pools"),
            sp.GetRequiredService<ILogger<ServerPoolStore>>()));

        services.AddSingleton<IPoolEntryProvider>(sp => sp.GetRequiredService<PoolService>());
        services.AddSingleton(sp => new PoolService(
            sp.GetRequiredService<LocalPoolStore>(),
            sp.GetRequiredService<ServerPoolStore>(),
            sp.GetRequiredService<TypeRegistry>(),
            sp.GetRequiredService<ILogger<PoolService>>()));
    }

    /// <summary>Registers the services that own local files.</summary>
    /// <remarks>The crash draft files live per device under the user's home directory.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddLocalFileServices(IServiceCollection services)
    {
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

    /// <summary>Registers the config services.</summary>
    /// <remarks>One service edits an instance's profile; the other records stream config overrides and reconstructs the effective profile from them.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddConfigServices(IServiceCollection services)
    {
        services.AddSingleton(sp => new ConfigService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<NodeRegistry>(),
            sp.GetRequiredService<TypeRegistry>(),
            sp.GetRequiredService<PoolService>(),
            sp.GetRequiredService<ProjectionDefinitionRegistry>(),
            sp.GetRequiredService<ILogger<ConfigService>>()));

        services.AddSingleton(sp => new StreamConfigService(
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<ConfigService>(),
            sp.GetRequiredService<ILogger<StreamConfigService>>()));
    }

    /// <summary>Registers the projection infrastructure: the server-backed stores, the caches, the bus registry, and the definition registry.</summary>
    /// <remarks>The definition registry is the one place a projection id resolves to its definition, so the projection service and the validation path read the same registrations.</remarks>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The client's configuration.</param>
    private static void AddProjectionInfrastructure(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(_ =>
        {
            ProjectionDefinitionRegistry registry = new();
            registry.Register(
                ChatProjectionDefinition.ProjectionId,
                ChatProjectionDefinition.DisplayName,
                ChatProjectionDefinition.Create,
                ChatProjectionDefinition.Controls);
            return registry;
        });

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

    /// <summary>Registers the inference dispatcher.</summary>
    /// <remarks>Shared across every run and supports concurrent inference through one HTTP client. The provider endpoint comes from the client settings.</remarks>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The client's configuration.</param>
    private static void AddInference(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton<IInferenceDispatcher>(sp => new InferenceDispatcher(
            new HttpClient(),
            settings.ProviderEndpoint,
            new OpenAIAdapter(sp.GetRequiredService<ILogger<OpenAIAdapter>>()),
            sp.GetRequiredService<ILogger<InferenceDispatcher>>()));
    }

    /// <summary>Registers the runtime registries.</summary>
    /// <remarks>
    /// Built once and shared across every run, and populated here at the composition root rather than inside the
    /// run service. The node registry holds the built-in nodes, the type registry holds the graph types and
    /// their pool validators, and the capability registry wires each capability to its provider.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddRuntimeRegistries(IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            NodeRegistry nodeRegistry = new();
            nodeRegistry.Register(new TriggerNode());
            nodeRegistry.Register(new StringTriggerNode());
            nodeRegistry.Register(new StringPayloadParserNode());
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
            typeRegistry.Register<Payload>();
            typeRegistry.Register<TriggerRef>();
            typeRegistry.Register<StringValue>();

            typeRegistry.RegisterValidator<ModelRef>(new ModelPoolTypeDefinition());
            typeRegistry.RegisterValidator<TriggerRef>(new TriggerRefPoolTypeDefinition());
            typeRegistry.RegisterValidator<StringValue>(new StringValuePoolTypeDefinition());
            typeRegistry.RegisterValidator<SystemPrompt>(new SystemPromptPoolTypeDefinition());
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

            IEventStreamStore eventStreamStore = sp.GetRequiredService<IEventStreamStore>();
            IContentStore contentStore = sp.GetRequiredService<IContentStore>();
            capabilityRegistry.RegisterRun<IEventStreamAccess>(
                run => new EventStreamAccess(run.StreamId, eventStreamStore, contentStore));

            return capabilityRegistry;
        });

        services.AddSingleton(_ => new TriggerRouter());
    }

    /// <summary>Registers the notifiers that bridge service events to hub push.</summary>
    /// <param name="services">The service collection to add to.</param>
    private static void AddNotifiers(IServiceCollection services)
    {
        services.AddSingleton<StreamNotifier>();
        services.AddSingleton<RosterNotifier>();
        services.AddSingleton<RunNotifier>();
    }

    /// <summary>Registers the projection service.</summary>
    /// <remarks>The constructor stays internal, so only this assembly can build the service. The dispatch callback is supplied by the host.</remarks>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="dispatch">Callback that carries a state change notification onward.</param>
    /// <returns>The service collection, for chaining. Never null.</returns>
    public static IServiceCollection AddProjectionService(
        this IServiceCollection services,
        Action<Action> dispatch)
    {
        services.AddSingleton(sp => new ProjectionService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<ProjectionDefinitionRegistry>(),
            sp.GetRequiredService<EventBusRegistry>(),
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<StateCache>(),
            sp.GetRequiredService<ContentCache>(),
            dispatch,
            sp.GetRequiredService<ILogger<ProjectionService>>()));

        return services;
    }

    /// <summary>Registers the run service.</summary>
    /// <remarks>One instance manages every stream's runtime. The infrastructure registries are composed by the client registration and injected here.</remarks>
    /// <param name="services">The service collection to add to.</param>
    /// <returns>The service collection, for chaining. Never null.</returns>
    public static IServiceCollection AddRunService(this IServiceCollection services)
    {
        services.AddSingleton(sp => new RunService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<ProjectionDefinitionRegistry>(),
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
