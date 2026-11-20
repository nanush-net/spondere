using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Persistence;

namespace Spondere.Client.Policy;

/// <summary>Owns the policy folder's IO for filesystem rules.</summary>
/// <remarks>
/// One JSON file per project under the policy root, plain text, snake_case through the shared JSON
/// profile. One rule per path. The store resolves the signed-in user from a provider supplied at
/// composition, so the caller never passes a user id.
/// <para>
/// Every write flows through <see cref="WriteAsync"/>: a second write path is a defect, because the single
/// entry point is what a future signing scheme gates.
/// </para>
/// </remarks>
public sealed class FilePathPolicyStore : IPolicyStore<PathRule>
{
    private readonly string _policyRoot;
    private readonly Func<string> _userId;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    /// <summary>Creates the store over the policy root and the user-id provider.</summary>
    /// <remarks>The constructor stays internal because only this assembly composes the store.</remarks>
    /// <param name="policyRoot">Root of the client policy folder.</param>
    /// <param name="userId">Resolves the signed-in user's id as a string. Called on every read and write.</param>
    internal FilePathPolicyStore(string policyRoot, Func<string> userId)
    {
        _policyRoot = policyRoot;
        _userId = userId;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PathRule>> ReadAsync(
        string scopeId,
        CancellationToken cancellationToken)
    {
        string path = RulesFilePath(scopeId);

        if (!File.Exists(path))
            return [];

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<PathRule>>(json, SpondereJson.Options) ?? [];
    }

    /// <inheritdoc/>
    public async Task WriteAsync(
        string scopeId,
        IReadOnlyList<PathRule> rules,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PathRule> collapsed = CollapseByPath(rules);
        string path = RulesFilePath(scopeId);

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

    /// <summary>Builds the rules file path for one project.</summary>
    /// <param name="projectId">Id of the project.</param>
    /// <returns>The rules file path. Never null.</returns>
    private string RulesFilePath(string projectId) =>
        Path.Combine(_policyRoot, _userId(), "projects", $"{projectId}.json");
}
