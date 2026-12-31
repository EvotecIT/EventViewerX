using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Tasks of scheduled reports in the Task Scheduler.</summary>
internal interface IReportTaskScheduler {
    void Register(string name, string xml, string? runAs);
    void Start(string name);
    void Delete(string name);

    /// <summary>Returns the state of a task, or null when it doesn't exist.</summary>
    ReportTaskState? Get(string name);
}

/// <summary>State of a task.</summary>
internal sealed class ReportTaskState {
    internal ReportTaskState(bool isRunning, bool isEnabled, DateTime? nextRun, DateTime? lastRun, int lastResult) {
        IsRunning = isRunning;
        IsEnabled = isEnabled;
        NextRun = nextRun;
        LastRun = lastRun;
        LastResult = lastResult;
    }

    internal bool IsRunning { get; }
    internal bool IsEnabled { get; }
    internal DateTime? NextRun { get; }
    internal DateTime? LastRun { get; }
    internal int LastResult { get; }
}

/// <summary>Uses the COM interface of the Task Scheduler. It needs no password and no command line.</summary>
internal sealed class ReportTaskScheduler : IReportTaskScheduler {
    internal const string FolderName = "EventViewerX";
    private const int CreateOrUpdate = 6;
    private const int LogonPassword = 1;
    private const int LogonServiceAccount = 5;
    private const int StateDisabled = 1;
    private const int StateQueued = 2;
    private const int StateRunning = 4;

    public void Register(string name, string xml, string? runAs) {
        object root = GetFolder(@"\")!;
        object folder = GetFolder(@"\" + FolderName) ?? Call(root, "CreateFolder", FolderName, null)!;
        Call(folder, "RegisterTask", name, xml, CreateOrUpdate, runAs ?? "S-1-5-18", null, runAs == null ? LogonServiceAccount : LogonPassword, null);
    }

    public void Start(string name) => Call(Find(name) ?? throw new InvalidOperationException($"The scheduled task '{name}' doesn't exist."), "Run", new object?[] { null });

    public void Delete(string name) {
        if (GetFolder(@"\" + FolderName) is not { } folder || Find(name) is not { } task) { return; }
        // A task that is still running would go on without its definition.
        Call(task, "Stop", 0);
        Call(folder, "DeleteTask", name, 0);
    }

    public ReportTaskState? Get(string name) {
        if (Find(name) is not { } task) { return null; }
        int state = Convert.ToInt32(Read(task, "State"));
        return new ReportTaskState(state is StateQueued or StateRunning, state != StateDisabled,
            ReadTime(task, "NextRunTime"), ReadTime(task, "LastRunTime"), Convert.ToInt32(Read(task, "LastTaskResult")));
    }

    // The Task Scheduler answers with a day of 1899 when there is no such run.
    private static DateTime? ReadTime(object task, string property) => Read(task, property) is DateTime time && time.Year > 2000 ? time : null;

    private static object? Find(string name) => GetFolder(@"\" + FolderName) is { } folder ? TryCall(folder, "GetTask", name) : null;

    private static object? GetFolder(string path) => TryCall(Connect(), "GetFolder", path);

#if NET
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "The type belongs to Windows and is called through COM, so trimming can't remove its members.")]
#endif
    private static object Connect() {
        RequireSupport();
#pragma warning disable CA1416 // RequireSupport has checked the platform.
        Type type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("The Task Scheduler of Windows isn't available on this computer.");
#pragma warning restore CA1416
        object service = Activator.CreateInstance(type)!;
        Call(service, "Connect");
        return service;
    }

    private static void RequireSupport() {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { throw new PlatformNotSupportedException("Scheduled reports need Windows."); }
#if NET
        if (!RuntimeFeature.IsDynamicCodeSupported) { throw new PlatformNotSupportedException("Schedule reports with the PowerShell module PSEventViewer. A native build can't use the Task Scheduler."); }
#endif
    }

    private static object? TryCall(object target, string method, params object?[] arguments) {
        try {
            return Call(target, method, arguments);
        } catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException) {
            return null;
        }
    }

    private static object? Call(object target, string method, params object?[] arguments) => Invoke(target, method, BindingFlags.InvokeMethod, arguments);

    private static object? Read(object target, string property) => Invoke(target, property, BindingFlags.GetProperty, Array.Empty<object?>());

#if NET
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The object belongs to Windows and is called through COM, so trimming can't remove its members.")]
#endif
    private static object? Invoke(object target, string member, BindingFlags kind, object?[] arguments) {
        try {
            return target.GetType().InvokeMember(member, kind, null, target, arguments, System.Globalization.CultureInfo.InvariantCulture);
        } catch (TargetInvocationException exception) when (exception.InnerException != null) {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }
}
