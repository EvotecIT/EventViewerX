using Microsoft.Win32;

namespace EventViewerX;

/// <summary>What event forwarding reads and changes on a computer that sends events.</summary>
internal interface IEventForwardingSourceHost {
    /// <summary>Returns every entry, also one that is no text. That one is empty.</summary>
    IReadOnlyDictionary<string, string> ReadPolicy();
    void WritePolicy(string name, string? value);
    IReadOnlyDictionary<string, string> ReadRecord();
    void WriteRecord(string name, string? value);
    (string StartMode, bool Running) ReadWinRm();
    void SetWinRmStartMode(string startMode, CancellationToken cancellationToken);
    void StartWinRm(CancellationToken cancellationToken);
    void StopWinRm(CancellationToken cancellationToken);
    /// <summary>Returns the access rights of a log, or null when the computer does not have it.</summary>
    string? ReadAccess(string logName);
    /// <summary>What <see cref="RefreshForwarder"/> does, in plain words.</summary>
    string RefreshText { get; }
    /// <summary>Makes Windows read the collector settings now. Otherwise it reads them when a group policy changes.</summary>
    void RefreshForwarder(CancellationToken cancellationToken);
    void WriteAccess(string logName, string securityDescriptor);
}

/// <summary>Uses the remote registry, service and event log interfaces of Windows, so nothing has to be installed on the computer.</summary>
internal sealed class EventForwardingSourceHost : IEventForwardingSourceHost {
    private const string PolicyPath = @"SOFTWARE\Policies\Microsoft\Windows\EventLog\EventForwarding\SubscriptionManager";
    private const string RecordPath = @"SOFTWARE\Evotec\EventViewerX\Forwarding";
    private readonly string? _machine;

    internal EventForwardingSourceHost(string? machine) => _machine = EventLogTarget.IsLocalMachine(machine) ? null : machine;

    public IReadOnlyDictionary<string, string> ReadPolicy() => ReadValues(PolicyPath);
    public void WritePolicy(string name, string? value) => WriteValue(PolicyPath, name, value);
    public IReadOnlyDictionary<string, string> ReadRecord() => ReadValues(RecordPath);
    public void WriteRecord(string name, string? value) => WriteValue(RecordPath, name, value);

    public (string StartMode, bool Running) ReadWinRm() => CollectorSubscriptionManager.ReadService("WinRM", _machine);

    public void SetWinRmStartMode(string startMode, CancellationToken cancellationToken) => WindowsServiceControl.SetStartMode("WinRM", startMode, _machine);

    public void StartWinRm(CancellationToken cancellationToken) => CollectorSubscriptionManager.StartService("WinRM", _machine, cancellationToken);

    public void StopWinRm(CancellationToken cancellationToken) => CollectorSubscriptionManager.StopService("WinRM", _machine, cancellationToken);

    public string? ReadAccess(string logName) {
        try {
            ChannelPolicy? policy = EventLogChannelPolicyService.Get(logName, _machine);
            return policy == null ? null : policy.SecurityDescriptor
                ?? throw new InvalidOperationException($"The access rights of the log '{logName}' could not be read.");
        } catch (System.Diagnostics.Eventing.Reader.EventLogNotFoundException) {
            return null;
        }
    }

    public void WriteAccess(string logName, string securityDescriptor) {
        ChannelPolicyApplyResult result = EventLogChannelPolicyService.ApplyDetailed(new ChannelPolicy {
            LogName = logName,
            MachineName = _machine,
            SecurityDescriptor = securityDescriptor
        });
        if (!result.Success) { throw new InvalidOperationException(string.Join(" ", result.Errors)); }
    }

    public string RefreshText => _machine == null
        ? "Refresh the group policy so that Windows reads the setting"
        : "Restart Windows Remote Management so that it reads the setting, which closes open remote sessions";

    // Restarting the service here could close the session that this runs in.
    public void RefreshForwarder(CancellationToken cancellationToken) {
        if (_machine == null) {
            CollectorSubscriptionManager.RefreshPolicy(cancellationToken);
        } else {
            // Others need this service too, so nothing may leave it stopped.
            try {
                StopWinRm(CancellationToken.None);
            } finally {
                StartWinRm(CancellationToken.None);
            }
        }
    }

    private RegistryKey OpenMachine() {
        try {
            return _machine == null
                ? RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                : RegistryKey.OpenRemoteBaseKey(RegistryHive.LocalMachine, _machine, RegistryView.Registry64);
        } catch (IOException exception) {
            throw new InvalidOperationException($"The registry of {_machine} can't be reached. Start its Remote Registry service, or run this command on {_machine} itself. {exception.Message}", exception);
        }
    }

    private IReadOnlyDictionary<string, string> ReadValues(string path) {
        using RegistryKey machine = OpenMachine();
        using RegistryKey? key = machine.OpenSubKey(path);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in key?.GetValueNames() ?? Array.Empty<string>()) {
            values[name] = key!.GetValue(name) as string ?? string.Empty;
        }
        return values;
    }

    private void WriteValue(string path, string name, string? value) {
        using RegistryKey machine = OpenMachine();
        if (value != null) {
            using RegistryKey key = machine.CreateSubKey(path);
            key.SetValue(name, value, RegistryValueKind.String);
            return;
        }
        using (RegistryKey? key = machine.OpenSubKey(path, writable: true)) {
            if (key == null) { return; }
            key.DeleteValue(name, throwOnMissingValue: false);
        }
        // Only the keys of EventViewerX are removed when they are empty. Others may have been there before.
        if (!path.Equals(RecordPath, StringComparison.OrdinalIgnoreCase)) { return; }
        for (string current = path; !current.Equals("SOFTWARE", StringComparison.OrdinalIgnoreCase); current = Path.GetDirectoryName(current)!) {
            using (RegistryKey? key = machine.OpenSubKey(current)) {
                if (key == null || key.ValueCount + key.SubKeyCount > 0) { return; }
            }
            machine.DeleteSubKey(current, throwOnMissingSubKey: false);
        }
    }
}
