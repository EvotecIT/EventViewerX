namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private static readonly TimeSpan ServiceStartTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Reads how a service starts (Automatic, Manual or Disabled) and whether it runs. Null means this computer.</summary>
    internal static (string StartMode, bool Running) ReadService(string service, string? machine, CancellationToken cancellationToken) {
        string configuration = RunServiceTool(machine, cancellationToken, "qc", service);
        string state = RunServiceTool(machine, cancellationToken, "query", service);
        return (ServiceValue(configuration, "START_TYPE") switch { "2" => "Automatic", "4" => "Disabled", _ => "Manual" }, ServiceValue(state, "STATE") == "4");
    }

    internal static void SetServiceStartMode(string service, string startMode, string? machine, CancellationToken cancellationToken) =>
        RunServiceTool(machine, cancellationToken, "config", service, "start=", startMode switch { "Automatic" => "auto", "Disabled" => "disabled", _ => "demand" });

    internal static void StartService(string service, string? machine, CancellationToken cancellationToken) {
        RunServiceTool(machine, cancellationToken, "start", service);
        WaitForService(service, machine, running: true, cancellationToken);
    }

    internal static void StopService(string service, string? machine, CancellationToken cancellationToken) {
        RunServiceTool(machine, cancellationToken, "stop", service);
        WaitForService(service, machine, running: false, cancellationToken);
    }

    internal static void RefreshPolicy(CancellationToken cancellationToken) =>
        RunSystemTool("gpupdate.exe", new[] { "/target:computer", "/force" }, cancellationToken);

    private static void WaitForService(string service, string? machine, bool running, CancellationToken cancellationToken) {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        // A service that is still stopping can not be started, so wait for the final state.
        while (ServiceValue(RunServiceTool(machine, cancellationToken, "query", service), "STATE") != (running ? "4" : "1")) {
            if (elapsed.Elapsed > ServiceStartTimeout) {
                throw new TimeoutException($"The service {service} did not {(running ? "start" : "stop")} in {ServiceStartTimeout.TotalSeconds:0} seconds.");
            }
            cancellationToken.WaitHandle.WaitOne(500);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private static string RunServiceTool(string? machine, CancellationToken cancellationToken, params string[] arguments) =>
        RunSystemTool("sc.exe", machine == null ? arguments : new[] { @"\\" + machine }.Concat(arguments).ToArray(), cancellationToken);

    /// <summary>Reads the number after a name such as STATE. The names and numbers are the same in every language.</summary>
    internal static string ServiceValue(string output, string name) {
        foreach (string line in output.Split('\n')) {
            string text = line.Trim();
            int separator = text.IndexOf(':');
            if (separator > 0 && text.Substring(0, separator).Trim() == name) {
                return new string(text.Substring(separator + 1).Trim().TakeWhile(char.IsDigit).ToArray());
            }
        }
        return string.Empty;
    }
}
