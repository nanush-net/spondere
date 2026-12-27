using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Pools;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Bootstrap;

/// <summary>Creates what a new user starts with on a first run.</summary>
/// <remarks>
/// Creates the default project, the shipped pools, then the shipped templates. Each step is content-idempotent.
/// The project is per user; the pools are server-wide. The shipped templates are created once, by the first
/// admin, and the caller publishes what was created here so every user sees them.
/// Steps run through the same paths a user action takes.
/// A template archetype carries no graph hash; the client stores an empty validation hash and the runtime build validates the graph in full.
/// A template profile saves unvalidated; a missing model fails at stream start.
/// Template archetypes and instances carry their stable ids, and an instance names its archetype by id, so the seed does not depend on file naming.
/// Template loading reports the bundles it created (an archetype plus its instances) so the caller can share them.
/// A bundle whose instance fails ships without the instance; the failure is reported instead.
/// </remarks>
internal static class TemplateBootLoader
{
    private const int MaxServerAttempts = 20;
    private static readonly TimeSpan ServerRetryDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>Creates the shipped pools when the server holds none.</summary>
    /// <remarks>
    /// All-or-nothing: when any server pool exists, no pool is created.
    /// The server mints the pool ids. Entry ids are kept as shipped.
    /// A pool without a directory ships empty.
    /// An entry file that does not parse is logged and skipped; the remaining pools are still created.
    /// </remarks>
    /// <param name="poolService">The facade that creates pools and entries.</param>
    /// <param name="templatesRoot">Directory the template files live under.</param>
    /// <param name="logger">Logger for the bootstrap outcome.</param>
    /// <param name="cancellationToken">Cancels the bootstrap.</param>
    /// <exception cref="HttpRequestException">The server is unreachable mid-creation. The next sign-in retries.</exception>
    /// <exception cref="InvalidOperationException">The pool facade rejects a pool name or an entry.</exception>
    internal static async Task EnsurePoolsAsync(
        PoolService poolService,
        string templatesRoot,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        string poolsRoot = Path.Combine(templatesRoot, "pools");
        string registryPath = Path.Combine(poolsRoot, "pools.json");

        if (!File.Exists(registryPath))
        {
            logger.LogWarning("Pool templates not found: {RegistryPath}", registryPath);
            return;
        }

        bool? anyPools = await TryServerQueryAsync(
            async ct => (await poolService.ListAllPoolsAsync(ComponentScope.Server, ct)).Count > 0,
            logger,
            cancellationToken);

        if (anyPools is null)
        {
            logger.LogError("Spondere server unreachable; skipping pool bootstrap");
            return;
        }

        if (anyPools.Value)
        {
            logger.LogDebug("Server pools already exist; skipping pool bootstrap");
            return;
        }

        List<TemplatePool>? templates;
        try
        {
            templates = JsonSerializer.Deserialize<List<TemplatePool>>(
                await File.ReadAllTextAsync(registryPath, cancellationToken), SpondereJson.Options);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Pool templates at {RegistryPath} did not parse; skipping pool bootstrap", registryPath);
            return;
        }

        if (templates is null)
        {
            logger.LogError("Pool templates at {RegistryPath} did not parse; skipping pool bootstrap", registryPath);
            return;
        }

        foreach (TemplatePool template in templates)
        {
            PoolDescriptor created = await poolService.CreatePoolAsync(
                template.TypeName, template.ComponentScope, template.Name, cancellationToken);

            int entryCount = 0;
            if (template.Directory is not null)
            {
                string entriesRoot = Path.Combine(poolsRoot, template.Directory);
                if (Directory.Exists(entriesRoot))
                {
                    foreach (string entryPath in Directory.EnumerateFiles(entriesRoot, "*.json")
                                 .OrderBy(p => p, StringComparer.Ordinal))
                    {
                        PoolEntry? entry;
                        try
                        {
                            entry = JsonSerializer.Deserialize<PoolEntry>(
                                await File.ReadAllTextAsync(entryPath, cancellationToken), SpondereJson.Options);
                        }
                        catch (JsonException ex)
                        {
                            logger.LogError(ex, "Pool entry file {EntryPath} did not parse; skipping it", entryPath);
                            continue;
                        }

                        if (entry is null)
                        {
                            logger.LogError("Pool entry file {EntryPath} did not parse; skipping it", entryPath);
                            continue;
                        }

                        await poolService.AddEntryAsync(created.Id, entry, cancellationToken);
                        entryCount++;
                    }
                }
            }

            logger.LogInformation(
                "Bootstrapped pool {PoolName} ({PoolId}) with {EntryCount} entries",
                created.Name, created.Id, entryCount);
        }
    }

    /// <summary>Loads the templates when none are loaded yet.</summary>
    /// <remarks>
    /// Does nothing when the templates directory is absent or an archetype already exists. The client reaches the
    /// server over HTTP and the two processes can start together, so the first store call waits for the server
    /// within a bounded window; when the server stays unreachable the client keeps running and the templates
    /// load on a later start. Archetypes load before instances; an instance that cannot be created is reported
    /// as a failure and its archetype still ships.
    /// </remarks>
    /// <param name="entityService">The service that creates the entities.</param>
    /// <param name="templatesRoot">Directory the template files live under.</param>
    /// <param name="logger">Logger for the bootstrap outcome.</param>
    /// <param name="cancellationToken">Cancels the bootstrap.</param>
    /// <returns>The bundles created this run, one per archetype file, and the templates that failed. The caller shares the bundles and reports the failures. A bundle whose instance failed still ships.</returns>
    internal static async Task<TemplateSeedResult> EnsureTemplatesAsync(
        EntityService entityService,
        string templatesRoot,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        List<TemplateSeed> seeds = [];
        List<TemplateShareFailure> failures = [];

        if (!Directory.Exists(templatesRoot))
        {
            logger.LogWarning("Templates directory not found: {TemplatesRoot}", templatesRoot);
            return new TemplateSeedResult([], failures);
        }

        bool? anyArchetypes = await AnyArchetypesAsync(entityService, logger, cancellationToken);
        if (anyArchetypes is null)
        {
            logger.LogError("Spondere server unreachable; skipping first-run template bootstrap");
            return new TemplateSeedResult([], failures);
        }

        if (anyArchetypes.Value)
        {
            logger.LogDebug("Templates already loaded; skipping first-run bootstrap");
            return new TemplateSeedResult([], failures);
        }

        bool serverLost = false;

        // Archetypes first: an instance wires to its archetype by the id the template ships, not by filename.
        foreach (string archetypePath in Directory.EnumerateFiles(templatesRoot, "*-archetype.json")
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            string baseName = Path.GetFileName(archetypePath)[..^"-archetype.json".Length];

            try
            {
                TemplateSeed? seed = await LoadArchetypeTemplateAsync(
                    archetypePath,
                    entityService,
                    logger,
                    failures,
                    cancellationToken);

                if (seed is not null)
                    seeds.Add(seed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A server that went away stops the seed; anything else only skips this template.
                if (RecordTemplateFailure(failures, logger, baseName, ex, "archetype"))
                {
                    serverLost = true;
                    break;
                }
            }
        }

        Dictionary<string, TemplateSeed> seedsByArchetypeId = seeds.ToDictionary(
            seed => seed.ArchetypeId, StringComparer.Ordinal);

        if (!serverLost)
        {
            foreach (string instancePath in Directory.EnumerateFiles(templatesRoot, "*-instance.json")
                         .OrderBy(p => p, StringComparer.Ordinal))
            {
                string baseName = Path.GetFileName(instancePath)[..^"-instance.json".Length];

                try
                {
                    await LoadInstanceTemplateAsync(
                        instancePath,
                        seedsByArchetypeId,
                        entityService,
                        logger,
                        failures,
                        cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (RecordTemplateFailure(failures, logger, baseName, ex, "instance"))
                        break;
                }
            }
        }

        List<TemplateBundle> bundles = seeds
            .Select(seed => new TemplateBundle(seed.ArchetypeId, seed.Name, seed.InstanceIds))
            .ToList();

        return new TemplateSeedResult(bundles, failures);
    }

    /// <summary>Logs and records a template that failed to seed.</summary>
    /// <remarks>
    /// Answers whether the server went away, which stops the rest of the seed; any other failure only skips
    /// the one template and the caller goes on.
    /// </remarks>
    /// <param name="failures">Collects the failure for the caller to report.</param>
    /// <param name="logger">Logger for the failure.</param>
    /// <param name="baseName">The template's file base name, used as the failure's identity.</param>
    /// <param name="exception">The failure to log.</param>
    /// <param name="entityLabel">The kind of template that failed: "archetype" or "instance".</param>
    /// <returns>True when the server went away; false when only this template failed.</returns>
    private static bool RecordTemplateFailure(
        List<TemplateShareFailure> failures,
        ILogger logger,
        string baseName,
        Exception exception,
        string entityLabel)
    {
        if (exception is HttpRequestException)
        {
            logger.LogError(exception, "Template bootstrap stopped partway; sharing what was created this run");
            failures.Add(new TemplateShareFailure(baseName, $"The {entityLabel} could not be created because the server could not be reached."));
            return true;
        }

        logger.LogError(exception, "Template {BaseName} failed and was skipped", baseName);
        failures.Add(new TemplateShareFailure(baseName, $"The {entityLabel} could not be created."));
        return false;
    }

    /// <summary>Creates the default project when the user has none.</summary>
    /// <param name="entityService">The service that lists and creates projects.</param>
    /// <param name="logger">Logger for the wait and the create.</param>
    /// <param name="cancellationToken">Cancels the bootstrap.</param>
    internal static async Task EnsureDefaultProjectAsync(
        EntityService entityService,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        bool? anyProjects = await TryServerQueryAsync(
            async ct => (await entityService.ListProjectsAsync(ct)) is { Count: > 0 },
            logger,
            cancellationToken);

        if (anyProjects is null)
        {
            logger.LogError("Spondere server unreachable; skipping default project bootstrap");
            return;
        }

        if (anyProjects.Value)
            return;

        await entityService.CreateProjectAsync(
            "Default Project",
            cancellationToken);

        logger.LogInformation("Bootstrapped the default project");
    }

    /// <summary>Answers a server query within the bounded startup window.</summary>
    /// <remarks>
    /// Retries while the server is unreachable up to the attempt ceiling, then reports null so the caller skips
    /// its bootstrap rather than failing it.
    /// </remarks>
    /// <param name="query">The existence question to ask the server.</param>
    /// <param name="logger">Logger for the retry attempts.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The answer, or null when the server stayed unreachable within the window.</returns>
    private static async Task<bool?> TryServerQueryAsync(
        Func<CancellationToken, Task<bool>> query,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await query(cancellationToken);
            }
            catch (HttpRequestException) when (attempt < MaxServerAttempts)
            {
                logger.LogInformation("Waiting for Spondere server (attempt {Attempt})", attempt);
                await Task.Delay(ServerRetryDelay, cancellationToken);
            }
            catch (HttpRequestException)
            {
                return null;
            }
        }
    }

    /// <summary>Reports whether any archetype exists.</summary>
    /// <remarks>Idempotency is decided by the store's contents, not by a flag file.</remarks>
    /// <param name="entityService">The service to query.</param>
    /// <param name="logger">Logger for the retry attempts.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>Whether an archetype exists, or null when the server stayed unreachable within the bounded window.</returns>
    private static Task<bool?> AnyArchetypesAsync(
        EntityService entityService,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        return TryServerQueryAsync(
            async ct => (await entityService.ListArchetypesAsync(ct)) is { Count: > 0 },
            logger,
            cancellationToken);
    }

    /// <summary>Loads one archetype template and creates the archetype.</summary>
    /// <remarks>
    /// The archetype goes through the same create path the UI uses, so nothing is bypassed. The graph saves
    /// unvalidated by design: the archetype stores an empty validation hash, so the runtime build validates it
    /// in full, and a missing model fails at stream start rather than here.
    /// </remarks>
    /// <param name="archetypePath">Path of the template's archetype file.</param>
    /// <param name="entityService">The service that creates the entities.</param>
    /// <param name="logger">Logger for the template outcome.</param>
    /// <param name="failures">Collects the templates that failed to load, for the caller to report.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The seed for the created archetype, or null when the template failed and was recorded in <paramref name="failures"/>.</returns>
    private static async Task<TemplateSeed?> LoadArchetypeTemplateAsync(
        string archetypePath,
        EntityService entityService,
        ILogger logger,
        List<TemplateShareFailure> failures,
        CancellationToken cancellationToken)
    {
        string baseName = Path.GetFileName(archetypePath)[..^"-archetype.json".Length];

        TemplateArchetype? templateArchetype = JsonSerializer.Deserialize<TemplateArchetype>(
            await File.ReadAllTextAsync(archetypePath, cancellationToken), SpondereJson.Options);

        if (templateArchetype is null
            || string.IsNullOrWhiteSpace(templateArchetype.Id)
            || templateArchetype.Graph is null
            || templateArchetype.Graph.Nodes is null
            || templateArchetype.Graph.Edges is null
            || templateArchetype.Layout is null)
        {
            logger.LogError("Template {BaseName}: archetype file did not parse or is missing its id, graph, or layout", baseName);
            failures.Add(new TemplateShareFailure(baseName, "The template file could not be read, so the template was not created or shared."));
            return null;
        }

        ArchetypeGraph graph = new(
            templateArchetype.Graph.Nodes,
            templateArchetype.Graph.Edges,
            string.Empty,
            templateArchetype.Graph.Variables);

        Archetype archetype = await entityService.CreateArchetypeAsync(
            new Archetype(
                templateArchetype.Id,
                templateArchetype.Name,
                graph,
                templateArchetype.Layout,
                string.Empty,
                templateArchetype.Projections,
                templateArchetype.ControlTriggerBindings,
                templateArchetype.EntryNodeId,
                templateArchetype.Notes),
            cancellationToken);

        string bundleName = archetype.Name ?? baseName;

        logger.LogInformation(
            "Bootstrapped template {BaseName}: archetype {ArchetypeId}",
            baseName, archetype.Id);

        return new TemplateSeed(archetype.Id, bundleName);
    }

    /// <summary>Loads one instance template and creates the instance on its archetype.</summary>
    /// <remarks>
    /// The instance is created with the id the template ships and is promoted, same as before. The archetype is
    /// resolved by the id the instance file carries in archetype_ref; an instance whose archetype was not created
    /// this run is refused, because the archetype does not exist. The archetype bundle the instance belongs to is
    /// still shared; only the instance is missing.
    /// </remarks>
    /// <param name="instancePath">Path of the template's instance file.</param>
    /// <param name="seedsByArchetypeId">The archetypes created this run, keyed by archetype id.</param>
    /// <param name="entityService">The service that creates the entities.</param>
    /// <param name="logger">Logger for the template outcome.</param>
    /// <param name="failures">Collects the templates that failed to load, for the caller to report.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    private static async Task LoadInstanceTemplateAsync(
        string instancePath,
        Dictionary<string, TemplateSeed> seedsByArchetypeId,
        EntityService entityService,
        ILogger logger,
        List<TemplateShareFailure> failures,
        CancellationToken cancellationToken)
    {
        string baseName = Path.GetFileName(instancePath)[..^"-instance.json".Length];

        TemplateInstance? templateInstance = JsonSerializer.Deserialize<TemplateInstance>(
            await File.ReadAllTextAsync(instancePath, cancellationToken), SpondereJson.Options);

        if (templateInstance is null
            || string.IsNullOrWhiteSpace(templateInstance.Id)
            || string.IsNullOrWhiteSpace(templateInstance.ArchetypeRef)
            || templateInstance.Profile is null)
        {
            logger.LogError("Template {BaseName}: instance file did not parse or is missing its id, archetype_ref, or profile", baseName);
            failures.Add(new TemplateShareFailure(baseName, "The instance file could not be read, so the instance was not created."));
            return;
        }

        if (!seedsByArchetypeId.TryGetValue(templateInstance.ArchetypeRef, out TemplateSeed? seed))
        {
            logger.LogError(
                "Template {BaseName}: instance names archetype {ArchetypeRef}, which was not created this run; the instance was not created",
                baseName, templateInstance.ArchetypeRef);
            failures.Add(new TemplateShareFailure(baseName, "The instance file names an archetype that is not part of this bootstrap run, so the instance was not created."));
            return;
        }

        Instance instance = await entityService.CreateInstanceAsync(
            new Instance(
                templateInstance.Id,
                templateInstance.Name,
                templateInstance.ArchetypeRef,
                templateInstance.Profile,
                isPublic: false,
                templateInstance.Description,
                category: null,
                tags: []),
            cancellationToken);

        await entityService.CreatePromotedAsync(instance.Id, cancellationToken);

        seed.InstanceIds.Add(instance.Id);

        logger.LogInformation(
            "Bootstrapped template {BaseName}: instance {InstanceId}",
            baseName, instance.Id);
    }

    /// <summary>A template bundle created during this run: an archetype and the instances created with it.</summary>
    /// <param name="ArchetypeId">Id of the created archetype.</param>
    /// <param name="Name">The archetype's display name, for reporting.</param>
    /// <param name="InstanceIds">Ids of the instances created with the archetype, possibly empty.</param>
    internal readonly record struct TemplateBundle(string ArchetypeId, string Name, IReadOnlyList<string> InstanceIds);

    /// <summary>What one bootstrap run produced: the bundles created, one per template, and the templates that failed.</summary>
    /// <param name="Bundles">The bundles to share, in template order.</param>
    /// <param name="Failures">The templates that failed to load and could not be shared, in template order.</param>
    internal sealed record TemplateSeedResult(IReadOnlyList<TemplateBundle> Bundles, IReadOnlyList<TemplateShareFailure> Failures);

    /// <summary>A pool template's registry entry.</summary>
    /// <param name="Name">The pool's display name.</param>
    /// <param name="TypeName">The type name the pool holds entries for.</param>
    /// <param name="ComponentScope">The scope the pool is created in.</param>
    /// <param name="Directory">Entry file directory, relative to the pools template root. Null ships an empty pool.</param>
    private sealed record TemplatePool(string Name, string TypeName, ComponentScope ComponentScope, string? Directory = null);

    /// <summary>An archetype created this run, with the instances created for it.</summary>
    private sealed class TemplateSeed
    {
        internal TemplateSeed(string archetypeId, string name)
        {
            ArchetypeId = archetypeId;
            Name = name;
        }

        public string ArchetypeId { get; }

        public string Name { get; }

        public List<string> InstanceIds { get; } = [];
    }

    /// <summary>A template's archetype file, in the entity wire format.</summary>
    /// <remarks>The file carries the archetype's stable id and no graph hash: the id is kept as shipped and the runtime
    /// build validates in full.</remarks>
    /// <param name="Id">The archetype's stable id.</param>
    /// <param name="Name">The archetype's name, or null.</param>
    /// <param name="Graph">The graph's nodes and edges.</param>
    /// <param name="Layout">The config page layout.</param>
    /// <param name="Projections">Projection ids the archetype uses, or null when it declares none.</param>
    /// <param name="ControlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="EntryNodeId">The entry node's trigger node id, or null when the archetype declares none.</param>
    /// <param name="Notes">The author-placed canvas notes to carry onto the archetype, or null when it declares none.</param>
    private sealed record TemplateArchetype(
        string? Id,
        string? Name,
        TemplateGraph Graph,
        ConfigPageLayout Layout,
        IReadOnlyList<string>? Projections,
        ControlTriggerBindings? ControlTriggerBindings,
        string? EntryNodeId = null,
        IReadOnlyList<ArchetypeNote>? Notes = null);

    /// <summary>A template's graph, in the entity wire format.</summary>
    /// <param name="Nodes">The graph's nodes.</param>
    /// <param name="Edges">The graph's edges.</param>
    /// <param name="Variables">The variables the graph declares, or null when it declares none.</param>
    private sealed record TemplateGraph(
        IReadOnlyList<GraphNode> Nodes,
        IReadOnlyList<GraphEdge> Edges,
        IReadOnlyList<VariableDeclaration>? Variables = null);

    /// <summary>A template's instance file, in the entity wire format.</summary>
    /// <remarks>The file carries the instance's stable id and the id of the archetype the instance is built from.</remarks>
    /// <param name="Id">The instance's stable id.</param>
    /// <param name="Name">The instance's name, or null.</param>
    /// <param name="ArchetypeRef">The id of the archetype the instance is built from.</param>
    /// <param name="Profile">The instance's config values.</param>
    /// <param name="Description">The instance's description, or null when the file carries none.</param>
    private sealed record TemplateInstance(string? Id, string? Name, string? ArchetypeRef, Profile Profile, string? Description = null);
}
