using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;

namespace Spondere.Core.Crypto;

/// <summary>Installs a root certificate in the macOS system keychain.</summary>
/// <remarks>Both operations go through the <c>security</c> tool, which is the supported path to the system keychain.</remarks>
public sealed class MacOSTrustStoreInstaller : ITrustStoreInstaller
{
    private const string SystemKeychain = "/Library/Keychains/System.keychain";

    /// <summary>Adds a root certificate to the system keychain as a trusted root.</summary>
    /// <remarks>The install runs under <c>sudo</c>, so macOS raises its own password prompt. The keychain's own verdict is not observable from a shell launch, so the install is confirmed by checking the keychain.</remarks>
    /// <param name="rootCert">The authority root to trust.</param>
    /// <param name="cancellationToken">Cancels the install.</param>
    /// <exception cref="InvalidOperationException">The keychain does not hold the certificate after the install.</exception>
    /// <exception cref="System.ComponentModel.Win32Exception">The password prompt was dismissed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task InstallAsync(X509Certificate2 rootCert, CancellationToken cancellationToken)
    {
        string pemPath = await WritePemAsync(rootCert, cancellationToken);

        try
        {
            // Launched through the shell so macOS raises its own password prompt in a desktop
            // session; a declined prompt surfaces as a Win32Exception from the start.
            ProcessStartInfo startInfo = new("sudo")
            {
                UseShellExecute = true,
                ArgumentList =
                {
                    "security", "add-trusted-cert", "-d", "-r", "trustRoot", "-k", SystemKeychain, pemPath
                }
            };

            await CommandRunner.LaunchAsync(startInfo, cancellationToken);
        }
        finally
        {
            File.Delete(pemPath);
        }

        if (!await IsInstalledAsync(rootCert, cancellationToken))
            throw new InvalidOperationException(
                "The macOS system keychain does not hold the certificate after the install.");
    }

    /// <summary>Reports whether a root certificate is in the system keychain.</summary>
    /// <remarks>The keychain is asked for the certificate itself, not for a validated chain: a bare authority root carries no subject alternative name, so a chain check cannot succeed for it even when it is trusted.</remarks>
    /// <param name="rootCert">The authority root to check.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when the system keychain holds a certificate with the root's thumbprint.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task<bool> IsInstalledAsync(X509Certificate2 rootCert, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new("security")
        {
            UseShellExecute = false,
            ArgumentList =
            {
                "find-certificate", "-a", "-Z", "-c", rootCert.Subject, SystemKeychain
            }
        };

        // A non-zero exit is the answer "not present", not a failed check.
        CommandResult result = await CommandRunner.RunAsync(startInfo, cancellationToken);
        return result.Succeeded
            && result.Output.Contains(rootCert.Thumbprint, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> WritePemAsync(X509Certificate2 certificate, CancellationToken cancellationToken)
    {
        string path = Path.Combine(Path.GetTempPath(), $"spondere-ca-{Guid.NewGuid():N}.pem");
        await File.WriteAllTextAsync(path, certificate.ExportCertificatePem(), cancellationToken);
        return path;
    }
}
