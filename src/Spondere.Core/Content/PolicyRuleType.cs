namespace Spondere.Core.Content;

/// <summary>What a policy rule does with its path.</summary>
public enum PolicyRuleType
{
    /// <summary>Permits the path.</summary>
    Allow,

    /// <summary>Holds the path for human approval.</summary>
    Hitl,

    /// <summary>Refuses the path. Deny wins over allow.</summary>
    Deny
}
