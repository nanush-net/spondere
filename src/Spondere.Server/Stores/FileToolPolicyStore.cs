using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Content;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Server.Stores;

/// <summary>The server-side store for instance tool policy.</summary>
/// <remarks>
/// One JSON file per instance under the store's root directory. The whole set is replaced on every write
/// through one method, so a future signing scheme has one entry point to gate.
/// </remarks>
internal sealed class FileToolPolicyStore : IPolicyStore<ToolRule>
{
    private readonly string _root;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    internal FileToolPolicyStore(string instancesRoot)
    {
        _root = instancesRoot;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ToolRule>> ReadAsync(string scopeId, CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, $"{scopeId}-tool-policy.json");

        if (!File.Exists(path))
            return [];

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<ToolRule>>(json, SpondereJson.Options) ?? [];
    }

    /// <inheritdoc/>
    public async Task WriteAsync(string scopeId, IReadOnlyList<ToolRule> rules, CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, $"{scopeId}-tool-policy.json");
        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);

        string json = JsonSerializer.Serialize(rules, SpondereJson.Options);

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            await AtomicWrite.WriteAllTextAsync(path, json, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }
}
