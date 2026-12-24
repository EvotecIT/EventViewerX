using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EventViewerX;

internal static partial class FileSystemPathIdentity {
    /// <summary>
    /// Tells whether two paths reach the same file: through relative names, letter case, links or hard links. A file
    /// that does not exist yet is compared by its folder and name. The paths are used as they are, like any file name.
    /// </summary>
    internal static bool IsSameFile(string left, string right) =>
        string.Equals(GetPhysicalIdentity(left), GetPhysicalIdentity(right), StringComparison.Ordinal);

    internal static string GetPhysicalIdentity(string path) {
        string fullPath = Path.GetFullPath(NormalizeWindowsExtendedLengthPath(path));
        string missing = string.Empty;
        string? existing = fullPath;
        while (existing != null) {
            if (TryGetAttributes(existing, out FileAttributes attributes)) {
                bool answered = TryReadFileId(existing, out string? id);
                if (id != null) {
                    return missing.Length == 0 ? id :
                        id + "/" + (IsCaseSensitive(existing) ? missing : missing.ToUpperInvariant());
                }
                if ((attributes & FileAttributes.ReparsePoint) != 0 && ResolveLink(existing, attributes) is string target) {
                    return GetPhysicalIdentity(Path.Combine(target, missing));
                }
                if (!answered && missing.Length == 0) {
                    throw new IOException($"Cannot check whether '{existing}' is the same file as another one.");
                }
                break;
            }
            missing = Path.Combine(Path.GetFileName(existing), missing);
            existing = Path.GetDirectoryName(existing);
        }
        // The file system has no IDs. Compare the names.
        return "path:" + GetIdentity(fullPath);
    }

    private static bool TryGetAttributes(string path, out FileAttributes attributes) {
        try {
            attributes = File.GetAttributes(path);
            return true;
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException) {
            attributes = default;
            return false;
        }
    }

    /// <summary>Returns the target, also when it does not exist: writing to the link would create it.</summary>
    private static string? ResolveLink(string path, FileAttributes attributes) {
#if NET
        FileSystemInfo link = (attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(path) : new FileInfo(path);
        return link.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
#else
        throw new IOException($"Cannot resolve the link '{path}'.");
#endif
    }

    /// <summary>
    /// Reads the ID that all names of a file share. It is null where the file system has none. The result is false when
    /// that could not be found out, so another name may exist.
    /// </summary>
    private static bool TryReadFileId(string path, out string? id) {
        id = null;
        try {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                return TryReadWindowsFileId(path, out id);
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) {
                // statx has one fixed layout on every Linux architecture.
                if (Statx(-100, path, 0, 0x100, out LinuxFileId linux) != 0) {
                    // Old kernels and containers do not offer statx: EPERM or ENOSYS.
                    return Marshal.GetLastWin32Error() is 1 or 38;
                }
                if ((linux.Mask & 0x100) != 0) {
                    id = $"file:{linux.DeviceMajor:X8}:{linux.DeviceMinor:X8}:{linux.Inode:X16}";
                }
                return true;
            }
            int result = RuntimeInformation.ProcessArchitecture == Architecture.X64
                ? StatDarwin64(path, out DarwinFileId darwin)
                : StatDarwin(path, out darwin);
            if (result != 0) {
                return false;
            }
            id = $"file:{darwin.Device:X8}:{darwin.Inode:X16}";
            return true;
        } catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException) {
            return true;
        }
    }

    private static bool TryReadWindowsFileId(string path, out string? id) {
        id = null;
        string nativePath = path.StartsWith(@"\\.\", StringComparison.Ordinal) ? path :
            path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path.Substring(2) :
            WindowsExtendedLengthPrefix + path;
        // No access rights are needed to read the ID. The backup flag also opens folders. Links are followed.
        const uint BackupSemantics = 0x02000000;
        using SafeFileHandle handle = OpenMetadataHandle(nativePath, 0,
            FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) {
            return false;
        }
        // FileIdInfo holds the 128-bit ID that ReFS needs. FAT and some network shares only have the older one.
        if (GetFileInformationByHandleEx(handle, 18, out WindowsFileId info, 24) && (info.Low | info.High) != 0) {
            id = $"file:{info.Volume:X16}:{info.Low:X16}:{info.High:X16}";
            return true;
        }
        if (!GetFileInformationByHandle(handle, out WindowsFileInformation basic)) {
            return false;
        }
        if ((basic.IndexHigh | basic.IndexLow) != 0) {
            id = $"file:{basic.Volume:X8}:{basic.IndexHigh:X8}{basic.IndexLow:X8}";
            return true;
        }
        return basic.Links <= 1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowsFileId {
        public ulong Volume;
        public ulong Low;
        public ulong High;
    }

    [StructLayout(LayoutKind.Explicit, Size = 52)]
    private struct WindowsFileInformation {
        [FieldOffset(28)] public uint Volume;
        [FieldOffset(40)] public uint Links;
        [FieldOffset(44)] public uint IndexHigh;
        [FieldOffset(48)] public uint IndexLow;
    }

    // Native statx and Darwin stat64 sizes. Only the identity fields are read.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxFileId {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(136)] public uint DeviceMajor;
        [FieldOffset(140)] public uint DeviceMinor;
    }

    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct DarwinFileId {
        [FieldOffset(0)] public uint Device;
        [FieldOffset(8)] public ulong Inode;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int informationClass,
        out WindowsFileId information, uint bufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out WindowsFileInformation information);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle OpenMetadataHandle(string path, uint desiredAccess,
        FileShare shareMode, IntPtr securityAttributes, FileMode creationDisposition, uint flags,
        IntPtr templateFile);

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out LinuxFileId information);

    [DllImport("libSystem.B.dylib", EntryPoint = "stat$INODE64", SetLastError = true)]
    private static extern int StatDarwin64([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out DarwinFileId information);

    [DllImport("libSystem.B.dylib", EntryPoint = "stat", SetLastError = true)]
    private static extern int StatDarwin([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out DarwinFileId information);
}
