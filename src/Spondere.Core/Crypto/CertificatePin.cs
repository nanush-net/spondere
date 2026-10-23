using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Spondere.Core.Persistence;

namespace Spondere.Core.Crypto;

/// <summary>Trusts a server certificate only when it matches a fingerprint this client has pinned.</summary>
/// <remarks>
/// A self-signed server is trusted by nobody by default, and the platform validator has no way to learn otherwise.
/// So the client pins: the first connection that is proved to reach the right server records that certificate's
/// SHA-256 fingerprint, and every later connection must present the same one.
/// <para>
/// The pin is checked on the certificate the server actually presented, before any request is written. A party in
/// the middle presents its own certificate, which has a different fingerprint, so the connection fails at the
/// handshake rather than after a credential has been sent.
/// </para>
/// <para>
/// A pin that stops matching means the server was reinstalled or replaced. That is refused rather than re-pinned:
/// silently adopting a new certificate is exactly the outcome pinning exists to prevent.
/// </para>
/// </remarks>
public sealed class CertificatePin
{
    private readonly string _pinFilePath;
    private readonly Lock _gate = new();

    private string? _fingerprint;

    /// <summary>Creates a pin over the file it is stored in.</summary>
    /// <param name="pinFilePath">Path of the pin file. Created when a fingerprint is pinned.</param>
    public CertificatePin(string pinFilePath)
    {
        _pinFilePath = pinFilePath;
    }

    /// <summary>Reports whether a fingerprint has been pinned.</summary>
    /// <returns>True when this client already trusts a server certificate.</returns>
    public bool IsPinned
    {
        get
        {
            lock (_gate)
                return Load() is not null;
        }
    }

    /// <summary>Pins a fingerprint, replacing any existing one.</summary>
    /// <param name="fingerprint">The fingerprint to trust. Cannot be null or empty.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ArgumentException"><paramref name="fingerprint"/> is null or empty.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task PinAsync(string fingerprint, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(fingerprint))
            throw new ArgumentException("A fingerprint cannot be empty.", nameof(fingerprint));

        Directory.CreateDirectory(Path.GetDirectoryName(_pinFilePath)!);
        await AtomicWrite.WriteAllTextAsync(_pinFilePath, fingerprint, cancellationToken);

        lock (_gate)
            _fingerprint = fingerprint;
    }

    /// <summary>Computes the fingerprint this pin compares against.</summary>
    /// <param name="certificate">The certificate to fingerprint.</param>
    /// <returns>The lower-case hex SHA-256 of the certificate's raw bytes. Never null.</returns>
    public static string FingerprintOf(X509Certificate2 certificate)
        => Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));

    /// <summary>Validates a presented certificate against the pin.</summary>
    /// <remarks>
    /// A certificate that arrives when nothing is pinned is refused: an unpinned client has no basis for trusting
    /// any server, and accepting the first one would make pinning decorative.
    /// </remarks>
    /// <param name="certificate">The certificate the server presented.</param>
    /// <param name="chain">The chain the platform built for it. Not used: a self-signed certificate has none.</param>
    /// <param name="errors">The platform's own verdict. Not used: it rejects every self-signed certificate.</param>
    /// <returns>True when the presented fingerprint matches the pinned one.</returns>
    public bool Validate(
        X509Certificate2? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        if (certificate is null)
            return false;

        string? pinned;

        lock (_gate)
            pinned = Load();

        if (pinned is null)
            return false;

        return string.Equals(FingerprintOf(certificate), pinned, StringComparison.Ordinal);
    }

    private string? Load()
    {
        if (_fingerprint is not null)
            return _fingerprint;

        if (!File.Exists(_pinFilePath))
            return null;

        _fingerprint = File.ReadAllText(_pinFilePath).Trim();
        return _fingerprint.Length == 0 ? null : _fingerprint;
    }
}
