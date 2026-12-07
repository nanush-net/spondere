using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Server;
using Spondere.Core.Content;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Client.Policy;

/// <summary>A dispatch policy store backed by the server over HTTP.</summary>
/// <remarks>
/// Reads and writes one blob of dispatch grants per instance. The whole set is replaced on every write.
/// The server resolves the user from the auth token.
/// </remarks>
internal sealed class RemoteDispatchPolicyStore : IPolicyStore<DispatchRule>
{
    private readonly ServerTransport _transport;

    internal RemoteDispatchPolicyStore(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<DispatchRule>> ReadAsync(string scopeId, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync($"/instances/{scopeId}/dispatch-policy", cancellationToken);

        if (response is null)
            return [];

        return JsonSerializer.Deserialize<List<DispatchRule>>(response, SpondereJson.Options) ?? [];
    }

    /// <inheritdoc/>
    public async Task WriteAsync(string scopeId, IReadOnlyList<DispatchRule> rules, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(rules, SpondereJson.Options);
        await _transport.PutAsync($"/instances/{scopeId}/dispatch-policy", body, cancellationToken);
    }
}
