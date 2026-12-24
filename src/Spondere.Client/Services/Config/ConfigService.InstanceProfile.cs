using Spondere.Client.Config;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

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
    internal async Task<InstanceProfileOutcome> UpdateInstanceProfileAsync(
        string instanceId,
        Profile profile,
        CancellationToken cancellationToken)
    {
        Instance? instance = await _entityService.GetInstanceAsync(instanceId, cancellationToken);
        if (instance is null)
            return InstanceProfileOutcome.Unsaved([InstanceNotFoundIssue(instanceId)]);

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return InstanceProfileOutcome.Unsaved([ArchetypeNotFoundIssue(instance.ArchetypeRef)]);

        IReadOnlyList<ConfigIssue> issues = await ValidateProfileAsync(archetype, profile, cancellationToken);

        Instance updatedInstance = new(
            instance.Id,
            instance.Name,
            instance.ArchetypeRef,
            profile,
            instance.IsPublic,
            instance.Description,
            instance.Category,
            instance.Tags,
            instance.StreamFolders,
            instance.OwnerId);

        Instance updated = await _entityService.UpdateInstanceAsync(updatedInstance, cancellationToken);
        _logger.LogInformation("Updated profile for instance {InstanceId}", updated.Id);

        return issues.Count > 0
            ? InstanceProfileOutcome.Invalid(updated, issues)
            : InstanceProfileOutcome.Valid(updated);
    }

    /// <summary>Removes profile keys that no longer match the archetype's config surface.</summary>
    /// <remarks>
    /// Runs after an archetype save, best-effort: an instance that fails to update is logged and skipped, never thrown,
    /// because the archetype is already saved and a stale key only surfaces as a validation issue on the next run.
    /// The reserved budget key is not a graph input, so it is never pruned. When the surface cannot be extracted,
    /// no instance is touched.
    /// </remarks>
    /// <param name="graph">The saved archetype's graph.</param>
    /// <param name="archetypeId">Id of the archetype the instances reference.</param>
    /// <param name="cancellationToken">Cancels the reads and the writes.</param>
    internal async Task PruneStaleProfileKeysAsync(
        ArchetypeGraph graph,
        string archetypeId,
        CancellationToken cancellationToken)
    {
        Archetype extractionArchetype = new(
            archetypeId,
            name: null,
            graph,
            new ConfigPageLayout([]),
            validationHash: graph.GraphHash);

        ConfigSurfaceExtractionResult extraction = ExtractSurface(extractionArchetype);
        if (extraction.HasIssues)
        {
            _logger.LogWarning(
                "Skipping profile key prune for archetype {ArchetypeId}: config surface extraction reported {IssueCount} issue(s)",
                archetypeId,
                extraction.Issues.Count);
            return;
        }

        HashSet<string> surfaceKeys = extraction.Surface.Inputs.Select(input => input.Key).ToHashSet();

        IReadOnlyList<Instance> instances;
        try
        {
            instances = await _entityService.ListInstancesAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list instances while pruning stale profile keys for archetype {ArchetypeId}", archetypeId);
            return;
        }

        int cleaned = 0;

        foreach (Instance instance in instances.Where(instance => instance.ArchetypeRef == archetypeId))
        {
            List<string> staleKeys = instance.Profile.Values.Keys
                .Where(key => key != BudgetConfigKey && !surfaceKeys.Contains(key))
                .ToList();

            if (staleKeys.Count == 0)
                continue;

            Dictionary<string, ConfigEntry> keptValues = instance.Profile.Values
                .Where(entry => !staleKeys.Contains(entry.Key))
                .ToDictionary(entry => entry.Key, entry => entry.Value);

            Instance updatedInstance = new(
                instance.Id,
                instance.Name,
                instance.ArchetypeRef,
                new Profile(keptValues),
                instance.IsPublic,
                instance.Description,
                instance.Category,
                instance.Tags,
                instance.StreamFolders,
                instance.OwnerId);

            try
            {
                await _entityService.UpdateInstanceAsync(updatedInstance, cancellationToken);
                cleaned++;
                _logger.LogInformation(
                    "Pruned {StaleKeyCount} stale profile key(s) from instance {InstanceId}",
                    staleKeys.Count,
                    instance.Id);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to prune stale profile keys from instance {InstanceId}", instance.Id);
            }
        }

        _logger.LogInformation(
            "Pruned stale profile keys from {CleanedCount} instance(s) of archetype {ArchetypeId}",
            cleaned,
            archetypeId);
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
