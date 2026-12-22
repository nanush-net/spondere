using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Inference;

namespace Spondere.Client.Server;

/// <summary>Lists the models of a server-scope provider by asking the server.</summary>
/// <remarks>
/// A server-scope credential lives on the server, so the probe must run there. This client only relays the
/// request: the provider entry's unqualified id travels, the answer comes back as the shared result type, and
/// the credential never crosses the wire.
/// </remarks>
internal sealed class RemoteProviderModelProbe
{
    private readonly ServerTransport _transport;

    /// <summary>Creates the relay.</summary>
    /// <param name="transport">The shared server transport; carries the auth token.</param>
    internal RemoteProviderModelProbe(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Asks the server to probe one of its provider entries.</summary>
    /// <param name="entryId">The unqualified provider entry id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The probe outcome as the server reported it. Never null.</returns>
    /// <exception cref="HttpRequestException">The server reports a failure status.</exception>
    public async Task<ModelListResult> ListAsync(string entryId, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new ProviderModelsRequest(entryId), SpondereJson.Options);
        string response = await _transport.PostAsync("/providers/models", body, cancellationToken);

        return JsonSerializer.Deserialize<ModelListResult>(response, SpondereJson.Options)
            ?? throw new InvalidOperationException("The server returned an empty model list response.");
    }

    /// <summary>Request body for the model list probe.</summary>
    private sealed record ProviderModelsRequest(string EntryId);
}
