namespace Spondere.Client.Policy;

/// <summary>The paths the gate treats as protected zones.</summary>
/// <remarks>
/// Zone checks are path evaluator floor rules, not grants: no rule opens a zone. All three zones are fully denied
/// and hidden to instances - no read, no write, no listing, no grant, no exception. The instance surface for
/// reading policy is a separate policy-read tool, which returns policy content with no knowledge of where it is
/// stored.
/// </remarks>
internal sealed class PolicyZones
{
    /// <summary>Creates the zone paths.</summary>
    /// <param name="secretsRoot">Path of the secrets zone.</param>
    /// <param name="safetyConfigRoot">Path of the safety config zone.</param>
    /// <param name="policyRoot">Path of the client policy folder.</param>
    internal PolicyZones(string secretsRoot, string safetyConfigRoot, string policyRoot)
    {
        SecretsRoot = secretsRoot;
        SafetyConfigRoot = safetyConfigRoot;
        PolicyRoot = policyRoot;
    }

    /// <summary>Path of the secrets zone: fully denied to instances, no grant and no exception.</summary>
    internal string SecretsRoot { get; }

    /// <summary>Path of the safety config zone: fully denied to instances, no grant and no exception.</summary>
    internal string SafetyConfigRoot { get; }

    /// <summary>Path of the client policy folder: read by the gate, fully denied to instances, written only through the policy store.</summary>
    internal string PolicyRoot { get; }
}
