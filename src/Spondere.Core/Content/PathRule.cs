namespace Spondere.Core.Content;

/// <summary>What a rule grants on its path.</summary>
public enum PathAccess
{
    /// <summary>Read access only.</summary>
    ReadOnly,

    /// <summary>Read and write access.</summary>
    ReadWrite
}

/// <summary>Whether a rule permits or refuses its path.</summary>
public enum PathRuleType
{
    /// <summary>Permits the path.</summary>
    Allow,

    /// <summary>Refuses the path. Deny wins over allow.</summary>
    Deny
}

/// <summary>One filesystem access rule for a (user, project) pair.</summary>
/// <remarks>
/// The path is the rule's identity: two rules naming one path are one rule. Stored client-side in the policy
/// folder, plain text JSON, one file per (user, project).
/// </remarks>
public sealed record PathRule
{
    /// <summary>The rule's path, and its identity.</summary>
    public string Path { get; }

    /// <summary>Whether the rule permits or refuses the path.</summary>
    public PathRuleType Type { get; }

    /// <summary>Whether the rule covers everything under the path.</summary>
    public bool IncludeSubfolders { get; }

    /// <summary>The access the rule grants when it permits.</summary>
    public PathAccess Access { get; }

    /// <summary>Creates a path rule.</summary>
    /// <param name="path">The rule's path, and its identity.</param>
    /// <param name="type">Whether the rule permits or refuses the path.</param>
    /// <param name="includeSubfolders">Whether the rule covers everything under the path.</param>
    /// <param name="access">The access the rule grants when it permits.</param>
    public PathRule(string path, PathRuleType type, bool includeSubfolders, PathAccess access)
    {
        Path = path;
        Type = type;
        IncludeSubfolders = includeSubfolders;
        Access = access;
    }
}
