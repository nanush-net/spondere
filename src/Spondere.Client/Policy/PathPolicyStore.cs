using System.Text.Json;
using Spondere.Core.Content;
using Spondere.Core.Persistence;

namespace Spondere.Client.Policy;

/// <summary>Owns the policy folder's IO for filesystem rules.</summary>
/// <remarks>
/// One JSON file per (user, project) at {policyRoot}/{userId}/projects/{projectId}.json, plain text, snake_case
/// through the shared JSON profile. One rule per path.
/// <para>
/// Every write flows through <see cref="WriteRulesAsync"/>: a second write path is a defect, because the single
/// entry point is what a future signing scheme gates. The convenience methods compose it rather than write
/// themselves.
/// </para>
/// </remarks>
public sealed class PathPolicyStore
{
    private readonly string _policyRoot;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    /// <summary>Creates the store over the policy folder root.</summary>
    /// <remarks>The constructor stays internal because only this assembly composes the store.</remarks>
    /// <param name="policyRoot">Root of the client policy folder.</param>
    internal PathPolicyStore(string policyRoot)
    {
        _policyRoot = policyRoot;
    }

    /// <summary>Reads a (user, project) pair's rules.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <param name="projectId">Id of the project.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rules. Empty when the pair has no file yet. Never null.</returns>
    internal async Task<IReadOnlyList<PathRule>> ReadRulesAsync(
        string userId,
        string projectId,
        CancellationToken cancellationToken)
    {
        string path = RulesFilePath(userId, projectId);

        if (!File.Exists(path))
            return [];

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<PathRule>>(json, SpondereJson.Options) ?? [];
    }

    /// <summary>Replaces a (user, project) pair's rules as one atomic write.</summary>
    /// <remarks>The only write path. Duplicate paths collapse to the last rule given for each path.</remarks>
    /// <param name="userId">Id of the user.</param>
    /// <param name="projectId">Id of the project.</param>
    /// <param name="rules">The rules to store. The file is replaced whole.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    internal async Task WriteRulesAsync(
        string userId,
        string projectId,
        IReadOnlyList<PathRule> rules,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PathRule> collapsed = CollapseByPath(rules);
        string path = RulesFilePath(userId, projectId);

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string json = JsonSerializer.Serialize(collapsed, SpondereJson.Options);
            await AtomicWrite.WriteAllTextAsync(path, json, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Grants read-only access to a path, never downgrading an existing read-write rule.</summary>
    /// <remarks>
    /// Absent rule: adds a ReadOnly allow rule. Existing ReadOnly rule: no change. Existing ReadWrite rule: left
    /// as it is, because a knowledge base binding grants access and never narrows what the user already granted.
    /// </remarks>
    /// <param name="userId">Id of the user.</param>
    /// <param name="projectId">Id of the project.</param>
    /// <param name="path">The path to grant.</param>
    /// <param name="includeSubfolders">Whether the grant covers everything under the path.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    internal async Task GrantReadOnlyAccessAsync(
        string userId,
        string projectId,
        string path,
        bool includeSubfolders,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PathRule> existing = await ReadRulesAsync(userId, projectId, cancellationToken);

        PathRule? current = existing.FirstOrDefault(rule => rule.Path == path);

        if (current is not null && current.Type == PathRuleType.Allow)
            return;

        PathRule grant = new(path, PathRuleType.Allow, includeSubfolders, PathAccess.ReadOnly);
        List<PathRule> updated = [.. existing, grant];

        await WriteRulesAsync(userId, projectId, updated, cancellationToken);
    }

    /// <summary>Collapses a rule set to one rule per path, keeping the last given for each path.</summary>
    /// <param name="rules">The rules to collapse.</param>
    /// <returns>One rule per path. Never null.</returns>
    private static IReadOnlyList<PathRule> CollapseByPath(IReadOnlyList<PathRule> rules)
    {
        Dictionary<string, PathRule> byPath = new(StringComparer.Ordinal);

        foreach (PathRule rule in rules)
            byPath[rule.Path] = rule;

        return [.. byPath.Values];
    }

    /// <summary>Builds the rules file path for a (user, project) pair.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <param name="projectId">Id of the project.</param>
    /// <returns>The rules file path. Never null.</returns>
    private string RulesFilePath(string userId, string projectId) =>
        Path.Combine(_policyRoot, userId, "projects", $"{projectId}.json");
}
