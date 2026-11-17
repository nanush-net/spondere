using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Spondere.Client.Gate;

/// <summary>Classifies network filesystems on macOS by the mount's local flag.</summary>
/// <remarks>
/// A mount that the platform does not report as local is a network filesystem. The check is positive: a mount the
/// platform reports as local counts as local.
/// </remarks>
internal sealed class MacNetworkPathClassifier : INetworkPathClassifier
{
    /// <summary>The mount flag the platform sets on a filesystem that lives on this machine.</summary>
    private const uint MountLocal = 0x00001000;

    /// <inheritdoc/>
    /// <exception cref="IOException">The platform query for the path's filesystem fails.</exception>
    public bool IsNetworkPath(string canonicalPath)
    {
        if (StatFs(canonicalPath, out StatFsBuffer buffer) != 0)
        {
            throw new IOException(
                $"The filesystem of '{canonicalPath}' could not be read: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        }

        return (buffer.Flags & MountLocal) == 0;
    }

    [DllImport("libc", EntryPoint = "statfs", SetLastError = true)]
    private static extern int StatFs([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out StatFsBuffer buffer);

    /// <summary>The platform's filesystem description for one mount.</summary>
    /// <remarks>
    /// The fields are declared in the platform's order, including the ones this type never reads, because the
    /// structure is read by the platform and a missing field would shift every later one.
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    private struct StatFsBuffer
    {
        /// <summary>The filesystem's block size.</summary>
        public uint BlockSize;

        /// <summary>The filesystem's preferred transfer size.</summary>
        public int IoSize;

        /// <summary>Total blocks.</summary>
        public ulong Blocks;

        /// <summary>Free blocks.</summary>
        public ulong BlocksFree;

        /// <summary>Blocks available to the caller.</summary>
        public ulong BlocksAvailable;

        /// <summary>Total file nodes.</summary>
        public ulong Files;

        /// <summary>Free file nodes.</summary>
        public ulong FilesFree;

        /// <summary>The first half of the filesystem's id.</summary>
        public int FileSystemIdFirst;

        /// <summary>The second half of the filesystem's id.</summary>
        public int FileSystemIdSecond;

        /// <summary>The user that mounted the filesystem.</summary>
        public uint Owner;

        /// <summary>The filesystem's type code.</summary>
        public uint FileSystemType;

        /// <summary>The mount's flags.</summary>
        public uint Flags;

        /// <summary>The filesystem's subtype code.</summary>
        public uint SubType;

        /// <summary>The filesystem's type name.</summary>
        public FileSystemTypeNameBuffer FileSystemTypeName;

        /// <summary>The mount point.</summary>
        public MountPathBuffer MountPoint;

        /// <summary>The device or server the mount comes from.</summary>
        public MountPathBuffer MountSource;

        /// <summary>The mount's extended flags.</summary>
        public uint ExtendedFlags;

        /// <summary>The fields the platform reserves.</summary>
        public ReservedBuffer Reserved;
    }

    /// <summary>The platform's filesystem type name buffer.</summary>
    [InlineArray(16)]
    private struct FileSystemTypeNameBuffer
    {
        private byte _first;
    }

    /// <summary>The platform's mount path buffer.</summary>
    [InlineArray(1024)]
    private struct MountPathBuffer
    {
        private byte _first;
    }

    /// <summary>The platform's reserved fields.</summary>
    [InlineArray(7)]
    private struct ReservedBuffer
    {
        private uint _first;
    }
}
