using System.Text.Json;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

/// <summary>The server-scope credential store, reached over the transport.</summary>
/// <remarks>
/// A server-scope endpoint dispatches on the server, so its credential has to be stored there. The server owns its
/// secrets directory, so the client writes it through HTTP rather than its file system - the same split the pool
/// stores use.
/// <para>
/// A credential is written and never read back: the exists route reports presence only, which is all the UI needs
/// and all it should have.
/// </para>
/// <para>
/// This carries a provider key to the server in a request body over TLS validated against the pinned
/// certificate, and the server writes it only for a caller authenticated by token and admin role.
/// </para>
/// </remarks>
internal sealed class RemoteSecretStore : ISecretStore
{
    private const string RoutePrefix = "/secrets";

    private readonly ServerTransport _transport;

    internal RemoteSecretStore(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Reads an endpoint's credential.</summary>
    /// <remarks>Not supported: the server never returns a credential value, so there is nothing to read here.</remarks>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always. The server does not expose credential values.</exception>
    public Task<string?> GetAsync(string endpointEntryId, CancellationToken cancellationToken)
        => throw new NotSupportedException(
            "A server-scope credential is read by the server that dispatches with it, never by a client.");

    /// <summary>Reports whether an endpoint has a credential on the server.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the server holds a credential for the endpoint.</returns>
    /// <exception cref="HttpRequestException">The server reports a failure status.</exception>
    public async Task<bool> HasAsync(string endpointEntryId, CancellationToken cancellationToken)
    {
        string response = await _transport.GetAsync(
            $"{RoutePrefix}/{Uri.EscapeDataString(endpointEntryId)}/exists", cancellationToken);

        return Deserialize<SecretExistsBody>(response).Exists;
    }

    /// <summary>Stores an endpoint's credential on the server.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="apiKey">The credential to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="HttpRequestException">The server rejects the request.</exception>
    public async Task SetAsync(string endpointEntryId, string apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(apiKey))
            throw new ArgumentException("A credential cannot be empty.", nameof(apiKey));

        SecretBody body = new(apiKey);
        await _transport.PostAsync(
            $"{RoutePrefix}/{Uri.EscapeDataString(endpointEntryId)}",
            JsonSerializer.Serialize(body, SpondereJson.Options),
            cancellationToken);
    }

    /// <summary>Moves an endpoint's credential when its entry id changes.</summary>
    /// <remarks>
    /// The value never leaves the server, so the server performs the rename on its own copy. A local substitute -
    /// re-saving a value the client does not hold - would orphan the credential and leave the endpoint
    /// dispatching unauthenticated.
    /// </remarks>
    /// <param name="fromEntryId">The entry id the credential is stored under.</param>
    /// <param name="toEntryId">The entry id to store it under.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when a credential was moved; false when the source endpoint had none.</returns>
    /// <exception cref="HttpRequestException">The server reports a failure status.</exception>
    public async Task<bool> MoveAsync(string fromEntryId, string toEntryId, CancellationToken cancellationToken)
    {
        SecretMoveBody body = new(toEntryId);
        string response = await _transport.PostAsync(
            $"{RoutePrefix}/{Uri.EscapeDataString(fromEntryId)}/move",
            JsonSerializer.Serialize(body, SpondereJson.Options),
            cancellationToken);

        return Deserialize<SecretMovedBody>(response).Moved;
    }

    /// <summary>Removes an endpoint's credential from the server.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when a credential was removed; false when the endpoint had none.</returns>
    /// <exception cref="HttpRequestException">The server reports a failure status.</exception>
    public async Task<bool> DeleteAsync(string endpointEntryId, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryDeleteAsync(
            $"{RoutePrefix}/{Uri.EscapeDataString(endpointEntryId)}", cancellationToken);

        return response is not null && Deserialize<SecretRemovedBody>(response).Removed;
    }

    private static T Deserialize<T>(string json)
        => JsonSerializer.Deserialize<T>(json, SpondereJson.Options)
           ?? throw new InvalidOperationException($"The server returned no {typeof(T).Name}.");

    /// <summary>Request body carrying a credential.</summary>
    private sealed record SecretBody(string ApiKey);

    /// <summary>Request body naming the id a credential moves to.</summary>
    private sealed record SecretMoveBody(string ToEntryId);

    /// <summary>Response body reporting credential presence.</summary>
    private sealed record SecretExistsBody(bool Exists);

    /// <summary>Response body reporting whether a credential moved.</summary>
    private sealed record SecretMovedBody(bool Moved);

    /// <summary>Response body reporting whether a credential was removed.</summary>
    private sealed record SecretRemovedBody(bool Removed);
}
