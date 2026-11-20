using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Content;
using Spondere.Core.Persistence;

namespace Spondere.Client.Policy;

/// <summary>Owns the policy folder's IO for filesystem rules.</summary>
/// <remarks>
/// One JSON file per (user, project) at {policyRoot}/{userId}/projects/{projectId}.json, plain text, snake_case
/// through the shared JSON profile. One rule per path. The store keys on the user id and renders it in its
/// standard string form in one place, so one format reaches every read and every write.
/// <para>
/// Every write flows through <see cref="WriteRulesAsync"/>: a second write path is a defect, because the single
/// entry point is what a future signing scheme gates. The convenience methods compose it rather than write
/// themselves.
/// </para>
/// </remarks>
public sealed class FilePathPolicyStore : IPolicyStore<PathRule>
{
    private readonly string _policyRoot;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    /// <summary>Creates the store over the policy folder root.</summary>
    /// <remarks>The constructor stays internal because only this assembly composes the store.</remarks>
    /// <param name="policyRoot">Root of the client policy folder.</param>
    internal FilePathPolicyStore(string policyRoot)
    {
        _policyRoot = policyRoot;
    }

    /// <summary>Reads a (user, project) pair's rules.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <param name="projectId">Id of the project.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rules. Empty when the pair has no file yet. Never null.</returns>
    internal async Task<IReadOnlyList<PathRule>> ReadRulesAsync(
        Guid userId,
        string projectId,
        CancellationToken cancellationToken)
    {
        string path = RulesFilePath(userId.ToString(), projectId);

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
        Guid userId,
        string projectId,
        IReadOnlyList<PathRule> rules,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PathRule> collapsed = CollapseByPath(rules);
        string path = RulesFilePath(userId.ToString(), projectId);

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

    /// <inheritdoc/>
    Task<IReadOnlyList<PathRule>> IPolicyStore<PathRule>.ReadAsync(
        Guid userId, string scopeId, CancellationToken cancellationToken)
        => ReadRulesAsync(userId, scopeId, cancellationToken);

    /// <inheritdoc/>
    Task IPolicyStore<PathRule>.WriteAsync(
        Guid userId, string scopeId, IReadOnlyList<PathRule> rules, CancellationToken cancellationToken)
        => WriteRulesAsync(userId, scopeId, rules, cancellationToken);

    /// <summary>Builds the rules file path for a (user, project) pair.</summary>
    /// <param name="userId">Id of the user, rendered to its standard string form.</param>
    /// <param name="projectId">Id of the project.</param>
    /// <returns>The rules file path. Never null.</returns>
    private string RulesFilePath(string userId, string projectId) =>
        Path.Combine(_policyRoot, userId, "projects", $"{projectId}.json");
}
