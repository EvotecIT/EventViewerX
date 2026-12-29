namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(20);
    // gpupdate itself waits up to 10 minutes for the policy to apply.
    private static readonly TimeSpan PolicyRefreshTimeout = TimeSpan.FromMinutes(11);
    // This starts the service, adds a listener and changes the firewall.
    private static readonly TimeSpan WinRmSetupTimeout = TimeSpan.FromMinutes(2);

    /// <summary>Reads how a service starts (Automatic, Manual or Disabled) and whether it runs. Null means this computer.</summary>
    internal static (string StartMode, bool Running) ReadService(string service, string? machine) {
        WindowsServiceInfo info = WindowsServiceControl.Read(service, machine)
            ?? throw new InvalidOperationException($"The service {service} is not installed on {machine ?? "this computer"}.");
        return (info.StartMode, info.State is WindowsServiceState.Running or WindowsServiceState.StartPending);
    }

    internal static void StartService(string service, string? machine, CancellationToken cancellationToken) =>
        Reach(WindowsServiceState.Running, WindowsServiceState.StartPending, "start",
            () => WindowsServiceControl.ReadState(service, machine), () => WindowsServiceControl.RequestStart(service, machine), service, ServiceTimeout, cancellationToken);

    internal static void StopService(string service, string? machine, CancellationToken cancellationToken) =>
        Reach(WindowsServiceState.Stopped, WindowsServiceState.StopPending, "stop",
            () => WindowsServiceControl.ReadState(service, machine), () => WindowsServiceControl.RequestStop(service, machine), service, ServiceTimeout, cancellationToken);

    /// <summary>
    /// Brings a service into a state. It asks only once the service has settled, because Windows refuses to start one that
    /// is still stopping, and it asks nothing of a service that is there already.
    /// </summary>
    internal static void Reach(
        WindowsServiceState goal, WindowsServiceState onTheWay, string verb, Func<WindowsServiceState> read, Action request, string service, TimeSpan timeout, CancellationToken cancellationToken) {

        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        bool asked = false;
        while (true) {
            cancellationToken.ThrowIfCancellationRequested();
            WindowsServiceState state = read();
            if (state == goal) { return; }
            bool settled = state is WindowsServiceState.Running or WindowsServiceState.Stopped or WindowsServiceState.Paused;
            if (settled && !asked && state != onTheWay) {
                request();
                asked = true;
                continue;
            }
            if (elapsed.Elapsed > timeout) { throw new TimeoutException($"The service {service} did not {verb} in {timeout.TotalSeconds:0} seconds."); }
            cancellationToken.WaitHandle.WaitOne(250);
        }
    }

    internal static void RefreshPolicy(CancellationToken cancellationToken) =>
        RunSystemTool("gpupdate.exe", new[] { "/target:computer", "/force" }, PolicyRefreshTimeout, cancellationToken);
}
