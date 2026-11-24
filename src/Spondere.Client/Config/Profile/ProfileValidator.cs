using Spondere.Abstractions.Types;
using Spondere.Client.Services.Pools;
using Spondere.Core.Config;

namespace Spondere.Client.Config;

/// <summary>Checks a profile's shape against a graph's config surface.</summary>
/// <remarks>
/// The checks cover profile keys that match no input, profile keys that name an input the graph author fixed,
/// required inputs with no value at any level of the chain, and pool-typed inputs with no pool. Pool
/// membership validation is not part of this check: it needs resolved pool entries and belongs to
/// resolution.
/// An input a projection input control claims takes no profile value, because the control fires its node
/// directly, so it is skipped by every check.
/// Validation is separate from resolution so a projection can check completeness without resolving.
/// </remarks>
internal sealed class ProfileValidator
{
    private readonly PoolService _poolService;

    internal ProfileValidator(PoolService poolService)
    {
        _poolService = poolService;
    }

    /// <summary>Validates a profile against a config surface.</summary>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile to check.</param>
    /// <param name="cancellationToken">Cancels the pool existence check.</param>
    /// <returns>The issues found. A report with no issue when the profile is complete. Never null.</returns>
    public async Task<ProfileValidationReport> ValidateAsync(
        ConfigSurface surface,
        Profile profile,
        CancellationToken cancellationToken)
    {
        List<ConfigIssue> issues = [];

        CheckUnknownProfileKeys(surface, profile, issues);
        CheckRequiredInputsCovered(surface, profile, issues);
        await CheckPoolsExistAsync(surface, profile, issues, cancellationToken);

        return new ProfileValidationReport(issues);
    }

    /// <summary>Checks for profile keys that match no config-surfaced input, and keys that name a fixed input.</summary>
    /// <remarks>
    /// A key with no matching input means the graph changed and the input was removed, so the profile is stale.
    /// A key naming a fixed input is a different defect: the input exists, but the graph author pinned its
    /// value, so the key can never take effect.
    /// </remarks>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile to check.</param>
    /// <param name="issues">The issues collected so far.</param>
    private static void CheckUnknownProfileKeys(
        ConfigSurface surface,
        Profile profile,
        List<ConfigIssue> issues)
    {
        Dictionary<string, ConfigInput> inputsByKey = surface.Inputs.ToDictionary(i => i.Key);

        foreach (string profileKey in profile.Values.Keys)
        {
            // The budget key is reserved config, not a graph input.
            if (profileKey == Services.Config.ConfigService.BudgetConfigKey)
                continue;

            if (!inputsByKey.TryGetValue(profileKey, out ConfigInput? input))
            {
                issues.Add(new ConfigIssue(
                    profileKey,
                    "unknown-config-key",
                    $"Profile key '{profileKey}' does not match any input on this graph. The input was likely removed; remove this key from the profile."));
                continue;
            }

            if (input.FixedValue)
            {
                issues.Add(new ConfigIssue(
                    profileKey,
                    "fixed-input-key",
                    $"Profile key '{profileKey}' names an input the graph author fixed. The value is set on the graph, so remove this key from the profile."));
            }
        }
    }

    /// <summary>Checks that every required input resolves from some level of the chain.</summary>
    /// <remarks>
    /// An input is covered by a profile entry, a graph value, or a node default. An optional input may be absent
    /// from every level.
    /// </remarks>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile to check.</param>
    /// <param name="issues">The issues collected so far.</param>
    private static void CheckRequiredInputsCovered(
        ConfigSurface surface,
        Profile profile,
        List<ConfigIssue> issues)
    {
        foreach (ConfigInput input in surface.Inputs)
        {
            if (!input.Required || input.ControlBinding is not null)
                continue;

            if (profile.Values.ContainsKey(input.Key)
                || input.GraphDefaultValue is not null
                || input.NodeDefaultValue is not null)
                continue;

            issues.Add(new ConfigIssue(
                input.Key,
                "missing-required-input",
                $"Node '{input.NodeDisplayName}' has no value for required input '{input.InputName}'. Set a value for this input in the config profile. (node id {input.NodeId})"));
        }
    }

    /// <summary>Checks that at least one pool exists for each input that resolves through a pool.</summary>
    /// <remarks>
    /// A pool-only type always resolves through a pool, so it needs one to be configurable. A type that also
    /// accepts an embedded value resolves through a pool only when the profile entry names that source, so an
    /// input set as an embedded value needs no pool and reports nothing.
    /// </remarks>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile whose entries select each input's source.</param>
    /// <param name="issues">The issues collected so far.</param>
    /// <param name="cancellationToken">Cancels the pool lookup.</param>
    private async Task CheckPoolsExistAsync(
        ConfigSurface surface,
        Profile profile,
        List<ConfigIssue> issues,
        CancellationToken cancellationToken)
    {
        foreach (ConfigInput input in surface.Inputs.Where(i => i.GraphTypeDefinition.SupportsPool))
        {
            // A claimed input is never configured, so its pool is never consulted.
            if (input.ControlBinding is not null)
                continue;

            bool resolvesThroughPool =
                !input.GraphTypeDefinition.SupportsEmbedded || SourceOf(profile, input.Key) == ConfigSource.Pool;

            if (!resolvesThroughPool)
                continue;

            IReadOnlyList<PoolDescriptor> pools = await _poolService.ListPoolsAsync(
                input.GraphTypeDefinition.TypeName, null, cancellationToken);
            if (pools.Count == 0)
            {
                issues.Add(new ConfigIssue(
                    input.Key,
                    "no-pool-for-type",
                    $"No pool exists for {input.GraphTypeDefinition.TypeName}. Create a {input.GraphTypeDefinition.TypeName} pool to configure this input."));
            }
        }
    }

    /// <summary>Reads the source a profile entry resolves through.</summary>
    /// <param name="profile">The profile to read.</param>
    /// <param name="key">The config key.</param>
    /// <returns>The entry's source, or null when the profile holds no entry for the key.</returns>
    private static ConfigSource? SourceOf(Profile profile, string key) =>
        profile.Values.TryGetValue(key, out ConfigEntry? entry) ? entry.Source : null;
}
