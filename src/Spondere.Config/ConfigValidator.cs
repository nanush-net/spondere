using Spondere.Core.Config;

namespace Spondere.Config;

// Structural config validation (D-CS-026, D-CS-033). Checks profile
// shape against the config surface: keys exist, required inputs
// covered. No pool validation - that requires runtime pool contexts
// and lives in ConfigResolver. Separated from resolution so projection
// open can call Validate alone (D-CS-026: projection open checks
// completeness, not context).
internal static class ConfigValidator
{
    public static ConfigValidationReport Validate(
        ConfigSurface surface,
        Profile profile)
    {
        List<ConfigIssue> issues = [];

        CheckUnknownProfileKeys(surface, profile, issues);
        CheckRequiredInputsCovered(surface, profile, issues);

        return new ConfigValidationReport(issues);
    }

    // Profile has a key that no config-surfaced input matches. The graph
    // was updated and an input was removed; the profile is stale.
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

    // Required inputs must have a profile entry. Optional inputs may be absent.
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