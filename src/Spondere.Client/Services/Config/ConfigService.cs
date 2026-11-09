using Spondere.Abstractions.Types;
using Spondere.Client.Hubs;
using Spondere.Client.Projections;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Pools;
using Spondere.Client.Config;
using Spondere.Client.Registries;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Config;

/// <summary>Orchestrates config surface extraction and instance profile updates.</summary>
/// <remarks>
/// Owns the extract, validate, and persist sequence, so the hub stays thin. An instance's config edits the
/// instance's profile directly, and that profile is shared by every stream of the instance.
/// </remarks>
public sealed class ConfigService
{
    private readonly EntityService _entityService;
    private readonly NodeRegistry _nodeRegistry;
    private readonly GraphTypeRegistry _graphTypeRegistry;
    private readonly PoolService _poolService;
    private readonly ProjectionDefinitionRegistry _projectionDefinitionRegistry;
    private readonly ILogger<ConfigService> _logger;

    internal ConfigService(
        EntityService entityService,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        PoolService poolService,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        ILogger<ConfigService> logger)
    {
        _entityService = entityService;
        _nodeRegistry = nodeRegistry;
        _graphTypeRegistry = graphTypeRegistry;
        _poolService = poolService;
        _projectionDefinitionRegistry = projectionDefinitionRegistry;
        _logger = logger;
    }

    /// <summary>Extracts an archetype's config surface.</summary>
    /// <remarks>A missing archetype is expected data, so it is reported as a keyed issue rather than thrown.</remarks>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The config surface, carrying the inputs and any issue. Never null.</returns>
    public async Task<ConfigSurfaceDto> GetConfigSurfaceAsync(string archetypeId, CancellationToken cancellationToken)
    {
        Archetype? archetype = await _entityService.GetArchetypeAsync(archetypeId, cancellationToken);
        if (archetype is null)
            return new ConfigSurfaceDto([], [ArchetypeNotFoundIssue(archetypeId)]);

        ConfigSurfaceExtractionResult result = ExtractSurface(archetype);
        return ToSurfaceDto(result);
    }

    /// <summary>Validates a profile and saves it on an instance.</summary>
    /// <remarks>
    /// Validation is not a save-time gate: the profile is saved whether or not it validates, and the issues
    /// ride back in the result. Only an instance or archetype that cannot be resolved blocks the write, and
    /// pool validation is not part of this because it needs a runtime pool context.
    /// </remarks>
    /// <param name="instanceId">Id of the instance.</param>
    /// <param name="profile">The profile to validate and save.</param>
    /// <param name="cancellationToken">Cancels the reads and the write.</param>
    /// <returns>The saved instance and any issue found. Never null.</returns>
    public async Task<UpdateProfileResult> UpdateInstanceProfileAsync(
        string instanceId,
        Profile profile,
        CancellationToken cancellationToken)
    {
        ProfileContext context = await ResolveProfileContextAsync(instanceId, cancellationToken);
        if (!context.IsResolved)
            return UpdateProfileResult.WithIssues(context.Issues);

        ProfileValidator inputsValidator = new(_poolService);
        ProfileValidationReport report = await inputsValidator.ValidateAsync(
            context.Extraction!.Surface,
            profile,
            cancellationToken);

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

    /// <summary>Validates an instance's stored profile.</summary>
    /// <remarks>Read-only, so the catalog can flag profile issues without saving. The validation step matches the update path.</remarks>
    /// <param name="instanceId">Id of the instance.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    public async Task<IReadOnlyList<ConfigIssueDto>> ValidateInstanceProfileAsync(
        string instanceId,
        CancellationToken cancellationToken)
    {
        ProfileContext context = await ResolveProfileContextAsync(instanceId, cancellationToken);
        return context.IsResolved
            ? await ValidateResolvedAsync(context, context.Instance!.Profile, cancellationToken)
            : context.Issues;
    }

    /// <summary>Validates an arbitrary profile against an instance's archetype surface.</summary>
    /// <remarks>Read-only. Used for a stream's effective profile, whose validity can differ from the instance's stored profile.</remarks>
    /// <param name="instanceId">Id of the instance whose archetype supplies the surface.</param>
    /// <param name="profile">The profile to validate.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    public async Task<IReadOnlyList<ConfigIssueDto>> ValidateProfileAsync(
        string instanceId,
        Profile profile,
        CancellationToken cancellationToken)
    {
        ProfileContext context = await ResolveProfileContextAsync(instanceId, cancellationToken);
        return context.IsResolved
            ? await ValidateResolvedAsync(context, profile, cancellationToken)
            : context.Issues;
    }

    /// <summary>Validates a profile against a resolved surface and maps the report to the wire types.</summary>
    /// <param name="context">The resolved context.</param>
    /// <param name="profile">The profile to validate.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    private async Task<IReadOnlyList<ConfigIssueDto>> ValidateResolvedAsync(
        ProfileContext context,
        Profile profile,
        CancellationToken cancellationToken)
    {
        ProfileValidator inputsValidator = new(_poolService);
        ProfileValidationReport report = await inputsValidator.ValidateAsync(
            context.Extraction!.Surface,
            profile,
            cancellationToken);
        return ToIssueDtos(report.Issues);
    }

    /// <summary>Resolves an instance, its archetype, and the archetype's config surface.</summary>
    /// <remarks>A missing instance, a missing archetype, or an issue during extraction ends resolution and is reported as keyed issues.</remarks>
    /// <param name="instanceId">Id of the instance.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The resolved instance and extraction, or the issues that ended resolution. Never null.</returns>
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

        ConfigSurfaceExtractionResult configSurfaceExtraction = ExtractSurface(archetype);
        if (configSurfaceExtraction.HasIssues)
            return ProfileContext.Failed(ToIssueDtos(configSurfaceExtraction.Issues));

        return ProfileContext.Resolved(instance, configSurfaceExtraction);
    }

    /// <summary>Either the resolved instance and extraction, or the issues that ended resolution.</summary>
    private sealed record ProfileContext(
        Instance? Instance,
        ConfigSurfaceExtractionResult? Extraction,
        IReadOnlyList<ConfigIssueDto> Issues)
    {
        /// <summary>Whether resolution succeeded.</summary>
        public bool IsResolved => Instance is not null;

        /// <summary>Creates a resolved context.</summary>
        /// <param name="instance">The resolved instance.</param>
        /// <param name="configSurfaceExtraction">The extracted config surface.</param>
        /// <returns>A resolved context. Never null.</returns>
        public static ProfileContext Resolved(Instance instance, ConfigSurfaceExtractionResult configSurfaceExtraction) =>
            new(instance, configSurfaceExtraction, []);

        /// <summary>Creates a failed context.</summary>
        /// <param name="issues">The issues that ended resolution.</param>
        /// <returns>A failed context carrying no instance. Never null.</returns>
        public static ProfileContext Failed(IReadOnlyList<ConfigIssueDto> issues) =>
            new(null, null, issues);
    }

    // The surface depends on the archetype, not only on its graph: a control trigger
    // binding claims a node's inputs, which changes what needs a value. Every path
    // extracts through here so none of them reads the graph alone.
    private ConfigSurfaceExtractionResult ExtractSurface(Archetype archetype) => ConfigSurfaceExtractor.Extract(
        archetype.Graph,
        _nodeRegistry,
        _graphTypeRegistry,
        archetype.ControlTriggerBindings,
        _projectionDefinitionRegistry.GetControlsByProjectionId(),
        archetype.Projections);

    private static ConfigSurfaceDto ToSurfaceDto(ConfigSurfaceExtractionResult result)
    {
        List<ConfigInputDto> inputs = result.Surface.Inputs.Select(ToInputDto).ToList();
        return new ConfigSurfaceDto(inputs, ToIssueDtos(result.Issues));
    }

    internal static ConfigInputDto ToInputDto(ConfigInput input) => new(
        input.Key,
        input.NodeId,
        input.NodeDisplayName,
        input.InputName,
        input.TypeName,
        ToTypeDefinitionDto(input.GraphTypeDefinition),
        input.Required,
        input.NodeDefaultValue,
        input.GraphDefaultValue,
        input.FixedValue,
        input.ControlBinding is null
            ? null
            : new ControlBindingClaimDto(
                input.ControlBinding.ProjectionId,
                input.ControlBinding.ControlId));

    /// <summary>Maps a type definition onto its wire type.</summary>
    /// <remarks>
    /// A declared field's name is converted to its storage key here, with the policy the serializer that stores
    /// the value uses. The browser keys its writes with that key, so deriving it anywhere else would be a second
    /// statement of the naming rule.
    /// </remarks>
    /// <param name="definition">The type definition to map.</param>
    /// <returns>The wire type. Never null.</returns>
    internal static TypeDefinitionDto ToTypeDefinitionDto(GraphTypeDefinition definition) => new(
        definition.SupportsPool,
        definition.SupportsEmbedded,
        definition.IsGraphOnly,
        definition.Fields
            .Select(field => new EmbeddedFieldDto(ToStorageKey(field.Name), field.Widget.ToString()))
            .ToList());

    /// <summary>Converts a declared member name to the key its value is stored under.</summary>
    /// <param name="memberName">The member name as declared on the type's record.</param>
    /// <returns>The storage key. Never null.</returns>
    private static string ToStorageKey(string memberName) =>
        SpondereJson.Options.PropertyNamingPolicy?.ConvertName(memberName) ?? memberName;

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
