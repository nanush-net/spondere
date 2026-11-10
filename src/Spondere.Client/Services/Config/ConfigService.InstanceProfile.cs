using Spondere.Client.Config;
using Spondere.Client.Hubs;
using Spondere.Core.Config;
using Spondere.Core.Entities;

namespace Spondere.Client.Services.Config;

public sealed partial class ConfigService // Instance Profile
{
    /// <summary>Extracts an archetype's config surface.</summary>
    /// <remarks>A missing archetype is expected data, so it is reported as a keyed issue rather than thrown.</remarks>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The config surface, carrying the inputs and any issue. Never null.</returns>
    public async Task<ConfigSurfaceExtractionResult> GetArchetypeConfigSurfaceAsync(string archetypeId, CancellationToken cancellationToken)
    {
        Archetype? archetype = await _entityService.GetArchetypeAsync(archetypeId, cancellationToken);
        if (archetype is null)
            return new ConfigSurfaceExtractionResult(new ConfigSurface([]), [ArchetypeNotFoundIssue(archetypeId)]);

        return ExtractSurface(archetype);
    }

    /// <summary>Validates a profile and saves it on an instance.</summary>
    /// <remarks>
    /// Validation is not a save-time gate: the profile is saved whether or not it validates, and the issues
    /// ride back in the result. Only an instance or archetype that cannot be resolved blocks the write. The
    /// checks cover the profile's shape and that every pool-resolved input has at least one pool; pool
    /// membership is checked at resolution, where the reference is known.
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
        Instance? instance = await _entityService.GetInstanceAsync(instanceId, cancellationToken);
        if (instance is null)
            return UpdateProfileResult.WithIssues([InstanceNotFoundIssue(instanceId)]);

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return UpdateProfileResult.WithIssues([ArchetypeNotFoundIssue(instance.ArchetypeRef)]);

        IReadOnlyList<ConfigIssue> issues = await ValidateProfileAsync(archetype, profile, cancellationToken);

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

        return issues.Count > 0
            ? UpdateProfileResult.Invalid(updated, issues)
            : UpdateProfileResult.Updated(updated);
    }

    /// <summary>Validates an instance's stored profile.</summary>
    /// <remarks>Read-only, so the catalog can flag profile issues without saving.</remarks>
    /// <param name="instanceId">Id of the instance.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    public async Task<IReadOnlyList<ConfigIssue>> ValidateInstanceProfileAsync(
        string instanceId,
        CancellationToken cancellationToken)
    {
        Instance? instance = await _entityService.GetInstanceAsync(instanceId, cancellationToken);
        if (instance is null)
            return [InstanceNotFoundIssue(instanceId)];

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return [ArchetypeNotFoundIssue(instance.ArchetypeRef)];

        return await ValidateProfileAsync(archetype, instance.Profile, cancellationToken);
    }
}
