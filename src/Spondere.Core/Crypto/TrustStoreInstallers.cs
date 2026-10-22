using System.Runtime.InteropServices;

namespace Spondere.Core.Crypto;

/// <summary>Selects the trust store installer for the running platform.</summary>
public static class TrustStoreInstallers
{
    /// <summary>Returns the installer for the running platform.</summary>
    /// <returns>The platform's installer. Never null.</returns>
    /// <exception cref="PlatformNotSupportedException">The platform is not Windows, macOS, or Linux.</exception>
    public static ITrustStoreInstaller ForCurrentPlatform()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return new WindowsTrustStoreInstaller();

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return new MacOSTrustStoreInstaller();

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return new LinuxTrustStoreInstaller();

        throw new PlatformNotSupportedException(
            $"No trust store installer exists for {RuntimeInformation.OSDescription}.");
    }
}
