using System.Runtime.InteropServices;

namespace EventViewerX.Native;

/// <summary>Reads one property of a log, provider or event definition as a .NET value.</summary>
internal static unsafe class WindowsEventPropertyValue {
    private const int InitialSize = 512;

    /// <summary>Calls Windows with a buffer. Returns false and sets the last error when that failed.</summary>
    internal delegate bool Reader(int bufferSize, IntPtr buffer, out int bufferUsed);

    /// <summary>Returns the value, or null when Windows has none.</summary>
    /// <exception cref="EventLogException">Windows could not read the property.</exception>
    internal static object? Read(Reader read) {
        IntPtr* initial = stackalloc IntPtr[InitialSize / sizeof(IntPtr)];
        if (read(InitialSize, (IntPtr)initial, out int used)) {
            return Convert((WindowsEventNativeMethods.EventVariant*)initial);
        }
        int error = Marshal.GetLastWin32Error();
        if (error != WindowsEventNativeMethods.ErrorInsufficientBuffer) {
            throw EventLogException.FromError(error);
        }
        IntPtr buffer = Marshal.AllocHGlobal(used);
        try {
            return read(used, buffer, out _)
                ? Convert((WindowsEventNativeMethods.EventVariant*)buffer)
                : throw EventLogException.FromError(Marshal.GetLastWin32Error());
        } finally {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Returns a number that Windows stores without a sign.</summary>
    internal static uint ReadUInt32(Reader read) =>
        Read(read) is uint value ? value : throw MissingNumber();

    /// <inheritdoc cref="ReadUInt32"/>
    internal static ulong ReadUInt64(Reader read) =>
        Read(read) is ulong value ? value : throw MissingNumber();

    /// <summary>Returns a list, which the caller closes.</summary>
    internal static WindowsEventNativeMethods.EventHandle ReadHandle(Reader read) =>
        Read(read) as WindowsEventNativeMethods.EventHandle ?? throw MissingNumber();

    private static EventLogException MissingNumber() =>
        new("Windows returned no value for a property that always has one.");

    private static object? Convert(WindowsEventNativeMethods.EventVariant* value) {
        if (value->IsArray) {
            if (value->ScalarType != WindowsEventNativeMethods.VariantType.String) {
                throw Unexpected(value);
            }
            var items = new string[value->Count];
            for (int index = 0; index < items.Length; index++) {
                items[index] = Marshal.PtrToStringUni(((IntPtr*)value->PointerValue)[index]) ?? string.Empty;
            }
            return items;
        }
        return value->ScalarType switch {
            WindowsEventNativeMethods.VariantType.Null => null,
            WindowsEventNativeMethods.VariantType.String => Marshal.PtrToStringUni(value->PointerValue),
            WindowsEventNativeMethods.VariantType.UInt32 => value->UInt32Value,
            WindowsEventNativeMethods.VariantType.UInt64 => value->UInt64Value,
            WindowsEventNativeMethods.VariantType.Boolean => value->UInt32Value != 0,
            WindowsEventNativeMethods.VariantType.Guid => *(Guid*)value->PointerValue,
            WindowsEventNativeMethods.VariantType.FileTime => DateTime.FromFileTime(value->Int64Value),
            WindowsEventNativeMethods.VariantType.EventHandle => new WindowsEventNativeMethods.EventHandle(value->PointerValue),
            _ => throw Unexpected(value)
        };
    }

    private static EventLogException Unexpected(WindowsEventNativeMethods.EventVariant* value) =>
        new($"Windows returned a property as '{value->ScalarType}'{(value->IsArray ? " list" : string.Empty)}, which is not supported.");
}
