using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;
using Spondere.Client.Auth;
using Spondere.Client.Capabilities;
using Spondere.Client.Configuration;
using Spondere.Client.Events;
using Spondere.Client.FileSystem;
using Spondere.Abstractions.Gate;
using Spondere.Client.Gate;
using Spondere.Client.Hubs;
using Spondere.Client.Policy;
using Spondere.Client.PoolTypes;
using Spondere.Client.Projections;
using Spondere.Client.Server;
using Spondere.Client.Services;
using Spondere.Client.Services.Bootstrap;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Content;
using Spondere.Client.Services.Editor;
using Spondere.Client.Services.Preferences;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Inference;
using Spondere.Client.Services.Orchestration;

using Spondere.Client.Services.Pools;
using Spondere.Client.Services.Projections;
using Spondere.Client.Services.Runs;
using Spondere.Client.Services.Tape;
using Spondere.Client.Triggers;
using Spondere.Client.Config;
using Spondere.Core.Content;
using Spondere.Core.Crypto;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

using Spondere.Client.Engine.Runtime;
using Spondere.Client.Mcp;
using Spondere.Client.Registries;
using Spondere.Core.Policy;
using Spondere.Inference;
using Spondere.Nodes;
using Spondere.Nodes.Tools;
using Spondere.Nodes.Constants;
using Spondere.Nodes.ContextWindow;
using Spondere.Nodes.Inference;
using Spondere.Nodes.Logic;
using Spondere.Nodes.Loops;
using Spondere.Nodes.Operations;
using Spondere.Nodes.Triggers;
using Spondere.Nodes.Variables;
using Spondere.Tools;

namespace Spondere.Client;

/// <summary>The client's composition root: one place registers every service the process runs.</summary>
/// <remarks>
/// Program.cs calls the one entry point and never composes services itself. Each private method registers one
/// concern, so the registration list in the entry point reads as the process's shape.
/// </remarks>
internal static class ClientServiceCollectionExtensions
{
    /// <summary>Registers the client's services.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The client's configuration.</param>
    /// <returns>The service collection, for chaining. Never null.</returns>
    internal static void AddSpondereClient(this IServiceCollection services, ClientSettings settings, string dataRoot)
    {
        services.AddSingleton(settings);
        services.AddSingleton(new ClientDataLayout(dataRoot));

        AddAuth(services, settings);
        AddMcpOAuth(services);
        AddTransport(services, settings);
        AddRemoteProxies(services);
        AddEntityStores(services);
        AddPoolServices(services);
        AddSecretServices(services);
        AddProjectLocationServices(services);
        AddGate(services);
        AddPathPicker(services);
        AddLocalFileServices(services);
        AddPreferencesServices(services);
        AddTemplateBootstrap(services);
        AddStuckRunScan(services);
        AddConfigServices(services);
        AddProjectionInfrastructure(services);
        AddInference(services);
        AddRuntimeRegistries(services);
        AddRunService(services);
        AddMcp(services);
        AddNotifiers(services);
    }

    /// <summary>Registers the shared HTTP transport and the certificate pin every server connection validates against.</summary>
    /// <remarks>
    /// Every entity store and projection store routes through this one transport, which is registered as a singleton
    /// rather than built inside one service factory. The pin is registered here because this is where the client
    /// first reaches the server, and every later client-to-server client takes it from here rather than building one.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The client's configuration.</param>
    private static void AddTransport(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(sp => new CertificatePin(
            sp.GetRequiredService<ClientDataLayout>().CertPinPath));

        services.AddSingleton(sp => new ServerTransport(
            new HttpClient(ServerConnection.CreateHandler(
                sp.GetRequiredService<CertificatePin>(),
                settings.ServerUrl))
            { BaseAddress = new Uri(settings.ServerUrl) },
            () => sp.GetRequiredService<AuthService>().GetServerToken()));
    }

    /// <summary>Registers the server-backed entity stores and the entity service.</summary>
    /// <remarks>
    /// Client-scope pools live per device under the device root. The server scope is reached over the transport,
    /// so the client never reads or writes the server's data directory.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddEntityStores(IServiceCollection services)
    {
        services.AddSingleton<IEntityStore<Archetype>>(sp =>
            new RemoteEntityStore<Archetype>(sp.GetRequiredService<ServerTransport>(), "archetypes", a => a.Id));
        services.AddSingleton<IEntityStore<Instance>>(sp =>
            new RemoteEntityStore<Instance>(sp.GetRequiredService<ServerTransport>(), "instances", i => i.Id));
        services.AddSingleton<IEntityStore<Promoted>>(sp =>
            new RemoteEntityStore<Promoted>(sp.GetRequiredService<ServerTransport>(), "promoted", p => p.Id));
        services.AddSingleton<IEntityStore<Project>>(sp =>
            new RemoteEntityStore<Project>(sp.GetRequiredService<ServerTransport>(), "projects", p => p.Id));

        services.AddSingleton(sp =>
        {
            ServerTransport transport = sp.GetRequiredService<ServerTransport>();
            RemoteEventStreamService eventStreamService = new(transport);
            RemoteStreamFolders streamFolders = new(transport);
            RemoteSharingService sharing = new(transport);

            return new EntityService(
                sp.GetRequiredService<IEntityStore<Archetype>>(),
                sp.GetRequiredService<IEntityStore<Instance>>(),
                sp.GetRequiredService<IEntityStore<Promoted>>(),
                sp.GetRequiredService<IEntityStore<Project>>(),
                eventStreamService,
                streamFolders,
                sharing,
                () => sp.GetRequiredService<AuthService>().GetUserId());
        });

        services.AddSingleton(sp => new ArchetypeImportService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<NodeRegistry>(),
            sp.GetRequiredService<GraphTypeRegistry>(),
            sp.GetRequiredService<ProjectionDefinitionRegistry>()));
    }

    /// <summary>Registers the pool stores and the pool facade.</summary>
    /// <remarks>
    /// Client-scope pools live per device under the device root. The server scope is reached over the transport,
    /// so the client never reads or writes the server's data directory.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddPoolServices(IServiceCollection services)
    {
        services.AddSingleton(sp => new FilePoolStore(
            sp.GetRequiredService<ClientDataLayout>().PoolsRoot));

        services.AddSingleton(sp => new RemotePoolStore(
            sp.GetRequiredService<ServerTransport>()));

        services.AddSingleton(sp => new PoolService(
            sp.GetRequiredService<FilePoolStore>(),
            sp.GetRequiredService<RemotePoolStore>(),
            sp.GetRequiredService<GraphTypeRegistry>(),
            sp.GetRequiredService<SecretService>()));

        // A separate client so the probe never shares the inference dispatcher's redirect policy: a redirect
        // off the configured provider address gets the credential nowhere.
        services.AddSingleton(sp => new ProviderModelProbe(
            new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                Timeout = TimeSpan.FromSeconds(5),
            },
            sp.GetRequiredService<ILogger<ProviderModelProbe>>()));

        services.AddSingleton(sp => new RemoteProviderModelProbe(
            sp.GetRequiredService<ServerTransport>()));

        services.AddSingleton(sp => new ProviderModelService(
            sp.GetRequiredService<PoolService>(),
            sp.GetRequiredService<SecretService>(),
            sp.GetRequiredService<ProviderModelProbe>(),
            sp.GetRequiredService<RemoteProviderModelProbe>()));
    }

    /// <summary>Registers the credential stores and the facade that routes a read or write to the right scope.</summary>
    /// <remarks>
    /// The local store is sealed with the key the signed-in user's password derives, so it opens only while that
    /// user is signed in; the server store is reached over the transport.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddSecretServices(IServiceCollection services)
    {
        services.AddSingleton(sp => new FileSecretStore(
            sp.GetRequiredService<ClientDataLayout>().SecretsRoot));

        services.AddSingleton(sp => new ProtectedSecretStore(
            sp.GetRequiredService<FileSecretStore>(),
            () => sp.GetRequiredService<AuthService>().GetSessionKey()));

        services.AddSingleton(sp => new RemoteSecretStore(
            sp.GetRequiredService<ServerTransport>()));

        // The two credential stores are registered concretely, then routed by scope through one facade. Neither
        // is registered as ISecretStore: two implementations of one interface would make the dispatcher's
        // resolution order-dependent, and a credential written to the wrong host is the defect this prevents.
        services.AddSingleton(sp => new SecretService(
            sp.GetRequiredService<ProtectedSecretStore>(),
            sp.GetRequiredService<RemoteSecretStore>()));
    }

    /// <summary>Registers the project policy folder, the filesystem browser, and the path picker.</summary>
    /// <remarks>
    /// The policy folder holds a project's filesystem rules. It is a protected zone: the gate reads it as
    /// infrastructure and the UI writes it as user authority, and no instance reaches it.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddProjectLocationServices(IServiceCollection services)
    {
        services.AddSingleton<IPolicyStore<PathRule>>(sp => new FilePathPolicyStore(
            sp.GetRequiredService<ClientDataLayout>().PolicyRoot,
            () => sp.GetRequiredService<AuthService>().GetUserId()?.ToString()
                ?? throw new InvalidOperationException("A policy operation needs a signed-in user.")));

        services.AddSingleton<IPolicyStore<ToolRule>>(sp => new RemoteToolPolicyStore(
            sp.GetRequiredService<ServerTransport>()));

        services.AddSingleton(sp => new NodeProvidedToolPolicy(
            sp.GetRequiredService<IEntityStore<Instance>>(),
            sp.GetRequiredService<IEntityStore<Archetype>>(),
            sp.GetRequiredService<NodeRegistry>()));

        services.AddSingleton<IPolicyStore<DispatchRule>>(sp => new RemoteDispatchPolicyStore(
            sp.GetRequiredService<ServerTransport>()));

        services.AddSingleton(_ => new FileSystemBrowser());
        services.AddSingleton(sp => new ImageOptimizer(sp.GetRequiredService<ClientSettings>()));
        services.AddSingleton(sp => new FileContentReader(
            sp.GetRequiredService<ClientSettings>(),
            sp.GetRequiredService<ImageOptimizer>()));
        services.AddSingleton(sp => new AttachmentStager(
            sp.GetRequiredService<ClientSettings>(),
            sp.GetRequiredService<ClientDataLayout>()));

        services.AddSingleton<Func<Guid?>>(sp => () => sp.GetRequiredService<AuthService>().GetUserId());
    }

    /// <summary>Registers the gate, its evaluators, and the policy provider it reads through.</summary>
    /// <remarks>
    /// One evaluator per resource type registers at composition; a duplicate resource type fails here rather than
    /// at the first call that names it. The declarations lookup has no producer yet, so it finds nothing until the
    /// tool catalog lands. Project resolution and the policy provider are real: a stream resolves to its project
    /// reference, and the policy provider gathers the bundle from the layers that hold each section.
    /// <para>
    /// The path evaluator's two platform seams are chosen here, once, and no caller knows which implementation it
    /// holds. A platform that is not Windows, macOS, or Linux fails the composition.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddGate(IServiceCollection services)
    {
        services.AddSingleton<IPolicyProvider>(sp => new PolicyProvider(
            sp.GetRequiredService<IPolicyStore<PathRule>>(),
            sp.GetRequiredService<IPolicyStore<ToolRule>>(),
            sp.GetRequiredService<IPolicyStore<DispatchRule>>(),
            sp.GetRequiredService<ConfigService>(),
            sp.GetRequiredService<ClientDataLayout>(),
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<EventBusRegistry>(),
            sp.GetRequiredService<ToolRegistry>(),
            sp.GetRequiredService<NodeProvidedToolPolicy>(),
            sp.GetRequiredService<ILogger<PolicyProvider>>()));

        if (OperatingSystem.IsWindows())
            services.AddSingleton<IPathCanonicalizer, WindowsPathCanonicalizer>();
        else if (OperatingSystem.IsMacOS())
            services.AddSingleton<IPathCanonicalizer, MacPathCanonicalizer>();
        else if (OperatingSystem.IsLinux())
            services.AddSingleton<IPathCanonicalizer, LinuxPathCanonicalizer>();
        else
            throw new PlatformNotSupportedException("This platform has no path canonicalizer.");

        if (OperatingSystem.IsWindows())
            services.AddSingleton<INetworkPathClassifier, WindowsNetworkPathClassifier>();
        else if (OperatingSystem.IsMacOS())
            services.AddSingleton<INetworkPathClassifier, MacNetworkPathClassifier>();
        else if (OperatingSystem.IsLinux())
            services.AddSingleton<INetworkPathClassifier, LinuxNetworkPathClassifier>();
        else
            throw new PlatformNotSupportedException("This platform has no network path classifier.");

        services.AddSingleton<PathRuleMatcher>();

        services.AddSingleton<IGateHoldNotifier, GateHoldNotifier>();

        services.AddSingleton(sp => new GateCore(
            [
                new PathEvaluator(
                    sp.GetRequiredService<IPathCanonicalizer>(),
                    sp.GetRequiredService<PathRuleMatcher>(),
                    sp.GetRequiredService<INetworkPathClassifier>(),
                    sp.GetRequiredService<ClientSettings>()),
                new ToolEvaluator(),
                new InstanceEvaluator(sp.GetRequiredService<EntityService>()),
            ],
            sp.GetRequiredService<IPolicyProvider>(),
            () => sp.GetRequiredService<AuthService>().GetUserId(),
            async streamId => (await sp.GetRequiredService<EntityService>()
                .GetEventStreamAsync(streamId, CancellationToken.None))?.ProjectRef, // the seam carries no token, so the read runs uncancelled
            sp.GetRequiredService<IGateHoldNotifier>()));
        // The hub depends on the interface, not the concrete type.
        services.AddSingleton<IGate>(sp => sp.GetRequiredService<GateCore>());
        services.AddSingleton<IGateHoldResolver>(sp => sp.GetRequiredService<GateCore>());
        services.AddSingleton<Func<GateHoldResolution, CancellationToken, Task<bool>>>(
            sp => (resolution, ct) => sp.GetRequiredService<IGateHoldResolver>().ResolveHoldAsync(resolution, ct));
        services.AddSingleton<Func<string?, IReadOnlyList<GateHoldPayload>>>(
            sp => streamId => sp.GetRequiredService<IGateHoldNotifier>().GetPendingHolds(streamId));
        services.AddSingleton<Action<Guid>>(
            sp => requestId => sp.GetRequiredService<IGateHoldNotifier>().ClearHold(requestId));
    }

    /// <summary>Registers the path picker for this platform.</summary>
    /// <remarks>
    /// The operating system's own folder dialog is the only thing that can hand back an absolute path the gate can
    /// canonicalize and enforce, and it is the one part of location selection that differs per platform. The platform
    /// is therefore chosen here, once, and no caller knows which implementation it holds.
    /// <para>
    /// A platform with no picker gets <see cref="NoPathPicker"/>, which reports the dialog as unavailable and sends
    /// the caller to the in-browser picker. An unknown platform is therefore a fallback rather than a startup
    /// failure.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddPathPicker(IServiceCollection services)
    {
        if (OperatingSystem.IsWindows())
            services.AddSingleton<IPathPicker, WindowsPathPicker>();
        else if (OperatingSystem.IsMacOS())
            services.AddSingleton<IPathPicker, MacPathPicker>();
        else if (OperatingSystem.IsLinux())
            services.AddSingleton<IPathPicker, LinuxPathPicker>();
        else
            services.AddSingleton<IPathPicker, NoPathPicker>();
    }

    /// <summary>Registers the services that own local files.</summary>
    /// <remarks>The crash draft files and the editor layout live per device under the device root.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddLocalFileServices(IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            ClientDataLayout layout = sp.GetRequiredService<ClientDataLayout>();
            return new CrashDraftService(
                layout.DraftsRoot,
                layout.BackupsRoot,
                sp.GetRequiredService<ILogger<CrashDraftService>>());
        });

        services.AddSingleton(sp => new EditorLayoutService(
            sp.GetRequiredService<ClientDataLayout>().EditorLayoutFilePath,
            sp.GetRequiredService<ILogger<EditorLayoutService>>()));
    }

    /// <summary>Registers the client preferences service. The preferences file and the themes directory live per device under the device root.</summary>
    /// <param name="services">The service collection to add to.</param>
    private static void AddPreferencesServices(IServiceCollection services)
    {
        services.AddSingleton(sp => new ClientPreferencesService(
            sp.GetRequiredService<ClientDataLayout>().PreferencesFilePath,
            sp.GetRequiredService<ClientDataLayout>().ThemesRoot,
            sp.GetRequiredService<ILogger<ClientPreferencesService>>()));
    }

    /// <summary>Registers the service that creates the shipped templates after a sign-in.</summary>
    /// <remarks>Hosted rather than started inline, so it runs beside the host rather than in front of it.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddTemplateBootstrap(IServiceCollection services)
    {
        services.AddSingleton<TemplateShareReport>();
        services.AddHostedService<TemplateBootstrapper>();
    }

    /// <summary>Registers the stuck-run scan that runs once per sign-in.</summary>
    /// <remarks>Runs on the sign-in event, after the client is ready to serve requests; the sign-in itself never waits on it.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddStuckRunScan(IServiceCollection services)
        => services.AddHostedService<StuckRunScanner>();

    /// <summary>Registers the config service.</summary>
    /// <remarks>One service owns a stream's config end to end: the instance profile edits, the stream overrides, and the pipeline that resolves them.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddConfigServices(IServiceCollection services)
    {
        services.AddSingleton(sp => new ConfigService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<NodeRegistry>(),
            sp.GetRequiredService<GraphTypeRegistry>(),
            sp.GetRequiredService<PoolService>(),
            sp.GetRequiredService<ProjectionDefinitionRegistry>(),
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<EventBusRegistry>(),
            sp.GetRequiredService<ILogger<ConfigService>>()));
    }

    /// <summary>Registers the projection infrastructure: the server-backed stores, the caches, the bus registry, the definition registry, and the projection service.</summary>
    /// <remarks>The definition registry is the one place a projection id resolves to its definition, so the projection service and the validation path read the same registrations.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddProjectionInfrastructure(IServiceCollection services)
    {
        services.AddSingleton(_ =>
        {
            ProjectionDefinitionRegistry registry = new();
            registry.Register(
                ChatProjectionDefinition.ProjectionId,
                ChatProjectionDefinition.DisplayName,
                ChatProjectionDefinition.Create,
                ChatProjectionDefinition.Controls);
            registry.Register(
                EventsProjectionDefinition.ProjectionId,
                EventsProjectionDefinition.DisplayName,
                EventsProjectionDefinition.Create,
                EventsProjectionDefinition.Controls);
            return registry;
        });

        services.AddSingleton(sp => new RemoteContentStore(sp.GetRequiredService<ServerTransport>()));
        services.AddSingleton(sp => new RemoteEventStreamStore(sp.GetRequiredService<ServerTransport>()));
        services.AddSingleton<IContentStore>(sp => sp.GetRequiredService<RemoteContentStore>());
        services.AddSingleton<IEventStreamStore>(sp => sp.GetRequiredService<RemoteEventStreamStore>());
        services.AddSingleton(sp => new EventBusRegistry(sp.GetRequiredService<IEventStreamStore>(), sp.GetRequiredService<ILoggerFactory>()));
        services.AddSingleton(sp => new StateCache(
            sp.GetRequiredService<ClientDataLayout>().CacheRoot,
            sp.GetRequiredService<ILogger<StateCache>>()));
        services.AddSingleton(sp => new ContentCacheService(
            sp.GetRequiredService<IContentStore>(),
            sp.GetRequiredService<ClientDataLayout>().ContentCacheRoot,
            sp.GetRequiredService<ILogger<ContentCacheService>>(),
            sp.GetRequiredService<ClientSettings>().MaxContentCacheMemoryEntries,
            sp.GetRequiredService<ClientSettings>().MaxContentCacheMemoryBytes));

        services.AddSingleton(sp => new ProjectionService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<ProjectionDefinitionRegistry>(),
            sp.GetRequiredService<EventBusRegistry>(),
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<StateCache>(),
            sp.GetRequiredService<ContentCacheService>(),
            sp.GetRequiredService<ILogger<ProjectionService>>()));

        services.AddSingleton(sp => new TapeQueryService(
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<ILogger<TapeQueryService>>()));
    }

    /// <summary>Registers the inference dispatchers and the routing dispatcher that fronts them.</summary>
    /// <remarks>
    /// The endpoint is per-request data now, so no dispatcher carries one. The local dispatcher sends to the
    /// endpoint the reference names in this process; the server dispatcher posts to the server, which resolves
    /// the same reference against its own pool and credential store. One router reads the reference's scope and
    /// picks between them.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddInference(IServiceCollection services)
    {
        services.AddSingleton<IInferenceAdapterRegistry>(sp =>
        {
            InferenceAdapterRegistry registry = new();
            registry.Register("oai-v1-chat-completions", new OpenAIAdapter(sp.GetRequiredService<ILogger<OpenAIAdapter>>()));
            registry.Register("oai-v1-responses", new OpenAIResponsesAdapter(sp.GetRequiredService<ILogger<OpenAIResponsesAdapter>>(), ResponsesApiProfile.Standard));
            return registry;
        });

        // The in-process dispatcher reads local credentials only: RoutingDispatcher sends server-scope references
        // to the server, which dispatches with its own credential. The local store is handed over directly, so no
        // server round trip can happen on the local path.
        services.AddSingleton(sp => new InferenceDispatcher(
            new HttpClient(),
            sp.GetRequiredService<IInferenceAdapterRegistry>(),
            sp.GetRequiredService<ProtectedSecretStore>(),
            sp.GetRequiredService<ILogger<InferenceDispatcher>>(),
            sp.GetRequiredService<ClientDataLayout>().DumpsRoot));

        // The server dispatcher reaches the server over the same connection the transport does, pin included: a
        // credential-bearing call is the last one that should trust a certificate on its own terms.
        services.AddSingleton(sp => new RemoteInferenceDispatcher(
            new HttpClient(ServerConnection.CreateHandler(
                sp.GetRequiredService<CertificatePin>(),
                sp.GetRequiredService<ClientSettings>().ServerUrl)),
            sp.GetRequiredService<ClientSettings>().ServerUrl,
            () => sp.GetRequiredService<AuthService>().GetServerToken()));

        services.AddSingleton<IInferenceDispatcher>(sp => new RoutingDispatcher(
            sp.GetRequiredService<InferenceDispatcher>(),
            sp.GetRequiredService<RemoteInferenceDispatcher>()));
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
        services.AddSingleton(_ =>
        {
            NodeRegistry nodeRegistry = new();
            nodeRegistry.Register(new TriggerNode());
            nodeRegistry.Register(new StringTriggerNode());
            nodeRegistry.Register(new CompoundTriggerNode());
            nodeRegistry.Register(new PreRunCompletedTriggerNode());
            nodeRegistry.Register(new PreRunAbortedTriggerNode());
            nodeRegistry.Register(new LlmNode());
            nodeRegistry.Register(new ContextWindowBuilderNode());
            nodeRegistry.Register(new ContextSizeNode());
            nodeRegistry.Register(new StampSeqsNode());
            nodeRegistry.Register(new CompactionNode());
            nodeRegistry.Register(new InstructionAppendNode());
            nodeRegistry.Register(new ContextManagementConfigNode());
            nodeRegistry.Register(new ContextThresholdsNode());
            nodeRegistry.Register(new RemoveImagesNode());
            nodeRegistry.Register(new RemoveTokensNode());
            nodeRegistry.Register(new ContextFanInNode());
            nodeRegistry.Register(new ContextBranchNode());
            nodeRegistry.Register(new StringFanInNode());
            nodeRegistry.Register(new ContextGateNode());
            nodeRegistry.Register(new SupersedeNode());
            nodeRegistry.Register(new DirectiveMergeNode());
            nodeRegistry.Register(new RequestBuilderNode());
            nodeRegistry.Register(new LoopEntry());
            nodeRegistry.Register(new LoopExit());
            nodeRegistry.Register(new ActivationGateNode());
            nodeRegistry.Register(new BoolOrNode());
            nodeRegistry.Register(new BoolAndNode());
            nodeRegistry.Register(new BoolInvertNode());
            nodeRegistry.Register(new BoolFanInNode());
            nodeRegistry.Register(new IntervalGateNode());
            nodeRegistry.Register(new BoolConstant());
            nodeRegistry.Register(new WriteStringVariable());
            nodeRegistry.Register(new WriteIntVariable());
            nodeRegistry.Register(new WriteBoolVariable());
            nodeRegistry.Register(new ReadStringVariable());
            nodeRegistry.Register(new ReadIntVariable());
            nodeRegistry.Register(new ReadBoolVariable());
            nodeRegistry.Register(new ToolCallNode());
            nodeRegistry.Register(new SupersedeToolNode());
            nodeRegistry.Register(new StringConstant());
            nodeRegistry.Register(new FileReader());
            nodeRegistry.Register(new SystemPromptComposer());
            nodeRegistry.Register(new StringComposer());
            return nodeRegistry;
        });

        services.AddSingleton(_ =>
        {
            GraphTypeRegistry graphTypeRegistry = new();

            graphTypeRegistry.Register<ModelRef>();
            graphTypeRegistry.Register<EndpointRef>();
            graphTypeRegistry.Register<ProviderRef>();
            graphTypeRegistry.Register<SystemPrompt>();
            graphTypeRegistry.Register<UserMessage>();
            graphTypeRegistry.Register<InferenceResult>();
            graphTypeRegistry.Register<LlmContext>();
            graphTypeRegistry.Register<SupersedeTargetingDirective>();
            graphTypeRegistry.Register<LlmInferenceRequest>();
            graphTypeRegistry.Register<InferenceParameters>();
            graphTypeRegistry.Register<BoolFlag>();
            graphTypeRegistry.Register<TriggerRef>();
            graphTypeRegistry.Register<StringValue>();
            graphTypeRegistry.Register<ToolChoice>();
            graphTypeRegistry.Register<FilePathRef>();
            graphTypeRegistry.Register<IntValue>();
            graphTypeRegistry.Register<ActivationSignal>();
            graphTypeRegistry.Register<VariableName>();

            graphTypeRegistry.RegisterValidator<ModelRef>(new ModelPoolTypeDefinition());
            graphTypeRegistry.RegisterValidator<EndpointRef>(new EndpointPoolTypeDefinition());
            graphTypeRegistry.RegisterValidator<ProviderRef>(new ProviderPoolTypeDefinition());
            graphTypeRegistry.RegisterValidator<TriggerRef>(new TriggerRefPoolTypeDefinition());
            graphTypeRegistry.RegisterValidator<StringValue>(new StringValuePoolTypeDefinition());
            graphTypeRegistry.RegisterValidator<SystemPrompt>(new SystemPromptPoolTypeDefinition());
            graphTypeRegistry.RegisterValidator<FilePathRef>(new FilePathRefPoolTypeDefinition());
            return graphTypeRegistry;
        });

        services.AddSingleton(sp =>
        {
            NodeCapabilityRegistry nodeCapabilityRegistry = new();

            IInferenceDispatcher dispatcher = sp.GetRequiredService<IInferenceDispatcher>();
            nodeCapabilityRegistry.RegisterApplication(dispatcher);

            nodeCapabilityRegistry.RegisterNode<IContentStream>(
                (run, node) => new ContentStream(node.NodeId, node.NodeType, run.RunId));

            nodeCapabilityRegistry.RegisterRun<IRunControl>(
                run => new RunControlProvider(run));

            IEventStreamStore eventStreamStore = sp.GetRequiredService<IEventStreamStore>();
            IContentStore contentStore = sp.GetRequiredService<IContentStore>();
            nodeCapabilityRegistry.RegisterRun<IEventStreamAccess>(
                run => new EventStreamAccess(run.StreamId, eventStreamStore, contentStore));

            IPolicyProvider policyProvider = sp.GetRequiredService<IPolicyProvider>();
            ToolRegistry toolRegistry = sp.GetRequiredService<ToolRegistry>();
            nodeCapabilityRegistry.RegisterRun<IToolListProvider>(
                run => new ToolListProvider(run.StreamId, policyProvider, toolRegistry));

            nodeCapabilityRegistry.RegisterRun<IToolExecution>(run => new ToolExecutionService(
                sp.GetRequiredService<GateCore>(),
                sp.GetRequiredService<ToolRegistry>(),
                run.StreamId,
                run.RunId.ToString(),
                sp.GetRequiredService<ClientSettings>(),
                sp.GetRequiredService<IInstanceOrchestrator>()));

            return nodeCapabilityRegistry;
        });

        services.AddSingleton(_ => new TriggerRouter());

        services.AddSingleton(sp =>
        {
            ToolRegistry toolRegistry = new();
            toolRegistry.Register(new ReadTextFileTool(sp.GetRequiredService<ClientSettings>().ReadTextFileIncludeLineNumbers));
            toolRegistry.Register(new WriteTextFileTool());
            toolRegistry.Register(new CopyFileTool());
            toolRegistry.Register(new MoveFileTool());
            toolRegistry.Register(new CreateDirectoryTool());
            toolRegistry.Register(new ListPathTool());
            toolRegistry.Register(new SearchFilesystemTool(sp.GetRequiredService<ClientSettings>().MaxSearchResults));
            toolRegistry.Register(new SearchTextTool(
                sp.GetRequiredService<ClientSettings>().MaxSearchResults,
                sp.GetRequiredService<ClientSettings>().MaxMatchesPerFile,
                sp.GetRequiredService<ClientSettings>().SearchMatchWindow));
            toolRegistry.Register(new DeleteFileTool());
            toolRegistry.Register(new ReplaceTextTool(sp.GetRequiredService<ClientSettings>().ReplaceTextMaxFileSizeBytes));
            toolRegistry.Register(new ViewImageTool(sp.GetRequiredService<ClientSettings>().MaxAttachmentFileSizeBytes));
            toolRegistry.Register(new DotnetBuildTool());
            toolRegistry.Register(new NpmRunBuildTool());
            toolRegistry.Register(new DispatchTool());
            toolRegistry.Register(new SupersedeContextTool());
            return toolRegistry;
        });
    }

    /// <summary>Registers the MCP OAuth service. The scheme itself is registered where authentication is configured.</summary>
    /// <param name="services">The service collection to add to.</param>
    private static void AddMcpOAuth(IServiceCollection services)
    {
        services.AddHttpClient<McpOAuthService>();
    }

    /// <summary>Registers the auth services: the session tokens, the server auth client, and the service that holds the key material.</summary>
    /// <remarks>
    /// The auth client reaches the server's auth routes, which are the only routes reachable before a server token
    /// exists. It shares the pinned connection: these calls carry the password, so they are the ones that must not
    /// reach an unverified server.
    /// </remarks>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="settings">The client's configuration.</param>
    private static void AddAuth(IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton<SessionTokenProvider>();
        services.AddSingleton(sp => new PairingClient(sp.GetRequiredService<CertificatePin>()));
        services.AddSingleton(sp => new AuthClient(
            new HttpClient(ServerConnection.CreateHandler(
                sp.GetRequiredService<CertificatePin>(),
                settings.ServerUrl)),
            settings.ServerUrl));
        services.AddSingleton(sp => new VaultKeyFile(sp.GetRequiredService<ClientDataLayout>().VaultKeyPath));
        services.AddSingleton(sp => new AuthService(
            sp.GetRequiredService<AuthClient>(),
            sp.GetRequiredService<SessionTokenProvider>(),
            sp.GetRequiredService<VaultKeyFile>(),
            sp.GetRequiredService<ServerTransport>(),
            sp.GetRequiredService<ILogger<AuthService>>()));
    }

    /// <summary>Registers the proxies the browser-facing hubs call into: one per server-route family.</summary>
    /// <remarks>The proxies carry no logic beyond their route; the server enforces authorization and validation.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddRemoteProxies(IServiceCollection services)
    {
        services.AddSingleton(sp => new AdminClient(sp.GetRequiredService<ServerTransport>()));
        services.AddSingleton(sp => new UserClient(sp.GetRequiredService<ServerTransport>()));
        services.AddSingleton(sp => new UserDirectoryClient(sp.GetRequiredService<ServerTransport>()));
    }

    /// <summary>Registers the MCP server stores and the client manager.</summary>
    /// <param name="services">The service collection to add to.</param>
    private static void AddMcp(IServiceCollection services)
    {
        // Entity stores for MCP definitions, backed by the server over HTTP.
        services.AddSingleton(sp =>
        {
            ServerTransport transport = sp.GetRequiredService<ServerTransport>();
            return new RemoteEntityStore<McpServerDefinition>(transport, "mcp-servers", s => s.Id);
        });
        services.AddSingleton<IEntityStore<McpServerDefinition>>(sp => sp.GetRequiredService<RemoteEntityStore<McpServerDefinition>>());

        services.AddSingleton(sp =>
        {
            ServerTransport transport = sp.GetRequiredService<ServerTransport>();
            return new RemoteEntityStore<McpToolDefinition>(transport, "mcp-tools", t => t.Id);
        });
        services.AddSingleton<IEntityStore<McpToolDefinition>>(sp => sp.GetRequiredService<RemoteEntityStore<McpToolDefinition>>());

        // The MCP client manager - owns transport lifecycle and tool registration.
        services.AddSingleton<McpClientManager>(sp => new McpClientManager(
            sp.GetRequiredService<AuthService>(),
            sp.GetRequiredService<IEntityStore<McpServerDefinition>>(),
            sp.GetRequiredService<IEntityStore<McpToolDefinition>>(),
            sp.GetRequiredService<ToolRegistry>(),
            sp.GetRequiredService<SecretService>(),
            sp.GetRequiredService<ClientSettings>(),
            sp.GetRequiredService<ImageOptimizer>(),
            sp.GetRequiredService<ILoggerFactory>(),
            sp.GetRequiredService<ILogger<McpClientManager>>()));
        services.AddHostedService<McpClientManager>(sp => sp.GetRequiredService<McpClientManager>());
    }

    /// <summary>Registers the notifiers that bridge service events to hub push.</summary>
    /// <param name="services">The service collection to add to.</param>
    private static void AddNotifiers(IServiceCollection services)
    {
        services.AddSingleton<StreamNotifier>();
        services.AddSingleton<EntityNotifier>();
        services.AddSingleton<RunNotifier>();
    }

    /// <summary>Registers the run service and the graph runtime factory.</summary>
    /// <remarks>One instance manages every stream's runtime. The infrastructure registries are composed by the registration methods above and injected here.</remarks>
    /// <param name="services">The service collection to add to.</param>
    private static void AddRunService(IServiceCollection services)
    {
        services.AddSingleton(sp => new GraphRuntimeFactory(
            sp.GetRequiredService<NodeRegistry>(),
            sp.GetRequiredService<NodeCapabilityRegistry>(),
            sp.GetRequiredService<IContentStore>(),
            sp.GetRequiredService<ProjectionService>(),
            sp.GetRequiredService<ILoggerFactory>()));

        services.AddSingleton(sp => new RunService(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<ProjectionDefinitionRegistry>(),
            sp.GetRequiredService<EventBusRegistry>(),
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<IContentStore>(),
            sp.GetRequiredService<NodeRegistry>(),
            sp.GetRequiredService<GraphTypeRegistry>(),
            sp.GetRequiredService<TriggerRouter>(),
            sp.GetRequiredService<ConfigService>(),
            sp.GetRequiredService<GraphRuntimeFactory>(),
            sp.GetRequiredService<IGate>(),
            sp.GetRequiredService<ILogger<RunService>>()));

        // The dispatch orchestrator is application-scope: one tally of open dispatch cycles for the process.
        services.AddSingleton<IInstanceOrchestrator>(sp => new InstanceOrchestrator(
            sp.GetRequiredService<EntityService>(),
            sp.GetRequiredService<RunService>(),
            sp.GetRequiredService<IPolicyStore<DispatchRule>>(),
            sp.GetRequiredService<IEventStreamStore>(),
            sp.GetRequiredService<IContentStore>(),
            sp.GetRequiredService<EventBusRegistry>(),
            sp.GetRequiredService<ILogger<InstanceOrchestrator>>()));
    }
}
