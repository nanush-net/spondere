using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Spondere.Core.Crypto;

namespace Spondere.Client.Server;

/// <summary>Builds the HTTP handler every client-to-server call shares.</summary>
/// <remarks>
/// The server presents a certificate signed by an authority it generated itself, which no operating system trusts
/// on sight. This handler is where that is settled, in one place, so no call site can be built without it.
/// <para>
/// Three cases. A pinned client compares the presented certificate against the pin and refuses anything else. An
/// unpinned client reaching loopback adopts the first certificate it sees and pins it, because a loopback
/// connection does not cross a network and has no party in the middle to intercept it. An unpinned client
/// reaching a remote address refuses: it has no basis for trusting that server, and pairing is how it gets one.
/// </para>
/// </remarks>
internal static class ServerConnection
{
    /// <summary>Creates the handler for a client-to-server connection.</summary>
    /// <param name="pin">The pin a server's certificate is validated against.</param>
    /// <param name="serverUrl">The address the client connects to, which decides the unpinned case.</param>
    /// <returns>The handler. Never null.</returns>
    internal static HttpClientHandler CreateHandler(CertificatePin pin, string serverUrl)
    {
        bool isLoopback = IsLoopback(serverUrl);

        return new HttpClientHandler
        {
            // A redirect would silently follow to another URL with this request's semantics changed
            // and the auth token reattached by same-host redirect handling. Every route called here is
            // known, so a redirect is an error, not a detour.
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, certificate, chain, errors) =>
                Validate(pin, isLoopback, certificate, chain, errors)
        };
    }

    /// <summary>Reports whether an address stays on this machine.</summary>
    /// <param name="serverUrl">The address to inspect.</param>
    /// <returns>True when the address is loopback.</returns>
    private static bool IsLoopback(string serverUrl)
        => Uri.TryCreate(serverUrl, UriKind.Absolute, out Uri? uri) && uri.IsLoopback;

    private static bool Validate(
        CertificatePin pin,
        bool isLoopback,
        X509Certificate2? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        if (certificate is null)
            return false;

        // A pin, once established, is the sole authority. It is stricter than any chain check, so the platform's
        // verdict does not enter into it.
        if (pin.IsPinned)
            return pin.Validate(certificate, chain, errors);

        if (!isLoopback)
            return false;

        // Loopback, unpinned: this is the first local connection. Nothing can sit between two processes on one
        // machine, so the certificate is adopted and pinned, and every later connection is held to it.
        // The wait is safe: this callback is synchronous and runs during a handshake, on a thread with no
        // synchronization context to deadlock against.
        pin.PinAsync(CertificatePin.FingerprintOf(certificate), CancellationToken.None)
            .GetAwaiter()
            .GetResult();

        return true;
    }
}
