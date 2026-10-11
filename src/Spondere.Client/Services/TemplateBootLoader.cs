using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;
using Spondere.Engine.Registries;
using Spondere.Engine.Validation;

namespace Spondere.Client.Services;

// First-run bootstrap. On a fresh install it loads the shipped templates from
// disk and creates the entities through the regular code paths - validate the
// archetype, extract its config surface, save the archetype and instance, then
// promote. Nothing is bypassed: this is the same create pipeline the UI uses,
// just driven from a template file instead of a user action.
//
// Templates live as authored JSON under templates/ (one directory per template,
// an archetype.json + instance.json pair in the entity wire format). The
// archetype carries no graph hash - the client computes it via GraphValidator
// at load, so a template can never ship a stale hash.
//
// The model is intentionally absent from the template profile: the instance
// saves and promotes unconfigured, and a missing model fails at stream start
// (RunService), not here.
internal static class TemplateBootLoader
{
    // Bounded wait for the server to accept connections. The client reaches the
    // server over HTTP, and dev.sh starts the two processes together, so the
    // first store call can race server startup. 20 x 500ms.
    private const int MaxServerAttempts = 20;
    private static readonly TimeSpan ServerRetryDelay = TimeSpan.FromMilliseconds(500);

    internal static async Task EnsureTemplatesAsync(
        EntityService entityService,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry,
        string templatesRoot,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(templatesRoot))
        {
            logger.LogWarning("Templates directory not found: {TemplatesRoot}", templatesRoot);
            return;
        }

        // Idempotency: templates are already loaded if any archetype exists.
        // The check is the store contents, not a flag file.
        bool? anyArchetypes = await AnyArchetypesAsync(entityService, logger, cancellationToken);
        if (anyArchetypes is null)
        {
            // Server not reachable within the bounded window. Do not kill the
            // client process - the UI can still serve; templates load on the
            // next restart once the server is up.
            logger.LogError("Spondere server unreachable; skipping first-run template bootstrap");
            return;
        }

        if (anyArchetypes.Value)
        {
            logger.LogDebug("Templates already loaded; skipping first-run bootstrap");
            return;
        }

        // One template = a <base>-archetype.json + <base>-instance.json pair in
        // templates/. Enumerate the archetype files; each names its instance pair.
        foreach (string archetypePath in Directory.EnumerateFiles(templatesRoot, "*-archetype.json")
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            await LoadTemplateAsync(archetypePath, entityService, nodeRegistry, typeRegistry, logger, cancellationToken);
        }
    }

    // Returns whether any archetype exists, or null when the server could not be
    // reached within the bounded window.
    private static async Task<bool?> AnyArchetypesAsync(
        EntityService entityService,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await entityService.ListArchetypesAsync(cancellationToken) is { Count: > 0 };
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

    private static async Task LoadTemplateAsync(
        string archetypePath,
        EntityService entityService,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        // <base>-archetype.json -> <base>-instance.json.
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

        // Validate the archetype's graph (node types registered, edge endpoints
        // resolve). The validated graph carries the computed hash.
        ValidationOutcome validation = GraphValidator.Validate(
            templateArchetype.Graph.Nodes, templateArchetype.Graph.Edges, nodeRegistry);
        if (validation.Graph is null)
        {
            logger.LogError("Template {BaseName} failed graph validation: {Issues}",
                baseName, DescribeIssues(validation.Report!));
            return;
        }

        ValidatedGraph validated = validation.Graph;

        // Extract the config surface - proves the graph's config types resolve
        // on this machine. The surface itself is derived, not stored.
        ExtractionOutcome extraction = ConfigSurfaceExtractor.Extract(
            validated.ArchetypeGraph, nodeRegistry, typeRegistry);
        if (extraction.HasIssues)
        {
            logger.LogError("Template {BaseName} config surface extraction failed: {Issues}",
                baseName, string.Join("; ", extraction.Issues.Select(i => $"[{i.IssueType}] {i.Key}: {i.Message}")));
            return;
        }

        Archetype archetype = await entityService.CreateArchetypeAsync(
            templateArchetype.Name, validated.ArchetypeGraph, templateArchetype.Layout, cancellationToken);

        Instance instance = await entityService.CreateInstanceAsync(
            templateInstance.Name, archetype.Id, templateInstance.Profile, description: null, cancellationToken);

        // No promoted display metadata - the instance's own Name (D-CS-051) is
        // the single label every surface reads.
        await entityService.CreatePromotedAsync(instance.Id, cancellationToken);

        logger.LogInformation(
            "Bootstrapped template {BaseName}: archetype {ArchetypeId}, instance {InstanceId}, {InputCount} config inputs",
            baseName, archetype.Id, instance.Id, extraction.Surface.Inputs.Count);
    }

    private static string DescribeIssues(ValidationReport report) =>
        string.Join("; ", report.Issues.Select(i => $"[{i.Check}] {i.Key ?? "-"}: {i.Problem}"));

    // The shipped template files, in the entity wire format (snake_case). The
    // archetype has no id or graph hash - the client mints the id and computes
    // the hash. The instance has no id or archetype ref - both are assigned here.
    private sealed record TemplateArchetype(string? Name, TemplateGraph Graph, ConfigPageLayout Layout);

    private sealed record TemplateGraph(IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges);

    private sealed record TemplateInstance(string? Name, Profile Profile);
}
