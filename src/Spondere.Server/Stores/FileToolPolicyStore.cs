using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Content;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>The server-side store for instance tool policy.</summary>
/// <remarks>
/// One JSON file per (user, instance) under the instance's directory. The whole set is replaced on every write
/// through one method, so a future signing scheme has one entry point to gate.
/// </remarks>
internal sealed class FileToolPolicyStore : IPolicyStore<ToolRule>
{
    private readonly ServerDataLayout _dataLayout;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    internal FileToolPolicyStore(ServerDataLayout dataLayout)
    {
        _dataLayout = dataLayout;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ToolRule>> ReadAsync(Guid userId, string scopeId, CancellationToken cancellationToken)
    {
        string path = _dataLayout.InstanceToolPolicyPath(userId.ToString(), scopeId);

        if (!File.Exists(path))
            return [];

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<ToolRule>>(json, SpondereJson.Options) ?? [];
    }

    /// <inheritdoc/>
    public async Task WriteAsync(Guid userId, string scopeId, IReadOnlyList<ToolRule> rules, CancellationToken cancellationToken)
    {
        string path = _dataLayout.InstanceToolPolicyPath(userId.ToString(), scopeId);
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
