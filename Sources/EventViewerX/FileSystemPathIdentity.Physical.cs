using System.Runtime.InteropServices;
using System.Text;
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
                if (TryReadFileId(existing, out string? id)) {
                    return missing.Length == 0 ? id! :
                        id + "/" + (IsCaseSensitive(existing) ? missing : missing.ToUpperInvariant());
                }
                if ((attributes & FileAttributes.ReparsePoint) != 0 && ResolveLink(existing, attributes) is string target) {
                    return GetPhysicalIdentity(Path.Combine(target, missing));
                }
                if (missing.Length == 0) {
                    throw new IOException($"Cannot check whether '{existing}' is the same file as another one.");
                }
                break;
            }
            missing = Path.Combine(Path.GetFileName(existing), missing);
            existing = Path.GetDirectoryName(existing);
        }
        // The folder of a new file cannot be read. Compare the names.
        return "path:" + GetIdentity(fullPath);
    }

    /// <summary>Returns false for a missing entry. Every other failure is an error, since the file may have another name.</summary>
    private static bool TryGetAttributes(string path, out FileAttributes attributes) {
        try {
            attributes = File.GetAttributes(path);
            return true;
        } catch (Exception exception) when (IsMissing(exception)) {
            attributes = default;
            return false;
        }
    }

    private static bool IsMissing(Exception exception) =>
        exception is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException or NotSupportedException ||
        // An offline drive or share holds nothing to overwrite. The reader reports it, and other inputs can still be read.
        exception is IOException && RuntimeInformation.IsOSPlatform(OSPlatform.Windows) &&
        (exception.HResult & 0xFFFF) is 15 or 21 or 53 or 67 or 1231;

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
    /// Reads the ID that all names of a file share. The result is false when there is none, so another name may exist.
    /// </summary>
    private static bool TryReadFileId(string path, out string? id) {
        id = null;
        try {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                return TryReadWindowsFileId(path, out id);
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) {
                return TryReadLinuxFileId(path, out id);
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
            return false;
        }
    }

    private static bool TryReadLinuxFileId(string path, out string? id) {
        id = null;
        if (IntPtr.Size == 8) {
            try {
                if (StatLinux(path, out LinuxStat information) != 0) {
                    return false;
                }
                id = $"file:{information.Device:X16}:{information.Inode:X16}";
                return true;
            } catch (EntryPointNotFoundException) {
                // glibc before 2.33 does not export stat, but it has statx.
            }
        }
        if (Statx(-100, path, 0, 0x100, out LinuxFileId extended) != 0 || (extended.Mask & 0x100) == 0) {
            return false;
        }
        id = $"file:{extended.DeviceMajor:X8}:{extended.DeviceMinor:X8}:{extended.Inode:X16}";
        return true;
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
        // This drive has no IDs. The final path is the same through every folder link, drive letter and letter case.
        var name = new StringBuilder(32768);
        uint length = GetFinalPathNameByHandle(handle, name, (uint)name.Capacity, 2);
        if (basic.Links > 1 || length == 0 || length >= name.Capacity) {
            return false;
        }
        id = "path:" + name;
        return true;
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

    // The native structures are larger than the identity fields that are read. 64-bit Linux starts with these two.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxStat {
        [FieldOffset(0)] public ulong Device;
        [FieldOffset(8)] public ulong Inode;
    }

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

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, uint capacity, uint flags);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle OpenMetadataHandle(string path, uint desiredAccess,
        FileShare shareMode, IntPtr securityAttributes, FileMode creationDisposition, uint flags,
        IntPtr templateFile);

    [DllImport("libc", EntryPoint = "stat", SetLastError = true)]
    private static extern int StatLinux([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out LinuxStat information);

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out LinuxFileId information);

    [DllImport("libSystem.B.dylib", EntryPoint = "stat$INODE64", SetLastError = true)]
    private static extern int StatDarwin64([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out DarwinFileId information);

    [DllImport("libSystem.B.dylib", EntryPoint = "stat", SetLastError = true)]
    private static extern int StatDarwin([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out DarwinFileId information);
}
