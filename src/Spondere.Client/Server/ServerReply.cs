using System.Net;
using System.Text.Json;
using Spondere.Abstractions.Infrastructure;

namespace Spondere.Client.Server;

/// <summary>A response that callers inspect status by status instead of one where every failure throws.</summary>
/// <param name="StatusCode">The HTTP status the server returned.</param>
/// <param name="Body">The response body, empty when the server sent none.</param>
internal readonly record struct ServerReply(HttpStatusCode StatusCode, string Body)
{
    /// <summary>Reports whether the server accepted the request.</summary>
    internal bool IsSuccess => (int)StatusCode is >= 200 and < 300;
}

/// <summary>Turns a non-success <see cref="ServerReply"/> into the exception it stands for.</summary>
internal static class ServerReplyGuard
{
    /// <summary>Returns the body on success; otherwise throws with whatever the server said.</summary>
    /// <remarks>
    /// The server's refusal body carries a plain <c>error</c> message meant for the person who acted, so it is
    /// surfaced verbatim on <see cref="ServerRefusedException"/>. A body that does not carry one is reported as
    /// a transport failure instead.
    /// </remarks>
    /// <param name="reply">The response to check.</param>
    /// <returns>The response body, unchanged.</returns>
    /// <exception cref="ServerRefusedException">The server refused the request and said why.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal static string EnsureSuccess(ServerReply reply)
    {
        if (reply.IsSuccess)
            return reply.Body;

        string? reason = ReadRefusal(reply.Body);
        if (reason is not null)
            throw new ServerRefusedException(reason);

        throw new HttpRequestException($"The server answered {(int)reply.StatusCode} ({reply.StatusCode}).");
    }

    private static string? ReadRefusal(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("error", out JsonElement error)
                && error.ValueKind == JsonValueKind.String)
            {
                string? message = error.GetString();
                return string.IsNullOrWhiteSpace(message) ? null : message;
            }
        }
        catch (JsonException)
        {
            // Not JSON; the status code is all the information there is.
        }

        return null;
    }
}

/// <summary>Deserializes response bodies with the shared snake-case profile.</summary>
internal static class ReplyJson
{
    /// <summary>Deserializes a body as <typeparamref name="T"/>.</summary>
    /// <param name="json">The response body, not null.</param>
    /// <typeparam name="T">The expected shape.</typeparam>
    /// <returns>The deserialized value. Never null.</returns>
    /// <exception cref="InvalidOperationException">The body carries no value of <typeparamref name="T"/>.</exception>
    internal static T Read<T>(string json)
        => JsonSerializer.Deserialize<T>(json, SpondereJson.Options)
           ?? throw new InvalidOperationException($"The server returned no {typeof(T).Name}.");
}

/// <summary>The server refused the request and said why.</summary>
internal sealed class ServerRefusedException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The refusal, as the server wrote it. Intended to be shown to the user.</param>
    public ServerRefusedException(string message)
        : base(message)
    {
    }
}
