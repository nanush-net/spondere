namespace Spondere.Abstractions.Capabilities;

/// <summary>How long a capability instance lives and when the engine creates it.</summary>
/// <remarks>
/// The capability's designer picks the scope; a node author cannot extend the set.
/// </remarks>
public enum CapabilityScope
{
    /// <summary>One instance per process, registered at composition time.</summary>
    Application,

    /// <summary>One instance per run, created by a factory at run start.</summary>
    Run,

    /// <summary>One instance per node per run, created by a factory at node start.</summary>
    Node
}
