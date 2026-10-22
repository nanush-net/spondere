using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Spondere.Core.Crypto;

/// <summary>Installs a root certificate in the Windows machine trust store.</summary>
/// <remarks>
/// The machine store accepts a write only from an elevated process, so the client runs elevated on the run that
/// installs the root; Windows raises the UAC prompt when that process starts.
/// </remarks>
public sealed class WindowsTrustStoreInstaller : ITrustStoreInstaller
{
    /// <summary>Adds a root certificate to the machine trust store.</summary>
    /// <param name="rootCert">The authority root to trust.</param>
    /// <param name="cancellationToken">Cancels the install.</param>
    /// <exception cref="InvalidOperationException">The process is not elevated, or the store rejected the certificate.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public Task InstallAsync(X509Certificate2 rootCert, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using X509Certificate2 publicCert = WithoutPrivateKey(rootCert);
        using X509Store store = new(StoreName.Root, StoreLocation.LocalMachine);

        try
        {
            store.Open(OpenFlags.ReadWrite);
            store.Add(publicCert);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException(
                "The Windows machine trust store rejected the certificate. The client must run elevated to install it.",
                exception);
        }

        return Task.CompletedTask;
    }

    /// <summary>Reports whether a root certificate is in the machine trust store.</summary>
    /// <param name="rootCert">The authority root to check.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when a certificate with the root's thumbprint is trusted.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public Task<bool> IsInstalledAsync(X509Certificate2 rootCert, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using X509Certificate2 publicCert = WithoutPrivateKey(rootCert);
        using X509Store store = new(StoreName.Root, StoreLocation.LocalMachine);

        store.Open(OpenFlags.ReadOnly);

        bool found = store.Certificates
            .Find(X509FindType.FindByThumbprint, publicCert.Thumbprint, validOnly: false)
            .Count > 0;

        return Task.FromResult(found);
    }

    private static X509Certificate2 WithoutPrivateKey(X509Certificate2 certificate)
    {
        return X509CertificateLoader.LoadCertificate(certificate.RawData);
    }
}
