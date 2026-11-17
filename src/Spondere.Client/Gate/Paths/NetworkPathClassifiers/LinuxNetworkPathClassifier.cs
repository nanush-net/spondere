namespace Spondere.Client.Gate;

/// <summary>Classifies network filesystems on Linux by their filesystem type.</summary>
/// <remarks>
/// Linux reports no single "local" flag, so this classifies by a denylist: a filesystem whose type is NFS, CIFS,
/// SMB, or 9p is a network filesystem. The list is extendable, and a type the list does not name counts as local.
/// <para>
/// The filesystem type is read from the mount table for the longest mount point that contains the path, so a path
/// inside a network mount is classified by that mount rather than by the filesystem that holds its parent.
/// </para>
/// </remarks>
internal sealed class LinuxNetworkPathClassifier : INetworkPathClassifier
{
    /// <summary>The filesystem types this classifier treats as network filesystems.</summary>
    private static readonly IReadOnlySet<string> NetworkFileSystemTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "nfs",
        "nfs4",
        "cifs",
        "smb3",
        "9p",
    };

    /// <inheritdoc/>
    /// <exception cref="IOException">The mount table cannot be read.</exception>
    public bool IsNetworkPath(string canonicalPath)
    {
        string? fileSystemType = FileSystemTypeOf(canonicalPath);

        return fileSystemType is not null && NetworkFileSystemTypes.Contains(fileSystemType);
    }

    /// <summary>Reads the filesystem type of the longest mount point that contains a path.</summary>
    /// <param name="canonicalPath">The canonical path to classify.</param>
    /// <returns>The filesystem type, or null when no mount point contains the path.</returns>
    /// <exception cref="IOException">The mount table cannot be read.</exception>
    private static string? FileSystemTypeOf(string canonicalPath)
    {
        string? bestMountPoint = null;
        string? bestType = null;

        foreach (string line in File.ReadLines("/proc/self/mounts"))
        {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (fields.Length < 3)
                continue;

            string mountPoint = fields[1];

            if (!PathRuleMatcher.ContainsPath(mountPoint, canonicalPath, includeSubfolders: true))
                continue;

            if (bestMountPoint is not null && mountPoint.Length <= bestMountPoint.Length)
                continue;

            bestMountPoint = mountPoint;
            bestType = fields[2];
        }

        return bestType;
    }
}
