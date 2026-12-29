using System.ComponentModel;
using System.Runtime.InteropServices;

namespace EventViewerX;

internal enum WindowsServiceState : uint {
    Stopped = 1, StartPending = 2, StopPending = 3, Running = 4, ContinuePending = 5, PausePending = 6, Paused = 7
}

/// <summary>What Windows reports about a service. The start mode is Automatic, Manual or Disabled.</summary>
internal sealed class WindowsServiceInfo {
    internal WindowsServiceInfo(string startMode, WindowsServiceState state, uint processId) {
        StartMode = startMode;
        State = state;
        ProcessId = processId;
    }

    internal string StartMode { get; }
    internal WindowsServiceState State { get; }
    internal uint ProcessId { get; }
}

/// <summary>
/// Reads and changes a service on this computer or another one. The output of sc.exe is translated on some Windows
/// versions, so the numbers come from Windows directly.
/// </summary>
internal static class WindowsServiceControl {
    private const int ServiceDoesNotExist = 1060, ServiceAlreadyRunning = 1056, ServiceNotActive = 1062, AccessDenied = 5;
    private const uint Connect = 0x1, QueryConfig = 0x1, ChangeConfig = 0x2, QueryStatus = 0x4, Start = 0x10, Stop = 0x20, NoChange = 0xFFFFFFFF;

    /// <summary>Returns null when the computer does not have the service.</summary>
    internal static WindowsServiceInfo? Read(string service, string? machine) {
        using Handle? handle = Open(service, machine, QueryConfig | QueryStatus);
        if (handle == null) { return null; }
        ServiceStatusProcess status = Status(handle, service, machine);
        IntPtr buffer = Marshal.AllocHGlobal(8192);
        try {
            if (!QueryServiceConfig(handle, buffer, 8192, out _)) { throw Failure("read", service, machine); }
            uint start = (uint)Marshal.ReadInt32(buffer, 4);
            string mode = start switch {
                2 => "Automatic",
                3 => "Manual",
                4 => "Disabled",
                _ => throw new InvalidOperationException($"The service {service} has the unexpected start type {start}.")
            };
            return new WindowsServiceInfo(mode, status.State, status.ProcessId);
        } finally {
            Marshal.FreeHGlobal(buffer);
        }
    }

    internal static WindowsServiceState ReadState(string service, string? machine) {
        using Handle handle = Require(service, machine, QueryStatus);
        return Status(handle, service, machine).State;
    }

    internal static void SetStartMode(string service, string startMode, string? machine) {
        uint start = startMode switch {
            "Automatic" => 2,
            "Manual" => 3,
            "Disabled" => 4,
            _ => throw new ArgumentException($"'{startMode}' is not a start mode.", nameof(startMode))
        };
        using Handle handle = Require(service, machine, ChangeConfig);
        if (!ChangeServiceConfig(handle, NoChange, start, NoChange, null, null, IntPtr.Zero, null, null, null, null)) { throw Failure("change", service, machine); }
    }

    /// <summary>Asks a service to start. One that runs already is fine.</summary>
    internal static void RequestStart(string service, string? machine) {
        using Handle handle = Require(service, machine, Start);
        if (!StartService(handle, 0, IntPtr.Zero) && Marshal.GetLastWin32Error() != ServiceAlreadyRunning) { throw Failure("start", service, machine); }
    }

    /// <summary>Asks a service to stop. One that is stopped already is fine.</summary>
    internal static void RequestStop(string service, string? machine) {
        using Handle handle = Require(service, machine, Stop);
        if (!ControlService(handle, 1, out _) && Marshal.GetLastWin32Error() != ServiceNotActive) { throw Failure("stop", service, machine); }
    }

    private static ServiceStatusProcess Status(Handle handle, string service, string? machine) =>
        QueryServiceStatusEx(handle, 0, out ServiceStatusProcess status, (uint)Marshal.SizeOf<ServiceStatusProcess>(), out _) ? status : throw Failure("read", service, machine);

    private static Handle Require(string service, string? machine, uint access) =>
        Open(service, machine, access) ?? throw new InvalidOperationException($"The service {service} is not installed on {machine ?? "this computer"}.");

    private static Handle? Open(string service, string? machine, uint access) {
        using Handle manager = OpenSCManager(machine, null, Connect);
        if (manager.IsInvalid) { throw Failure("reach", service, machine); }
        Handle handle = OpenService(manager, service, access);
        if (!handle.IsInvalid) { return handle; }
        if (Marshal.GetLastWin32Error() == ServiceDoesNotExist) { return null; }
        throw Failure("open", service, machine);
    }

    private static Exception Failure(string action, string service, string? machine) {
        var cause = new Win32Exception(Marshal.GetLastWin32Error());
        string text = $"Could not {action} the service {service} on {machine ?? "this computer"}. {cause.Message}";
        return cause.NativeErrorCode == AccessDenied ? new UnauthorizedAccessException(text, cause) : new InvalidOperationException(text, cause);
    }

    private sealed class Handle : SafeHandle {
        public Handle() : base(IntPtr.Zero, ownsHandle: true) { }
        public override bool IsInvalid => handle == IntPtr.Zero;
        protected override bool ReleaseHandle() => CloseServiceHandle(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus {
        internal uint Type, State, Controls, ExitCode, SpecificExitCode, CheckPoint, WaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatusProcess {
        internal uint Type;
        internal WindowsServiceState State;
        internal uint Controls, ExitCode, SpecificExitCode, CheckPoint, WaitHint, ProcessId, Flags;
    }

    [DllImport("advapi32.dll", EntryPoint = "OpenSCManagerW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Handle OpenSCManager(string? machine, string? database, uint access);

    [DllImport("advapi32.dll", EntryPoint = "OpenServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Handle OpenService(Handle manager, string service, uint access);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceStatusEx(Handle service, int level, out ServiceStatusProcess status, uint size, out uint needed);

    [DllImport("advapi32.dll", EntryPoint = "QueryServiceConfigW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceConfig(Handle service, IntPtr buffer, uint size, out uint needed);

    [DllImport("advapi32.dll", EntryPoint = "ChangeServiceConfigW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChangeServiceConfig(
        Handle service, uint type, uint start, uint error, string? path, string? group, IntPtr tag, string? dependencies, string? account, string? password, string? displayName);

    [DllImport("advapi32.dll", EntryPoint = "StartServiceW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StartService(Handle service, uint count, IntPtr arguments);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ControlService(Handle service, uint control, out ServiceStatus status);
}
