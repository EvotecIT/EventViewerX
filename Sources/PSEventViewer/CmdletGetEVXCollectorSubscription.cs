namespace PSEventViewer;

/// <summary>Lists the event subscriptions of a Windows Event Collector.</summary>
/// <para>Shows the settings, the query and the state of each subscription, on this computer or on another one. Remote access uses the Windows identity of the caller. Use Test-EVXCollector to see whether the computers really send events.</para>
/// <example>
///   <summary>List enabled local subscriptions</summary>
///   <code>Get-EVXCollectorSubscription -EnabledOnly</code>
///   <para>Returns only enabled subscriptions from the local collector.</para>
/// </example>
/// <example>
///   <summary>Find subscriptions on a remote collector</summary>
///   <code>Get-EVXCollectorSubscription -Name '*Domain Controllers*' -MachineName WEC01</code>
///   <para>Reads the subscriptions through the Remote Registry service, with the identity of the current user.</para>
/// </example>
/// <example>
///   <summary>Check collector prerequisites</summary>
///   <code>Get-EVXCollectorSubscription -Readiness</code>
///   <para>Reports the WEC service, WinRM listener, ForwardedEvents channel, elevation, and actionable readiness issues.</para>
/// </example>
/// <example>
///   <summary>Inspect live source health</summary>
///   <code>Get-EVXCollectorSubscription -Name 'Domain controller authentication' -IncludeRuntimeStatus</code>
///   <para>Adds processed-event counters, source heartbeat timestamps, and native Windows errors to the local snapshot.</para>
/// </example>
/// <example>
///   <summary>Inspect who may forward to a source-initiated subscription</summary>
///   <code>Get-EVXCollectorSubscription -Name 'Domain controller authentication' -IncludeSourceAuthorization</code>
///   <para>Reads the local collector's authoritative subscription XML and adds the domain-computer DACL and raw certificate subject policy. This does not calculate effective authorization.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXCollectorSubscription.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXCollectorSubscription.md">New-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXCollectorSubscription.md">Set-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXCollectorSubscription.md">Enable-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Disable-EVXCollectorSubscription.md">Disable-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
[Cmdlet(VerbsCommon.Get, "EVXCollectorSubscription", DefaultParameterSetName = "Subscriptions")]
[OutputType(typeof(CollectorSubscriptionSnapshot), typeof(CollectorReadinessStatus))]
public sealed class CmdletGetEVXCollectorSubscription : AsyncPSCmdlet {
    /// <summary>Subscription names or wildcard patterns.</summary>
    [Parameter(Position = 0, ParameterSetName = "Subscriptions")]
    public string[] Name { get; set; } = new[] { "*" };

    /// <summary>Collector computers. Omit for the local computer.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true, ParameterSetName = "Subscriptions")]
    [Alias("ComputerName", "ServerName")]
    [Selection(LeaveOutTo = "use this computer")]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>Returns only enabled subscriptions.</summary>
    [Parameter(ParameterSetName = "Subscriptions")]
    public SwitchParameter EnabledOnly { get; set; }

    /// <summary>Includes current per-source runtime state and Windows error details. Runtime status is local-only.</summary>
    [Parameter(ParameterSetName = "Subscriptions")]
    public SwitchParameter IncludeRuntimeStatus { get; set; }

    /// <summary>Reads domain-computer and non-domain certificate source authorization from the local collector's authoritative subscription configuration.</summary>
    [Parameter(ParameterSetName = "Subscriptions")]
    public SwitchParameter IncludeSourceAuthorization { get; set; }

    /// <summary>Returns local WEC, WinRM listener, and ForwardedEvents readiness instead of subscription inventory.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Readiness")]
    public SwitchParameter Readiness { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        if (ParameterSetName == "Readiness") {
            WriteObject(CollectorSubscriptionManager.GetCollectorReadiness(CancelToken));
            return Task.CompletedTask;
        }
        WildcardPattern[] patterns = Name
            .Select(static value => value?.Trim() ?? string.Empty)
            .Where(static value => value.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(static value => new WildcardPattern(
                value,
                WildcardOptions.IgnoreCase |
                WildcardOptions.CultureInvariant))
            .ToArray();
        if (patterns.Length == 0) {
            throw new PSArgumentException(
                "Name requires at least one non-empty wildcard pattern.");
        }

        string?[] machines = MachineName.Length == 0
            ? new string?[] { null }
            : EventLogTarget
                .NormalizeMachineNames(MachineName)
                .ToArray();
        if (IncludeRuntimeStatus.IsPresent && machines.Any(static machine => machine != null)) {
            throw new PSArgumentException("IncludeRuntimeStatus is available only for the local collector. Run the command on a remote collector through PowerShell remoting when runtime status is required.");
        }
        if (IncludeSourceAuthorization.IsPresent && machines.Any(static machine => machine != null)) {
            throw new PSArgumentException("IncludeSourceAuthorization is available only for the local collector. Run the command on a remote collector through PowerShell remoting when source authorization is required.");
        }
        foreach (string? machineName in machines) {
            CancelToken.ThrowIfCancellationRequested();
            IReadOnlyList<CollectorSubscriptionSnapshot> snapshots =
                CollectorSubscriptionManager
                    .GetCollectorSubscriptionSnapshots(
                        machineName,
                        enabledOnly: EnabledOnly.IsPresent);
            foreach (string missing in Name.Where(name => !string.IsNullOrWhiteSpace(name) && !WildcardPattern.ContainsWildcardCharacters(name) &&
                         !snapshots.Any(snapshot => string.Equals(snapshot.SubscriptionName, name.Trim(), StringComparison.OrdinalIgnoreCase)))) {
                string kind = EnabledOnly ? "enabled subscription" : "subscription";
                WriteError(new ErrorRecord(new ItemNotFoundException($"No {kind} named '{missing}' exists on {machineName ?? Environment.MachineName}."),
                    "EVXCollectorSubscriptionNotFound", ErrorCategory.ObjectNotFound, missing));
            }
            foreach (CollectorSubscriptionSnapshot snapshot in snapshots) {
                CancelToken.ThrowIfCancellationRequested();
                if (patterns.Any(pattern =>
                        pattern.IsMatch(
                            snapshot.SubscriptionName))) {
                    if (IncludeRuntimeStatus.IsPresent) {
                        snapshot.RuntimeStatus = CollectorSubscriptionManager
                            .GetCollectorSubscriptionRuntimeStatus(snapshot.SubscriptionName, CancelToken);
                    }
                    if (IncludeSourceAuthorization.IsPresent) {
                        snapshot.SourceAuthorization = CollectorSubscriptionManager
                            .GetCollectorSourceAuthorization(snapshot.SubscriptionName, CancelToken);
                        string? authorizationDiagnostic = snapshot.SourceAuthorization?.Diagnostic;
                        if (!string.IsNullOrWhiteSpace(authorizationDiagnostic)) {
                            WriteWarning($"Subscription '{snapshot.SubscriptionName}': {authorizationDiagnostic}");
                        }
                    }
                    WriteObject(snapshot);
                }
            }
        }
        return Task.CompletedTask;
    }
}
