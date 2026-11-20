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
/// Every write flows through <see cref="WriteAsync"/>: a second write path is a defect, because the single
/// entry point is what a future signing scheme gates.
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

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PathRule>> ReadAsync(
        Guid userId,
        string scopeId,
        CancellationToken cancellationToken)
    {
        string path = RulesFilePath(userId.ToString(), scopeId);

        if (!File.Exists(path))
            return [];

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<PathRule>>(json, SpondereJson.Options) ?? [];
    }

    /// <inheritdoc/>
    public async Task WriteAsync(
        Guid userId,
        string scopeId,
        IReadOnlyList<PathRule> rules,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PathRule> collapsed = CollapseByPath(rules);
        string path = RulesFilePath(userId.ToString(), scopeId);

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

    /// <summary>Builds the rules file path for a (user, project) pair.</summary>
    /// <param name="userId">Id of the user, rendered to its standard string form.</param>
    /// <param name="projectId">Id of the project.</param>
    /// <returns>The rules file path. Never null.</returns>
    private string RulesFilePath(string userId, string projectId) =>
        Path.Combine(_policyRoot, userId, "projects", $"{projectId}.json");
}
