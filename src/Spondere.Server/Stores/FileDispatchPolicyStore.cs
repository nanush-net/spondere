using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Content;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Server.Stores;

/// <summary>The server-side store for instance dispatch grants.</summary>
/// <remarks>
/// One JSON file per instance under the store's root directory. The whole set is replaced on every write
/// through one method, so a future signing scheme has one entry point to gate.
/// </remarks>
internal sealed class FileDispatchPolicyStore : IPolicyStore<DispatchRule>
{
    private readonly string _root;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    internal FileDispatchPolicyStore(string instancesRoot)
    {
        _root = instancesRoot;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<DispatchRule>> ReadAsync(string scopeId, CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, $"{scopeId}-dispatch-policy.json");

        if (!File.Exists(path))
            return [];

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<DispatchRule>>(json, SpondereJson.Options) ?? [];
    }

    /// <inheritdoc/>
    public async Task WriteAsync(string scopeId, IReadOnlyList<DispatchRule> rules, CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, $"{scopeId}-dispatch-policy.json");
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
