using System.Reflection;

namespace Spondere.Client.Configuration;

/// <summary>Reports the identity of this client build.</summary>
/// <remarks>
/// The version is the informational version the build stamped into the client assembly, so a release names the
/// version it was published from. The build appends the commit id as build metadata, and the value reported here
/// carries its first seven characters. The value is read once and cannot change while the process runs.
/// <para>
/// An assembly built with no informational version throws on the first access. The software development kit
/// stamps the attribute for every build of this project, so that state is a broken build, not a run condition.
/// </para>
/// </remarks>
internal static class ClientAppInfo
{
    // Seven characters, the length git uses for a short id. A full id is forty, which no status bar can show.
    private const int ShortCommitIdLength = 7;

    /// <summary>The version of this client build, with the commit id shortened for display.</summary>
    /// <value>Never null. The informational version stamped into the client assembly, with the commit id shortened.</value>
    internal static string AppVersion { get; } = ReadAppVersion();

    private static string ReadAppVersion()
    {
        string? version = typeof(ClientAppInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        // A placeholder would put a version the build never named into the status bar. Refusing to answer keeps
        // the broken build visible.
        if (string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidOperationException(
                "The client assembly carries no informational version. The build disabled assembly info generation "
                + "or overrode the version metadata; build the client with assembly info generation on.");
        }

        return ShortenCommitId(version);
    }

    /// <summary>Shortens the commit id the build appended to a version.</summary>
    /// <remarks>
    /// The build writes build metadata after a plus sign, and the commit id is the only metadata it writes. A
    /// version with no plus sign carries no commit id and is returned unchanged.
    /// </remarks>
    /// <param name="version">Version as the build stamped it.</param>
    /// <returns>The version with the commit id reduced to its first seven characters.</returns>
    private static string ShortenCommitId(string version)
    {
        string[] parts = version.Split('+', 2);

        if (parts.Length == 1)
            return version;

        string commitId = parts[1];

        return commitId.Length <= ShortCommitIdLength
            ? version
            : $"{parts[0]}/{commitId[..ShortCommitIdLength]}";
    }
}
