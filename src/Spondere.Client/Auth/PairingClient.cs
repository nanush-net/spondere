using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Spondere.Core.Crypto;

namespace Spondere.Client.Auth;

/// <summary>Establishes trust in a remote server before this client has an account on it.</summary>
/// <remarks>
/// The token the admin hands over carries the server's address, the certificate fingerprint it should present, and
/// a secret. This class turns that into a trusted connection and a stored pin.
/// <para>
/// The order matters and is the whole security property. The client first opens a connection whose certificate
/// validation is answered by the fingerprint from the token - not by the pin, and not by the operating system. If
/// the server presents anything else, the handshake fails and nothing further is sent. Only over that verified
/// channel does the secret travel.
/// </para>
/// <para>
/// A token that parses but does not work leaves the client unpaired, so a retry needs a new token from the admin.
/// </para>
/// </remarks>
internal sealed class PairingClient
{
    private static readonly JsonSerializerOptions WireJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly CertificatePin _pin;

    internal PairingClient(CertificatePin pin)
    {
        _pin = pin;
    }

    /// <summary>Pairs this client with the server a token names.</summary>
    /// <param name="pairingToken">The token string the admin supplied.</param>
    /// <param name="cancellationToken">Cancels the exchange.</param>
    /// <returns>The outcome, which is a value rather than an exception because a bad token is expected. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<PairingResult> PairAsync(string pairingToken, CancellationToken cancellationToken)
    {
        if (!PairingToken.TryParse(pairingToken, out PairingToken parsed))
            return PairingResult.Rejected(PairingFailure.MalformedToken);

        string serverUrl = $"https://{parsed.Address}";

        // The handler is built here rather than taken from the container on purpose: its validation is the
        // fingerprint from the token, which exists only for this one exchange. The shared handler validates against
        // the pin, which is what this exchange is trying to establish.
        using HttpClientHandler handler = new()
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate is not null
                && string.Equals(
                    CertificatePin.FingerprintOf(certificate),
                    parsed.Fingerprint,
                    StringComparison.Ordinal)
        };

        using HttpClient httpClient = new(handler);

        try
        {
            using StringContent content = new(
                JsonSerializer.Serialize(new PairBody(parsed.Secret), WireJsonOptions),
                Encoding.UTF8,
                "application/json");

            using HttpResponseMessage response = await httpClient.PostAsync(
                $"{serverUrl}/auth/pair", content, cancellationToken);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest)
                return PairingResult.Rejected(PairingFailure.TokenRefused);

            response.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException)
        {
            // A failed handshake lands here: the certificate did not match the fingerprint in the token, so the
            // connection never got as far as sending the secret. That is the attack this flow exists to stop.
            return PairingResult.Rejected(PairingFailure.CertificateMismatch);
        }

        await _pin.PinAsync(parsed.Fingerprint, cancellationToken);

        return PairingResult.Accepted(serverUrl);
    }

    private sealed record PairBody(string Secret);
}

/// <summary>Why pairing failed.</summary>
internal enum PairingFailure
{
    /// <summary>The pasted string is not a pairing token.</summary>
    MalformedToken,

    /// <summary>The server refused the secret: unknown, expired, or already used.</summary>
    TokenRefused,

    /// <summary>The server's certificate did not match the fingerprint the token named.</summary>
    CertificateMismatch
}

/// <summary>The outcome of one pairing attempt.</summary>
internal sealed class PairingResult
{
    private PairingResult(bool paired, string? serverUrl, PairingFailure? failure)
    {
        Paired = paired;
        ServerUrl = serverUrl;
        Failure = failure;
    }

    /// <summary>Whether the client is now paired.</summary>
    internal bool Paired { get; }

    /// <summary>The server this client is paired with, or null when pairing failed.</summary>
    internal string? ServerUrl { get; }

    /// <summary>The reason pairing failed, or null when it succeeded.</summary>
    internal PairingFailure? Failure { get; }

    /// <summary>Creates a paired outcome.</summary>
    /// <param name="serverUrl">The server the client is now paired with.</param>
    /// <returns>The outcome. Never null.</returns>
    internal static PairingResult Accepted(string serverUrl) => new(true, serverUrl, null);

    /// <summary>Creates a failed outcome.</summary>
    /// <param name="failure">The reason pairing failed.</param>
    /// <returns>The outcome. Never null.</returns>
    internal static PairingResult Rejected(PairingFailure failure) => new(false, null, failure);
}
