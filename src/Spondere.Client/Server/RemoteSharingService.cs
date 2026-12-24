using System.Net.Http;
using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Entities;

namespace Spondere.Client.Server;

/// <summary>Reaches the server's shared-entity routes from the client.</summary>
/// <remarks>
/// The server owns the shared stores; this client only carries the request and the outcome.
/// A refusal the server wrote a message for surfaces as <see cref="ServerRefusedException"/> with that
/// message, so the browser can render it verbatim.
/// </remarks>
internal sealed class RemoteSharingService
{
    private readonly ServerTransport _transport;

    internal RemoteSharingService(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Publishes an instance to the shared store.</summary>
    /// <param name="id">Id of the instance to publish.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The published instance. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the publish and said why.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    public async Task<Instance> PublishInstanceAsync(string id, CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Post, $"/shared/instances/{Uri.EscapeDataString(id)}/publish", null, cancellationToken);

        return ReplyJson.Read<Instance>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Publishes an archetype to the shared store.</summary>
    /// <param name="id">Id of the archetype to publish.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The published archetype. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the publish and said why.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    public async Task<Archetype> PublishArchetypeAsync(string id, CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Post, $"/shared/archetypes/{Uri.EscapeDataString(id)}/publish", null, cancellationToken);

        return ReplyJson.Read<Archetype>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Publishes an archetype and its instances as one bundle.</summary>
    /// <remarks>The bundle is all-or-nothing: on refusal the exception carries the server's reason and nothing was published; on a rollback failure it names the entities left shared.</remarks>
    /// <param name="archetypeId">Id of the archetype to publish.</param>
    /// <param name="instanceIds">Ids of the instances to publish with it. May be empty.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The published bundle, as the server stored it.</returns>
    /// <exception cref="ServerRefusedException">The server refused the bundle and said why.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    public async Task<PublishBundleOutcome> PublishBundleAsync(string archetypeId, IReadOnlyList<string> instanceIds, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new PublishBundleRequest(archetypeId, instanceIds), SpondereJson.Options);

        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Post, "/shared/bundles/publish", body, cancellationToken);

        return ReplyJson.Read<PublishBundleOutcome>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Copies a shared instance into the caller's private store.</summary>
    /// <param name="id">Id of the shared instance to copy.</param>
    /// <param name="copyArchetype">Whether the referenced archetype is copied as well and the instance points at the copy.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The copied instance. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the copy and said why.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    public async Task<Instance> CopyInstanceToPrivateAsync(string id, bool copyArchetype, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new CopyToPrivateRequest(copyArchetype), SpondereJson.Options);

        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Post, $"/shared/instances/{Uri.EscapeDataString(id)}/copy", body, cancellationToken);

        return ReplyJson.Read<Instance>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Copies a shared archetype into the caller's private store.</summary>
    /// <param name="id">Id of the shared archetype to copy.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The copied archetype. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the copy and said why.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    public async Task<Archetype> CopyArchetypeToPrivateAsync(string id, CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Post, $"/shared/archetypes/{Uri.EscapeDataString(id)}/copy", null, cancellationToken);

        return ReplyJson.Read<Archetype>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Archives a shared entity into the shared archive mirror.</summary>
    /// <remarks>Admin-only on the server; the server re-reads the caller's role per request.</remarks>
    /// <param name="kind">The kind of shared entity to archive.</param>
    /// <param name="id">Id of the shared entity to archive.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when an entity was archived; false when none held the id.</returns>
    /// <exception cref="ServerRefusedException">The server refused the archive and said why.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    public async Task<bool> ArchiveSharedAsync(SharedEntityKind kind, string id, CancellationToken cancellationToken)
    {
        string segment = kind == SharedEntityKind.Instance ? "instances" : "archetypes";

        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Post, $"/shared/{segment}/{Uri.EscapeDataString(id)}/archive", null, cancellationToken);

        if (reply.StatusCode == System.Net.HttpStatusCode.NotFound)
            return false;

        _ = ServerReplyGuard.EnsureSuccess(reply);
        return true;
    }

    /// <summary>Request body for copying a shared instance into the caller's private store.</summary>
    private sealed record CopyToPrivateRequest(bool CopyArchetype);

    /// <summary>Request body for publishing a bundle.</summary>
    private sealed record PublishBundleRequest(string ArchetypeId, IReadOnlyList<string> InstanceIds);
}

/// <summary>The published bundle, as the server stored it.</summary>
/// <param name="Archetype">The published archetype, with its owner stamped.</param>
/// <param name="Instances">The published instances, with their owners stamped.</param>
internal sealed record PublishBundleOutcome(Archetype Archetype, IReadOnlyList<Instance> Instances);
