using System.ComponentModel;
using System.Runtime.InteropServices;

namespace EventViewerX.Native;

internal static class WindowsEventQueryDiagnostics {
    internal static void ReportFailures(
        WindowsEventNativeMethods.EventHandle query,
        NativeEventQuery eventQuery) {

        if ((eventQuery.Flags &
             WindowsEventNativeMethods.QueryFlags.TolerateQueryErrors) == 0) {
            return;
        }

        List<EventLogQueryFailure> failures = ReadFailures(query, eventQuery);
        if (failures.Count == 0) {
            return;
        }
        if (eventQuery.FailureHandler == null) {
            throw new EventLogStructuredQueryException(failures);
        }
        foreach (EventLogQueryFailure failure in failures) {
            eventQuery.FailureHandler(failure);
        }
    }

    /// <summary>
    /// Names the logs that made a query of several logs fail. Windows tells which ones only when it may skip them, so
    /// the query is opened once more that way.
    /// </summary>
    internal static string DescribeFailedSources(NativeEventQuery eventQuery) {
        if (eventQuery.Path != null ||
            (eventQuery.Flags & WindowsEventNativeMethods.QueryFlags.ChannelPath) == 0) {
            return eventQuery.DisplayName;
        }
        using WindowsEventNativeMethods.EventHandle query = WindowsEventNativeMethods.EvtQuery(
            eventQuery.Session,
            eventQuery.Path,
            eventQuery.XPath,
            eventQuery.Flags | WindowsEventNativeMethods.QueryFlags.TolerateQueryErrors);
        if (query.IsInvalid) {
            return eventQuery.DisplayName;
        }
        try {
            string[] sources = ReadFailures(query, eventQuery)
                .Select(static failure => failure.Source)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return sources.Length == 0 ? eventQuery.DisplayName : string.Join(", ", sources);
        } catch (Win32Exception) {
            return eventQuery.DisplayName;
        }
    }

    private static List<EventLogQueryFailure> ReadFailures(
        WindowsEventNativeMethods.EventHandle query,
        NativeEventQuery eventQuery) {

        string[] names = ReadStringArray(
            query,
            WindowsEventNativeMethods.QueryPropertyId.Names);
        uint[] statuses = ReadUInt32Array(
            query,
            WindowsEventNativeMethods.QueryPropertyId.Statuses);
        int count = Math.Min(names.Length, statuses.Length);
        var failures = new List<EventLogQueryFailure>();
        for (int index = 0; index < count; index++) {
            int status = unchecked((int)statuses[index]);
            if (status == 0) {
                continue;
            }

            string source = string.IsNullOrWhiteSpace(names[index])
                ? eventQuery.DisplayName
                : names[index];
            failures.Add(new EventLogQueryFailure(
                source,
                eventQuery.MachineName,
                new Win32Exception(
                    status,
                    $"The log '{source}' can't be read: {DescribeError(status)}")));
        }
        return failures;
    }

    /// <summary>Returns the text of Windows as a sentence, and what is needed when access is denied. .NET Framework leaves out the period.</summary>
    internal static string DescribeError(int error) {
        string text = new Win32Exception(error).Message.Trim();
        if (text.Length > 0 && !char.IsPunctuation(text[text.Length - 1])) { text += "."; }
        return error == 5 ? text + " An elevated session or membership in the Event Log Readers group is needed." : text;
    }

    private static string[] ReadStringArray(
        WindowsEventNativeMethods.EventHandle query,
        WindowsEventNativeMethods.QueryPropertyId propertyId) {

        return ReadProperty(
            query,
            propertyId,
            static value => DecodeStringArray(value));
    }

    private static string[] DecodeStringArray(
        WindowsEventNativeMethods.EventVariant value) {

        if (value.ScalarType !=
                WindowsEventNativeMethods.VariantType.String ||
            !value.IsArray ||
            value.PointerValue == IntPtr.Zero ||
            value.Count == 0) {
            return Array.Empty<string>();
        }

        var values = new string[value.Count];
        for (int index = 0; index < values.Length; index++) {
            IntPtr pointer = Marshal.ReadIntPtr(
                value.PointerValue,
                index * IntPtr.Size);
            values[index] = pointer == IntPtr.Zero
                ? string.Empty
                : Marshal.PtrToStringUni(pointer) ?? string.Empty;
        }
        return values;
    }

    private static uint[] ReadUInt32Array(
        WindowsEventNativeMethods.EventHandle query,
        WindowsEventNativeMethods.QueryPropertyId propertyId) {

        return ReadProperty(
            query,
            propertyId,
            static value => DecodeUInt32Array(value));
    }

    private static uint[] DecodeUInt32Array(
        WindowsEventNativeMethods.EventVariant value) {

        if (value.ScalarType !=
                WindowsEventNativeMethods.VariantType.UInt32 ||
            !value.IsArray ||
            value.PointerValue == IntPtr.Zero ||
            value.Count == 0) {
            return Array.Empty<uint>();
        }

        var values = new uint[value.Count];
        for (int index = 0; index < values.Length; index++) {
            values[index] = unchecked((uint)Marshal.ReadInt32(
                value.PointerValue,
                index * sizeof(uint)));
        }
        return values;
    }

    private static TResult ReadProperty<TResult>(
        WindowsEventNativeMethods.EventHandle query,
        WindowsEventNativeMethods.QueryPropertyId propertyId,
        Func<WindowsEventNativeMethods.EventVariant, TResult> decode) {

        _ = WindowsEventNativeMethods.EvtGetQueryInfo(
            query,
            propertyId,
            0,
            IntPtr.Zero,
            out int bufferSize);
        int error = Marshal.GetLastWin32Error();
        if (bufferSize <= 0 ||
            error != WindowsEventNativeMethods.ErrorInsufficientBuffer) {
            throw new Win32Exception(
                error,
                $"Failed to read Windows event query property '{propertyId}'.");
        }

        IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
        try {
            if (!WindowsEventNativeMethods.EvtGetQueryInfo(
                    query,
                    propertyId,
                    bufferSize,
                    buffer,
                    out _)) {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    $"Failed to read Windows event query property '{propertyId}'.");
            }
            WindowsEventNativeMethods.EventVariant value =
                Marshal.PtrToStructure<
                    WindowsEventNativeMethods.EventVariant>(buffer);
            return decode(value);
        } finally {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
