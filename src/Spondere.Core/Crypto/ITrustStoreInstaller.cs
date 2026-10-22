using System.Security.Cryptography.X509Certificates;

namespace Spondere.Core.Crypto;

/// <summary>Installs a certificate authority root in the operating system's trust store.</summary>
public interface ITrustStoreInstaller
{
    /// <summary>Adds a root certificate to the system trust store.</summary>
    /// <remarks>Elevation goes through the platform's own prompt, so a user who declines leaves the store untouched.</remarks>
    /// <param name="rootCert">The authority root to trust.</param>
    /// <param name="cancellationToken">Cancels the install.</param>
    /// <exception cref="InvalidOperationException">The store rejected the certificate, or elevation was not available.</exception>
    /// <exception cref="System.ComponentModel.Win32Exception">The elevation prompt was declined.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task InstallAsync(X509Certificate2 rootCert, CancellationToken cancellationToken);

    /// <summary>Reports whether a root certificate is already trusted by the system.</summary>
    /// <param name="rootCert">The authority root to check.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when the root is in the system trust store.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<bool> IsInstalledAsync(X509Certificate2 rootCert, CancellationToken cancellationToken);
}
