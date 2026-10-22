using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;

namespace Spondere.Core.Crypto;

/// <summary>Installs a root certificate in the Linux system trust store.</summary>
/// <remarks>
/// Each distribution family keeps its own anchor directory and rebuilds the bundle with its own tool, so the
/// install writes the anchor the running distribution reads and then runs that distribution's update command
/// under <c>sudo</c>, which raises the terminal password prompt.
/// </remarks>
public sealed class LinuxTrustStoreInstaller : ITrustStoreInstaller
{
    private const string OsReleasePath = "/etc/os-release";
    private const string AnchorFileName = "spondere-local-ca.crt";

    /// <summary>Adds a root certificate to the system trust store.</summary>
    /// <param name="rootCert">The authority root to trust.</param>
    /// <param name="cancellationToken">Cancels the install.</param>
    /// <exception cref="InvalidOperationException">The distribution is not recognized, or a command failed.</exception>
    /// <exception cref="System.ComponentModel.Win32Exception">The password prompt was dismissed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task InstallAsync(X509Certificate2 rootCert, CancellationToken cancellationToken)
    {
        DistroAnchor anchor = await ResolveAnchorAsync(cancellationToken);

        string sourcePath = Path.Combine(Path.GetTempPath(), $"spondere-ca-{Guid.NewGuid():N}.crt");
        await File.WriteAllTextAsync(sourcePath, rootCert.ExportCertificatePem(), cancellationToken);

        try
        {
            string destinationPath = Path.Combine(anchor.AnchorDirectory, AnchorFileName);

            // Not launched through the shell: sudo prompts on the controlling terminal either
            // way, and staying off the shell keeps the exit code and the error text readable.
            ProcessStartInfo copy = new("sudo")
            {
                UseShellExecute = false,
                ArgumentList = { "install", "-m", "644", sourcePath, destinationPath }
            };

            CommandResult copyResult = await CommandRunner.RunAsync(copy, cancellationToken);
            if (!copyResult.Succeeded)
                throw new InvalidOperationException(
                    $"The certificate could not be written to {anchor.AnchorDirectory}: {Describe(copyResult)}");

            ProcessStartInfo update = new("sudo")
            {
                UseShellExecute = false,
                ArgumentList = { anchor.UpdateCommand }
            };

            CommandResult updateResult = await CommandRunner.RunAsync(update, cancellationToken);
            if (!updateResult.Succeeded)
                throw new InvalidOperationException(
                    $"{anchor.UpdateCommand} failed to rebuild the trust bundle: {Describe(updateResult)}");
        }
        finally
        {
            File.Delete(sourcePath);
        }
    }

    /// <summary>Reports whether a root certificate is installed as a system anchor.</summary>
    /// <param name="rootCert">The authority root to check.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when the distribution's anchor directory holds this root.</returns>
    /// <exception cref="InvalidOperationException">The distribution is not recognized.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task<bool> IsInstalledAsync(X509Certificate2 rootCert, CancellationToken cancellationToken)
    {
        DistroAnchor anchor = await ResolveAnchorAsync(cancellationToken);
        string anchorPath = Path.Combine(anchor.AnchorDirectory, AnchorFileName);

        if (!File.Exists(anchorPath))
            return false;

        string installedPem = await File.ReadAllTextAsync(anchorPath, cancellationToken);
        return installedPem.Trim() == rootCert.ExportCertificatePem().Trim();
    }

    private static string Describe(CommandResult result)
    {
        return string.IsNullOrWhiteSpace(result.ErrorOutput)
            ? $"exit code {result.ExitCode}"
            : $"exit code {result.ExitCode}: {result.ErrorOutput.Trim()}";
    }

    private static async Task<DistroAnchor> ResolveAnchorAsync(CancellationToken cancellationToken)
    {
        string osRelease = File.Exists(OsReleasePath)
            ? await File.ReadAllTextAsync(OsReleasePath, cancellationToken)
            : "";

        string id = ReadField(osRelease, "ID");
        string idLike = ReadField(osRelease, "ID_LIKE");

        // ID_LIKE covers derivatives: Linux Mint reports ID=linuxmint with ID_LIKE=ubuntu, and
        // CentOS Stream reports ID_LIKE="rhel centos fedora".
        if (Matches(id, idLike, "debian") || Matches(id, idLike, "ubuntu"))
            return new DistroAnchor("/usr/local/share/ca-certificates", "update-ca-certificates");

        if (Matches(id, idLike, "rhel") || Matches(id, idLike, "fedora") || Matches(id, idLike, "centos"))
            return new DistroAnchor("/etc/pki/ca-trust/source/anchors", "update-ca-trust");

        if (Matches(id, idLike, "arch"))
            return new DistroAnchor("/etc/ca-certificates/trust-source/anchors", "trust extract-compat");

        throw new InvalidOperationException(
            $"No trust store anchor is known for this distribution (ID={id}, ID_LIKE={idLike}).");
    }

    private static bool Matches(string id, string idLike, string family)
    {
        return string.Equals(id, family, StringComparison.OrdinalIgnoreCase)
            || idLike.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(like => string.Equals(like, family, StringComparison.OrdinalIgnoreCase));
    }

    private static string ReadField(string osRelease, string field)
    {
        string prefix = $"{field}=";

        foreach (string line in osRelease.Split('\n'))
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
                continue;

            return line[prefix.Length..].Trim().Trim('"');
        }

        return "";
    }

    /// <summary>The anchor directory and rebuild command of one distribution family.</summary>
    private sealed class DistroAnchor
    {
        internal DistroAnchor(string anchorDirectory, string updateCommand)
        {
            AnchorDirectory = anchorDirectory;
            UpdateCommand = updateCommand;
        }

        /// <summary>Directory the distribution's trust bundle is built from.</summary>
        internal string AnchorDirectory { get; }

        /// <summary>Command that rebuilds the distribution's trust bundle.</summary>
        internal string UpdateCommand { get; }
    }
}
