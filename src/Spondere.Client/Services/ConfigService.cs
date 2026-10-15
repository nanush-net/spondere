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
    // D-CS-026), then persist it on the instance - whether or not validation
    // passes (D-CS-053). Validation is not a save-time gate; the recorded
    // timing points are load, projection open, and pre-execution. Returns the
    // updated instance plus any issues (valid -> Updated, invalid -> Invalid).
    // Only an unresolvable instance or archetype blocks the write. Pool
    // validation is not here - it needs runtime pool contexts and lives in
    // ConfigResolver (D-CS-045).
    public async Task<UpdateProfileResult> UpdateInstanceProfileAsync(
        string instanceId,
        Profile profile,
        CancellationToken cancellationToken)
    {
        ProfileContext context = await ResolveProfileContextAsync(instanceId, cancellationToken);
        if (!context.IsResolved)
            return UpdateProfileResult.WithIssues(context.Issues);

        ConfigValidationReport report = ConfigValidator.Validate(context.Extraction!.Surface, profile);

        // Same instance fields, new Profile. The instance is never mutated in
        // place - the store persists the new value (D-CS-017). The profile is
        // saved even when invalid; the issues ride back in the result.
        Instance instance = context.Instance!;
        Instance updatedInstance = new(
            instance.Id,
            instance.Name,
            instance.ArchetypeRef,
            profile,
            instance.IsPublic,
            instance.Description,
            instance.Category,
            instance.Tags);

        Instance updated = await _entityService.UpdateInstanceAsync(updatedInstance, cancellationToken);
        _logger.LogInformation("Updated profile for instance {InstanceId}", updated.Id);

        return report.HasIssues
            ? UpdateProfileResult.Invalid(updated, ToIssueDtos(report.Issues))
            : UpdateProfileResult.Updated(updated);
    }

    // Read-only structural validation of an instance's stored profile against
    // its archetype's config surface. Does not persist - the catalog surfaces
    // profile issues (e.g. an unconfigured model) without saving. Same validate
    // step as UpdateInstanceProfileAsync, without the write.
    public async Task<IReadOnlyList<ConfigIssueDto>> ValidateInstanceProfileAsync(
        string instanceId,
        CancellationToken cancellationToken)
    {
        ProfileContext context = await ResolveProfileContextAsync(instanceId, cancellationToken);
        return context.IsResolved
            ? ValidateResolved(context, context.Instance!.Profile)
            : context.Issues;
    }

    // Read-only structural validation of an arbitrary profile against an
    // instance's archetype surface. Used for a stream's effective profile
    // (base + overrides), whose validity can differ from the instance's stored
    // profile. Same validate step as ValidateInstanceProfileAsync, no write.
    public async Task<IReadOnlyList<ConfigIssueDto>> ValidateProfileAsync(
        string instanceId,
        Profile profile,
        CancellationToken cancellationToken)
    {
        ProfileContext context = await ResolveProfileContextAsync(instanceId, cancellationToken);
        return context.IsResolved
            ? ValidateResolved(context, profile)
            : context.Issues;
    }

    // Shared tail of the two read-only validations: validate the given profile
    // against the resolved surface and map the report to wire DTOs.
    private static IReadOnlyList<ConfigIssueDto> ValidateResolved(ProfileContext context, Profile profile)
    {
        ConfigValidationReport report = ConfigValidator.Validate(context.Extraction!.Surface, profile);
        return ToIssueDtos(report.Issues);
    }

    // Shared preamble for the two profile operations: resolve the instance and
    // its archetype, then extract the config surface. Returns the instance +
    // extraction on success, or the keyed issues on any failure (instance not
    // found, archetype not found, extraction issues).
    private async Task<ProfileContext> ResolveProfileContextAsync(
        string instanceId,
        CancellationToken cancellationToken)
    {
        Instance? instance = await _entityService.GetInstanceAsync(instanceId, cancellationToken);
        if (instance is null)
            return ProfileContext.Failed([InstanceNotFoundIssue(instanceId)]);

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return ProfileContext.Failed([ArchetypeNotFoundIssue(instance.ArchetypeRef)]);

        ExtractionOutcome extraction = ConfigSurfaceExtractor.Extract(archetype.Graph, _nodeRegistry, _typeRegistry);
        if (extraction.HasIssues)
            return ProfileContext.Failed(ToIssueDtos(extraction.Issues));

        return ProfileContext.Resolved(instance, extraction);
    }

    // Either the resolved instance + extraction, or the keyed issues that
    // stopped resolution.
    private sealed record ProfileContext(
        Instance? Instance,
        ExtractionOutcome? Extraction,
        IReadOnlyList<ConfigIssueDto> Issues)
    {
        public bool IsResolved => Instance is not null;

        public static ProfileContext Resolved(Instance instance, ExtractionOutcome extraction) =>
            new(instance, extraction, []);

        public static ProfileContext Failed(IReadOnlyList<ConfigIssueDto> issues) =>
            new(null, null, issues);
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
            input.TypeDefinition.Surfacing.ToString(),
            input.TypeDefinition.SupportsPool,
            input.TypeDefinition.SupportsFreeForm,
            input.TypeDefinition.PoolName,
            input.TypeDefinition.Widget?.ToString()),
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
