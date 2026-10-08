using Microsoft.Extensions.Logging;
using Spondere.Client.Hubs;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Engine.Registries;

namespace Spondere.Client.Services;

// Orchestrates config surface extraction and instance profile updates.
// The hub stays thin: it forwards here, and this service owns the
// extract -> validate -> persist sequence. Instance config edits the
// Instance Profile directly, shared across all streams of that instance.
public sealed class ConfigService
{
    private readonly EntityService _entityService;
    private readonly NodeRegistry _nodeRegistry;
    private readonly TypeRegistry _typeRegistry;
    private readonly ILogger<ConfigService> _logger;

    internal ConfigService(
        EntityService entityService,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry,
        ILogger<ConfigService> logger)
    {
        _entityService = entityService;
        _nodeRegistry = nodeRegistry;
        _typeRegistry = typeRegistry;
        _logger = logger;
    }

    // Extract the config surface from an archetype's graph, enriched with node
    // display names from the registry. Null archetype is expected data - it is
    // reported as a keyed issue, not thrown.
    public async Task<ConfigSurfaceDto> GetConfigSurfaceAsync(string archetypeId, CancellationToken cancellationToken)
    {
        Archetype? archetype = await _entityService.GetArchetypeAsync(archetypeId, cancellationToken);
        if (archetype is null)
            return new ConfigSurfaceDto([], [ArchetypeNotFoundIssue(archetypeId)]);

        ExtractionOutcome outcome = ConfigSurfaceExtractor.Extract(archetype.Graph, _nodeRegistry, _typeRegistry);
        return ToSurfaceDto(outcome);
    }

    // Validate the profile against the archetype's config surface (structural,
    // D-CS-026), then persist it on the instance. Returns the updated instance
    // on success, or the issues on failure. Pool validation is not here - it
    // needs runtime pool contexts and lives in ConfigResolver (D-CS-045).
    public async Task<UpdateProfileResult> UpdateInstanceProfileAsync(
        string instanceId,
        Profile profile,
        CancellationToken cancellationToken)
    {
        Instance? instance = await _entityService.GetInstanceAsync(instanceId, cancellationToken);
        if (instance is null)
            return UpdateProfileResult.WithIssues([InstanceNotFoundIssue(instanceId)]);

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return UpdateProfileResult.WithIssues([ArchetypeNotFoundIssue(instance.ArchetypeRef)]);

        ExtractionOutcome extraction = ConfigSurfaceExtractor.Extract(archetype.Graph, _nodeRegistry, _typeRegistry);
        if (extraction.HasIssues)
            return UpdateProfileResult.WithIssues(ToIssueDtos(extraction.Issues));

        ConfigValidationReport report = ConfigValidator.Validate(extraction.Surface, profile);
        if (report.HasIssues)
            return UpdateProfileResult.WithIssues(ToIssueDtos(report.Issues));

        // Same instance fields, new Profile. The instance is never mutated in
        // place - the store persists the new value (D-CS-017).
        Instance updatedInstance = new(
            instance.Id,
            instance.ArchetypeRef,
            profile,
            instance.IsPublic,
            instance.Description,
            instance.Category,
            instance.Tags);

        Instance updated = await _entityService.UpdateInstanceAsync(updatedInstance, cancellationToken);
        _logger.LogInformation("Updated profile for instance {InstanceId}", updated.Id);

        return UpdateProfileResult.Updated(updated);
    }

    private static ConfigSurfaceDto ToSurfaceDto(ExtractionOutcome outcome)
    {
        List<ConfigInputDto> inputs = outcome.Surface.Inputs.Select(ToInputDto).ToList();
        return new ConfigSurfaceDto(inputs, ToIssueDtos(outcome.Issues));
    }

    private static ConfigInputDto ToInputDto(ConfigInput input) => new(
        input.Key,
        input.NodeId,
        input.NodeDisplayName,
        input.InputName,
        input.TypeName,
        new TypeDefinitionDto(
            input.TypeDefinition.Category.ToString(),
            input.TypeDefinition.SupportsPool,
            input.TypeDefinition.SupportsFreeForm,
            input.TypeDefinition.PoolName),
        input.Required,
        input.NodeDefaultValue,
        input.GraphDefaultValue);

    private static IReadOnlyList<ConfigIssueDto> ToIssueDtos(IReadOnlyList<ConfigIssue> issues) =>
        issues.Select(issue => new ConfigIssueDto(issue.Key, issue.IssueType, issue.Message)).ToList();

    private static ConfigIssueDto ArchetypeNotFoundIssue(string archetypeId) => new(
        archetypeId,
        "archetype-not-found",
        $"Archetype '{archetypeId}' was not found. It may have been deleted; reopen the instance.");

    private static ConfigIssueDto InstanceNotFoundIssue(string instanceId) => new(
        instanceId,
        "instance-not-found",
        $"Instance '{instanceId}' was not found. It may have been deleted; reopen it from the roster.");
}
