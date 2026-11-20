using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Server;
using Spondere.Core.Content;
using Spondere.Core.Persistence;

namespace Spondere.Client.Policy;

/// <summary>A tool policy store backed by the server over HTTP.</summary>
/// <remarks>
/// Reads and writes one blob of tool rules per instance. The whole set is replaced on every write.
/// The server resolves the user from the auth token, so the user id parameter is unused.
/// </remarks>
internal sealed class RemoteToolPolicyStore : IPolicyStore<ToolRule>
{
    private readonly ServerTransport _transport;

    internal RemoteToolPolicyStore(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ToolRule>> ReadAsync(Guid userId, string scopeId, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync($"/instances/{scopeId}/tool-policy", cancellationToken);

        if (response is null)
            return [];

        return JsonSerializer.Deserialize<List<ToolRule>>(response, SpondereJson.Options) ?? [];
    }

    /// <inheritdoc/>
    public async Task WriteAsync(Guid userId, string scopeId, IReadOnlyList<ToolRule> rules, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(rules, SpondereJson.Options);
        await _transport.PutAsync($"/instances/{scopeId}/tool-policy", body, cancellationToken);
    }
}
