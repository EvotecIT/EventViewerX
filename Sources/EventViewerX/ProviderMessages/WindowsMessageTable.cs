using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace EventViewerX.Native;

/// <summary>
/// Reads every text of a message table in a program file. Windows lists no events for older providers such as
/// MsiInstaller, and none of the %%1234 codes of any provider, so this is the only place that has them.
/// </summary>
internal static class WindowsMessageTable {
    private const int MessageTableType = 11;
    private const uint AsImageResource = 0x20;
    private const uint AsDataFile = 0x2;
    private const int BlockSize = 12;
    private const ushort Unicode = 1;

    /// <summary>
    /// Reads the texts of one file in one language, or in the language that Windows chooses for the number 0. The file
    /// is opened as data, so none of its code runs. Returns nothing when the file or its table is missing.
    /// </summary>
    internal static IReadOnlyDictionary<uint, string> Read(string path, int language = 0) => Parse(ReadResource(path, (IntPtr)MessageTableType, language));

    /// <summary>Reads the compiled manifest of the providers in a program file, or nothing when it has none.</summary>
    internal static byte[] ReadManifest(string path) {
        IntPtr type = Marshal.StringToHGlobalUni("WEVT_TEMPLATE");
        try {
            return ReadResource(path, type, 0);
        } finally {
            Marshal.FreeHGlobal(type);
        }
    }

    private static byte[] ReadResource(string path, IntPtr type, int language) {
        IntPtr module = LoadLibraryEx(Environment.ExpandEnvironmentVariables(path), IntPtr.Zero, AsImageResource | AsDataFile);
        if (module == IntPtr.Zero) {
            return Array.Empty<byte>();
        }
        try {
            IntPtr resource = FindResourceEx(module, type, (IntPtr)1, unchecked((ushort)language));
            IntPtr loaded = resource == IntPtr.Zero ? IntPtr.Zero : LoadResource(module, resource);
            IntPtr data = loaded == IntPtr.Zero ? IntPtr.Zero : LockResource(loaded);
            if (data == IntPtr.Zero) {
                return Array.Empty<byte>();
            }
            var bytes = new byte[SizeofResource(module, resource)];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            return bytes;
        } finally {
            FreeLibrary(module);
        }
    }

    /// <summary>Reads the table itself. A damaged entry ends its block, and the other blocks are still read.</summary>
    internal static IReadOnlyDictionary<uint, string> Parse(ReadOnlySpan<byte> table) {
        var texts = new Dictionary<uint, string>();
        if (table.Length < 4) {
            return texts;
        }
        uint blocks = Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(table), (uint)(table.Length - 4) / BlockSize);
        for (int block = 0; block < blocks; block++) {
            ReadOnlySpan<byte> header = table.Slice(4 + block * BlockSize, BlockSize);
            uint first = BinaryPrimitives.ReadUInt32LittleEndian(header);
            uint last = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(4));
            long offset = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(8));
            for (long id = first; id <= last && offset + 4 <= table.Length; id++) {
                ReadOnlySpan<byte> entry = table.Slice((int)offset);
                int length = BinaryPrimitives.ReadUInt16LittleEndian(entry);
                if (length < 4 || length > entry.Length) {
                    break;
                }
                ReadOnlySpan<byte> text = entry.Slice(4, length - 4);
                bool unicode = BinaryPrimitives.ReadUInt16LittleEndian(entry.Slice(2)) == Unicode;
                texts[(uint)id] = (unicode ? Encoding.Unicode.GetString(text.ToArray()) : ReadAnsi(text.ToArray())).TrimEnd('\0');
                offset += length;
            }
        }
        return texts;
    }

    /// <summary>In .NET, Encoding.Default is UTF-8 and not the code page of Windows.</summary>
    private static string ReadAnsi(byte[] text) {
        GCHandle pinned = GCHandle.Alloc(text, GCHandleType.Pinned);
        try {
            return Marshal.PtrToStringAnsi(pinned.AddrOfPinnedObject(), text.Length) ?? string.Empty;
        } finally {
            pinned.Free();
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "LoadLibraryExW")]
    private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "FindResourceExW")]
    private static extern IntPtr FindResourceEx(IntPtr module, IntPtr type, IntPtr name, ushort language);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LockResource(IntPtr resource);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SizeofResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr module);
}
