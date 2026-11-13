using Spondere.Client.Config;
using Spondere.Core.Config;
using Spondere.Core.Entities;

namespace Spondere.Client.Services.Config;

public sealed partial class ConfigService // Pipeline
{
    /// <summary>Resolves a stream's effective config values</summary>
    /// <param name="eventStreamId">Id of the stream whose overrides are folded in.</param>
    /// <param name="archetype">The archetype whose graph supplies the config surface.</param>
    /// <param name="instance">The instance whose profile is the base the overrides apply to.</param>
    /// <param name="cancellationToken">Cancels the reads, the validation, and the resolution.</param>
    /// <returns>The resolved config values, or the issues that ended the chain. Never null.</returns>
    internal async Task<StreamConfigValuesResult> ResolveStreamConfigValuesPipelineAsync(
        string eventStreamId,
        Archetype archetype,
        Instance instance,
        CancellationToken cancellationToken)
    {
        Profile effectiveProfile = await BuildStreamEffectiveProfileAsync(eventStreamId, instance.Profile, cancellationToken);

        ConfigSurfaceExtractionResult configSurfaceExtraction = ExtractSurface(archetype);
        if (configSurfaceExtraction.HasIssues)
            return StreamConfigValuesResult.Failed("Config surface extraction failed", configSurfaceExtraction.Issues);

        ProfileValidationReport profileValidationReport = await new ProfileValidator(_poolService)
            .ValidateAsync(configSurfaceExtraction.Surface, effectiveProfile, cancellationToken);
        if (profileValidationReport.HasIssues)
            return StreamConfigValuesResult.Failed("Config validation failed", profileValidationReport.Issues);

        ConfigValuesResult configValuesResult = await new ConfigValuesResolver(_graphTypeRegistry, _poolService)
            .ResolveAsync(configSurfaceExtraction.Surface, effectiveProfile, cancellationToken);
        if (configValuesResult.HasIssues)
            return StreamConfigValuesResult.Failed("Config resolution failed", configValuesResult.Issues);

        return StreamConfigValuesResult.Resolved(configSurfaceExtraction.Surface, configValuesResult.ConfigValues);
    }

    /// <summary>Validates a profile against an archetype's config surface.</summary>
    /// <remarks>
    /// Extracts the surface, then checks the profile against it. The checks cover the profile's shape and
    /// that every pool-resolved input has at least one pool. An extraction issue ends the check and is
    /// reported together with any validation issue.
    /// </remarks>
    /// <param name="archetype">The archetype whose graph supplies the config surface.</param>
    /// <param name="profile">The profile to check.</param>
    /// <param name="cancellationToken">Cancels the reads and the validation.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    internal async Task<IReadOnlyList<ConfigIssue>> ValidateProfileAsync(
        Archetype archetype,
        Profile profile,
        CancellationToken cancellationToken)
    {
        ConfigSurfaceExtractionResult extraction = ExtractSurface(archetype);
        if (extraction.HasIssues)
            return extraction.Issues;

        ProfileValidationReport report = await new ProfileValidator(_poolService).ValidateAsync(
            extraction.Surface, profile, cancellationToken);
        return report.Issues;
    }

    private ConfigSurfaceExtractionResult ExtractSurface(Archetype archetype) => ConfigSurfaceExtractor.Extract(
            archetype,
            _nodeRegistry,
            _graphTypeRegistry,
            _projectionDefinitionRegistry.GetControlsByProjectionId());
}
