using System.Runtime.InteropServices;

namespace Spondere.Client.Gate;

/// <summary>Classifies network filesystems on Windows by the drive type.</summary>
/// <remarks>
/// A drive whose type is remote is a network filesystem. The check is positive: a drive type the platform does not
/// report as remote counts as local.
/// <para>
/// A UNC path names a share directly and carries no drive letter, so it is a network path whatever the platform
/// reports for it.
/// </para>
/// </remarks>
internal sealed class WindowsNetworkPathClassifier : INetworkPathClassifier
{
    /// <summary>The drive type the platform reports for a drive reached over a network.</summary>
    private const uint DriveRemote = 4;

    /// <summary>The prefix a UNC path carries.</summary>
    private const string UncPrefix = @"\\";

    /// <inheritdoc/>
    public bool IsNetworkPath(string canonicalPath)
    {
        if (canonicalPath.StartsWith(UncPrefix, StringComparison.Ordinal))
            return true;

        string? root = Path.GetPathRoot(canonicalPath);

        return root is not null && GetDriveType(root) == DriveRemote;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetDriveTypeW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint GetDriveType([MarshalAs(UnmanagedType.LPWStr)] string rootPathName);
}
