using Spondere.Core.Config;

namespace Spondere.Config;

/// <summary>Checks a profile's shape against a graph's config surface.</summary>
/// <remarks>
/// The checks cover profile keys that match no input, and required inputs with no profile entry. Pool
/// validation is not part of this check: it needs runtime pool data and belongs to resolution.
/// Validation is separate from resolution so a projection can check completeness without resolving.
/// </remarks>
internal static class ConfigValidator
{
    /// <summary>Validates a profile against a config surface.</summary>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile to check.</param>
    /// <returns>The issues found. A report with no issue when the profile is complete. Never null.</returns>
    public static ConfigValidationReport Validate(
        ConfigSurface surface,
        Profile profile)
    {
        List<ConfigIssue> issues = [];

        CheckUnknownProfileKeys(surface, profile, issues);
        CheckRequiredInputsCovered(surface, profile, issues);

        return new ConfigValidationReport(issues);
    }

    /// <summary>Checks for profile keys that match no config-surfaced input.</summary>
    /// <remarks>A key with no matching input means the graph changed and the input was removed, so the profile is stale.</remarks>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile to check.</param>
    /// <param name="issues">The issues collected so far.</param>
    private static void CheckUnknownProfileKeys(
        ConfigSurface surface,
        Profile profile,
        List<ConfigIssue> issues)
    {
        HashSet<string> surfaceKeys = surface.Inputs.Select(i => i.Key).ToHashSet();

        foreach (string profileKey in profile.Values.Keys)
        {
            if (!surfaceKeys.Contains(profileKey))
            {
                issues.Add(new ConfigIssue(
                    profileKey,
                    "unknown-config-key",
                    $"Profile key '{profileKey}' does not match any input on this graph. The input was likely removed; remove this key from the profile."));
            }
        }
    }

    /// <summary>Checks that every required input has a profile entry.</summary>
    /// <remarks>An optional input may be absent from the profile.</remarks>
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
            if (input.Required && !profile.Values.ContainsKey(input.Key))
            {
                issues.Add(new ConfigIssue(
                    input.Key,
                    "missing-required-input",
                    $"Node '{input.NodeDisplayName}' has no value for required input '{input.InputName}'. Set a value for this input in the config profile. (node id {input.NodeId})"));
            }
        }
    }
}
