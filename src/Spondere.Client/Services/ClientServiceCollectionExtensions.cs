using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Triggers;
using Spondere.Abstractions.Types;
using Spondere.Client.Configuration;
using Spondere.Client.Demo;
using Spondere.Client.Demo.Nodes;
using Spondere.Client.Events;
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

        // Shared HTTP transport - entity stores and projection stores route
        // through one transport. Registered as a singleton, not trapped inside
        // a single service factory.
        services.AddSingleton(_ => new ServerTransport(
            new HttpClient { BaseAddress = new Uri(settings.ServerUrl) },
            settings.UserId));

        // Entity stores (server-backed).
        services.AddSingleton(sp =>
        {
            ServerTransport transport = sp.GetRequiredService<ServerTransport>();
            IEntityStore<Archetype> archetypes = new RemoteEntityStore<Archetype>(transport, "archetypes", a => a.Id);
            IEntityStore<Instance> instances = new RemoteEntityStore<Instance>(transport, "instances", i => i.Id);
            IEntityStore<Promoted> promoted = new RemoteEntityStore<Promoted>(transport, "promoted", p => p.Id);
            RemoteEventStreamService eventStreamService = new(transport);

            return new EntityService(archetypes, instances, promoted, eventStreamService, settings.UserId);
        });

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

        // Config services: instance profile edits (ConfigService) and stream
        // config overrides + effective-profile reconstruction (StreamConfigService).
        services.AddSingleton(sp => new ConfigService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<NodeRegistry>(),
            sp.GetRequiredService<TypeRegistry>(),
            sp.GetRequiredService<ILogger<ConfigService>>()));

        services.AddSingleton(sp => new StreamConfigService(
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<ILogger<StreamConfigService>>()));

        // Projection infrastructure (server-backed stores + caches + bus).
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

        // Inference dispatcher (shared across all runs, supports concurrent
        // inference via shared HttpClient). Provider endpoint from ClientSettings.
        services.AddSingleton<IInferenceDispatcher>(sp => new InferenceDispatcher(
            new HttpClient(),
            settings.ProviderEndpoint,
            new OpenAIAdapter(sp.GetRequiredService<ILogger<OpenAIAdapter>>()),
            sp.GetRequiredService<ILogger<InferenceDispatcher>>()));

        // Runtime infrastructure registries. Created once, shared across all
        // runs. Populated here in the composition root, not inside RunService.
        services.AddSingleton(sp =>
        {
            NodeRegistry nodeRegistry = new();
            nodeRegistry.Register(new ChatEntryNode());
            nodeRegistry.Register(new LlmNode());
            return nodeRegistry;
        });

        services.AddSingleton(sp =>
        {
            TypeRegistry typeRegistry = new();
            typeRegistry.RegisterDefinition(new TypeDefinition
            {
                TypeName = "Spondere.ModelRef",
                ClrType = typeof(ModelRef),
                Surfacing = Surfacing.Auto,
                SupportsPool = true,
                SupportsFreeForm = false,
                PoolName = "spondere.models"
            });
            typeRegistry.RegisterDefinition(new TypeDefinition
            {
                TypeName = "Spondere.SystemPrompt",
                ClrType = typeof(string),
                Surfacing = Surfacing.Auto,
                SupportsPool = true,
                SupportsFreeForm = true,
                PoolName = "spondere.prompts",
                Widget = Widget.MdBox
            });
            // Port-only core types: a runtime payload, not config. No pool, no
            // free-form - the profile has no way to supply a value, so these are
            // never config-surfaced (the extractor's config-capability guard).
            // Registered so the extractor does not misreport them as a missing
            // type provider (D-CS-043).
            typeRegistry.RegisterDefinition(new TypeDefinition
            {
                TypeName = "Spondere.UserMessage",
                ClrType = typeof(string),
                Surfacing = Surfacing.Authored,
                SupportsPool = false,
                SupportsFreeForm = false
            });
            typeRegistry.RegisterDefinition(new TypeDefinition
            {
                TypeName = "Spondere.LLMResponse",
                ClrType = typeof(string),
                Surfacing = Surfacing.Authored,
                SupportsPool = false,
                SupportsFreeForm = false
            });
            typeRegistry.RegisterValidator(new ModelPoolValidator());
            return typeRegistry;
        });

        services.AddSingleton(sp =>
        {
            CapabilityRegistry capabilityRegistry = new();

            IInferenceDispatcher dispatcher = sp.GetRequiredService<IInferenceDispatcher>();
            capabilityRegistry.RegisterApplicationScopedCapability(
                CapabilityNames.Inference,
                typeof(IInferenceDispatcher),
                dispatcher);

            capabilityRegistry.RegisterNodeScopedCapability(
                CapabilityNames.ContentStream,
                typeof(IContentStream),
                (run, node) => new ContentStream(node.NodeId, node.NodeType, run.RunId));

            capabilityRegistry.RegisterRunScopedCapability(
                CapabilityNames.RunControl,
                typeof(IRunControl),
                run => new RunControlProvider(run));

            return capabilityRegistry;
        });

        services.AddSingleton(sp =>
        {
            TriggerRouter triggerRouter = new(new TriggerRegistry());
            triggerRouter.Register(new ManualTrigger());
            return triggerRouter;
        });

        return services;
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
