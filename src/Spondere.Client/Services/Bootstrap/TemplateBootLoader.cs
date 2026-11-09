using System.Text.Json;
using Spondere.Client.Engine.Validation;
using Spondere.Client.Projections;
using Spondere.Client.Services.Entities;
using Spondere.Client.Config;
using Spondere.Client.Registries;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Bootstrap;

/// <summary>Creates what a new user starts with on a first run.</summary>
/// <remarks>
/// Two content-idempotent steps: the default project, then the shipped templates. The project is created through
/// the same path a user action takes, and a template is no different.
/// <para>
/// Creates the template entities through the same paths the UI uses: validate the archetype's graph, extract its
/// config surface, save the archetype and its instance, then promote the instance. Nothing is bypassed; a
/// template file drives the pipeline instead of a user action.
/// A template is an archetype file and an instance file in the entity wire format. The archetype carries no
/// graph hash, because the client computes it at load, so a template cannot ship a stale hash.
/// A template's profile deliberately omits the model: the instance saves and promotes unconfigured, and a
/// missing model fails at stream start rather than here.
/// </remarks>
internal static class TemplateBootLoader
{
    private const int MaxServerAttempts = 20;
    private static readonly TimeSpan ServerRetryDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>Loads the templates when none are loaded yet.</summary>
    /// <remarks>
    /// Does nothing when the templates directory is absent or an archetype already exists. The client reaches the
    /// server over HTTP and the two processes can start together, so the first store call waits for the server
    /// within a bounded window; when the server stays unreachable the client keeps running and the templates
    /// load on a later start.
    /// </remarks>
    /// <param name="entityService">The service that creates the entities.</param>
    /// <param name="nodeRegistry">Registry the template graphs validate against.</param>
    /// <param name="graphTypeRegistry">Registry the config surfaces resolve against.</param>
    /// <param name="projectionDefinitionRegistry">Registry the control descriptors resolve from.</param>
    /// <param name="templatesRoot">Directory the template files live under.</param>
    /// <param name="logger">Logger for the bootstrap outcome.</param>
    /// <param name="cancellationToken">Cancels the bootstrap.</param>
    internal static async Task EnsureTemplatesAsync(
        EntityService entityService,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        string templatesRoot,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(templatesRoot))
        {
            logger.LogWarning("Templates directory not found: {TemplatesRoot}", templatesRoot);
            return;
        }

        bool? anyArchetypes = await AnyArchetypesAsync(entityService, logger, cancellationToken);
        if (anyArchetypes is null)
        {
            logger.LogError("Spondere server unreachable; skipping first-run template bootstrap");
            return;
        }

        if (anyArchetypes.Value)
        {
            logger.LogDebug("Templates already loaded; skipping first-run bootstrap");
            return;
        }

        foreach (string archetypePath in Directory.EnumerateFiles(templatesRoot, "*-archetype.json")
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            await LoadTemplateAsync(
                archetypePath,
                entityService,
                nodeRegistry,
                graphTypeRegistry,
                projectionDefinitionRegistry,
                logger,
                cancellationToken);
        }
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
            directives: [],
            blackboardPath: string.Empty,
            knowledgeBaseSlots: [],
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

    /// <summary>Loads one template pair and creates its entities.</summary>
    /// <remarks>
    /// This runs a validation and config surface extraction so the templates are initialized properly into the project
    /// </remarks>
    /// <param name="archetypePath">Path of the template's archetype file.</param>
    /// <param name="entityService">The service that creates the entities.</param>
    /// <param name="nodeRegistry">Registry the template graph validates against.</param>
    /// <param name="graphTypeRegistry">Registry the config surface resolves against.</param>
    /// <param name="projectionDefinitionRegistry">Registry the control descriptors resolve from.</param>
    /// <param name="logger">Logger for the template outcome.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    private static async Task LoadTemplateAsync(
        string archetypePath,
        EntityService entityService,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        string baseName = Path.GetFileName(archetypePath)[..^"-archetype.json".Length];
        string instancePath = Path.Combine(Path.GetDirectoryName(archetypePath)!, $"{baseName}-instance.json");

        if (!File.Exists(instancePath))
        {
            logger.LogWarning("Skipping template {BaseName}: matching instance file {InstancePath} missing", baseName, instancePath);
            return;
        }

        TemplateArchetype? templateArchetype = JsonSerializer.Deserialize<TemplateArchetype>(
            await File.ReadAllTextAsync(archetypePath, cancellationToken), SpondereJson.Options);
        TemplateInstance? templateInstance = JsonSerializer.Deserialize<TemplateInstance>(
            await File.ReadAllTextAsync(instancePath, cancellationToken), SpondereJson.Options);

        if (templateArchetype is null || templateInstance is null)
        {
            logger.LogError("Skipping template {BaseName}: file did not parse", baseName);
            return;
        }

        ValidationResult validation = GraphValidator.Validate(
            templateArchetype.Graph.Nodes,
            templateArchetype.Graph.Edges,
            nodeRegistry,
            graphTypeRegistry,
            templateArchetype.Graph.Variables ?? [],
            templateArchetype.Projections,
            templateArchetype.ControlTriggerBindings,
            projectionDefinitionRegistry.GetControlsByProjectionId());
        if (validation.Graph is null)
        {
            logger.LogError("Template {BaseName} failed graph validation: {Issues}",
                baseName, DescribeIssues(validation.Report!));
            return;
        }

        IValidatedGraph validated = validation.Graph;

        ConfigSurfaceExtractionResult configSurfaceExtraction = ConfigSurfaceExtractor.Extract(
            validated.ArchetypeGraph,
            nodeRegistry,
            graphTypeRegistry,
            templateArchetype.ControlTriggerBindings,
            projectionDefinitionRegistry.GetControlsByProjectionId(),
            templateArchetype.Projections);
        if (configSurfaceExtraction.HasIssues)
        {
            logger.LogError("Template {BaseName} config surface extraction failed: {Issues}",
                baseName, string.Join("; ", configSurfaceExtraction.Issues.Select(i => $"[{i.IssueType}] {i.Key}: {i.Message}")));
            return;
        }

        Archetype archetype = await entityService.CreateArchetypeAsync(
            templateArchetype.Name,
            validated.ArchetypeGraph,
            templateArchetype.Layout,
            cancellationToken,
            templateArchetype.Projections,
            templateArchetype.ControlTriggerBindings);

        Instance instance = await entityService.CreateInstanceAsync(
            templateInstance.Name, archetype.Id, templateInstance.Profile, description: null, cancellationToken);

        await entityService.CreatePromotedAsync(instance.Id, cancellationToken);

        logger.LogInformation(
            "Bootstrapped template {BaseName}: archetype {ArchetypeId}, instance {InstanceId}, {InputCount} config inputs",
            baseName, archetype.Id, instance.Id, configSurfaceExtraction.Surface.Inputs.Count);
    }

    /// <summary>Describes a validation report as one line.</summary>
    /// <param name="report">The report to describe.</param>
    /// <returns>One entry per issue, joined into one line. Never null.</returns>
    private static string DescribeIssues(ValidationReport report) =>
        string.Join("; ", report.Issues.Select(i => $"[{i.Check}] {i.Key ?? "-"}: {i.Problem}"));

    /// <summary>A template's archetype file, in the entity wire format.</summary>
    /// <remarks>The file carries no id and no graph hash: the client mints the id and computes the hash.</remarks>
    /// <param name="Name">The archetype's name, or null.</param>
    /// <param name="Graph">The graph's nodes and edges.</param>
    /// <param name="Layout">The config page layout.</param>
    /// <param name="Projections">Projection ids the archetype uses, or null when it declares none.</param>
    /// <param name="ControlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    private sealed record TemplateArchetype(
        string? Name,
        TemplateGraph Graph,
        ConfigPageLayout Layout,
        IReadOnlyList<string>? Projections,
        ControlTriggerBindings? ControlTriggerBindings);

    /// <summary>A template's graph, in the entity wire format.</summary>
    /// <param name="Nodes">The graph's nodes.</param>
    /// <param name="Edges">The graph's edges.</param>
    /// <param name="Variables">The variables the graph declares, or null when it declares none.</param>
    private sealed record TemplateGraph(
        IReadOnlyList<GraphNode> Nodes,
        IReadOnlyList<GraphEdge> Edges,
        IReadOnlyList<VariableDeclaration>? Variables = null);

    /// <summary>A template's instance file, in the entity wire format.</summary>
    /// <remarks>The file carries no id and no archetype reference: the loader assigns both.</remarks>
    /// <param name="Name">The instance's name, or null.</param>
    /// <param name="Profile">The instance's config values.</param>
    private sealed record TemplateInstance(string? Name, Profile Profile);
}
