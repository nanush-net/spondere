namespace Spondere.Abstractions.Policy;

/// <summary>A policy permission level. Allow, HITL, Deny</summary>
public enum PolicyRuleType
{
    /// <summary>Permits the path.</summary>
    Allow,

    /// <summary>Holds the path for human approval.</summary>
    Hitl,

    /// <summary>Refuses the path. Deny wins over allow.</summary>
    Deny
}
