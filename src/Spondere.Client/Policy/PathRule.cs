using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Policy;

/// <summary>One filesystem access rule for a (user, project) pair.</summary>
/// <remarks>
/// Rule identity is the path: one rule per path, carrying a read cell and a write cell. Both cells are concrete
/// whenever the rule exists. Inheritance is the absence of a rule, never a stored value.
/// <para>
/// Stored client-side in the policy folder, plain text JSON, one file per (user, project). A stored path stays as
/// written, so a rule set stays portable across machines; the evaluator canonicalizes it at evaluation.
/// </para>
/// </remarks>
public sealed record PathRule
{
    /// <summary>The rule's path, and its identity.</summary>
    public string Path { get; }

    /// <summary>Whether the rule covers everything under its path.</summary>
    public bool IncludeSubfolders { get; }

    /// <summary>What a read of the path resolves to.</summary>
    /// <remarks>A read covers the read actions: read, list, stat, and exists.</remarks>
    public PolicyRuleType ReadType { get; }

    /// <summary>What a write of the path resolves to.</summary>
    /// <remarks>A write covers the write actions: write and delete.</remarks>
    public PolicyRuleType WriteType { get; }

    /// <summary>Creates a path rule.</summary>
    /// <param name="path">The rule's path, and its identity.</param>
    /// <param name="includeSubfolders">Whether the rule covers everything under its path.</param>
    /// <param name="readType">What a read of the path resolves to.</param>
    /// <param name="writeType">What a write of the path resolves to.</param>
    public PathRule(string path, bool includeSubfolders, PolicyRuleType readType, PolicyRuleType writeType)
    {
        Path = path;
        IncludeSubfolders = includeSubfolders;
        ReadType = readType;
        WriteType = writeType;
    }
}
