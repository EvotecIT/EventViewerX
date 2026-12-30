namespace PSEventViewer;

/// <summary>Checks whether computers are set up to log and deliver the events you need.</summary>
/// <para>Looks at the logs, the audit policy, events that were really written and the settings of providers, and changes nothing. What can not be read for lack of permission is reported as Unknown.</para>
/// <example>
///   <summary>Assess NTLMv1 and weak Kerberos monitoring on the local machine</summary>
///   <code>Test-EVXReadiness -Type ADUserLogonNTLMv1, KerberosServiceTicket</code>
///   <para>No Active Directory discovery occurs when a target is omitted.</para>
/// </example>
/// <example>
///   <summary>Check the whole forest</summary>
///   <code>Test-EVXReadiness -Scenario DailyActiveDirectoryReport -ActiveDirectory CurrentForest</code>
///   <para>Returns a result for each domain and each domain controller.</para>
/// </example>
/// <example>
///   <summary>Check a Windows Event Collector</summary>
///   <code>Test-EVXReadiness -Scenario AuthenticationMonitoring -Collector WEC01 -SubscriptionName EventViewerX-Authentication -ActiveDirectory CurrentForest</code>
///   <para>Reads the Forwarded Events log. On the collector itself, it also shows which domain controllers do not take part in the subscriptions.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXReadiness.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXRequirement.md">Get-EVXRequirement</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXTarget.md">Get-EVXTarget</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXKerberosImpact.md">Get-EVXKerberosImpact</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsDiagnostic.Test, "EVXReadiness", DefaultParameterSetName = "Type")]
[OutputType(typeof(EventReadinessReport))]
public sealed class CmdletTestEVXReadiness : AsyncPSCmdlet {
    /// <summary>Event types that you want to collect.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Type")]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>Built-in workflow scenario to assess.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Scenario")]
    [ValidateNotNull]
    public EventReadinessScenario Scenario { get; set; }

    /// <summary>Where to look for computers. Without it, only this computer.</summary>
    [Parameter]
    public EventTargetDiscoveryScope ActiveDirectory { get; set; } = EventTargetDiscoveryScope.LocalMachine;

    /// <summary>DNS name required by Domain or Forest scope.</summary>
    [Parameter]
    public string? Name { get; set; }

    /// <summary>Traverses forest trusts only when forest discovery was explicitly selected.</summary>
    [Parameter]
    public SwitchParameter IncludeTrustedForests { get; set; }

    /// <summary>Windows Event Collector assessed instead of direct source computers.</summary>
    [Parameter]
    public string? Collector { get; set; }

    /// <summary>WEC subscription inspected for configuration and runtime source coverage.</summary>
    [Parameter]
    public string? SubscriptionName { get; set; }

    /// <summary>Additional expected source computers for WEC runtime coverage.</summary>
    [Parameter]
    public string[] ExpectedSource { get; set; } = Array.Empty<string>();

    /// <summary>Credential used only for named directory discovery.</summary>
    [Credential]
    [Parameter]
    public PSCredential? DirectoryCredential { get; set; }

    /// <summary>Credential used only for remote Event Log probes.</summary>
    [Credential]
    [Parameter]
    public PSCredential? EventLogCredential { get; set; }

    /// <summary>Authentication package for remote Event Log probes.</summary>
    [Parameter]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>Total directory discovery budget in milliseconds.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int DiscoveryTimeoutMs { get; set; } = 30000;

    /// <summary>Most domains to look at.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumDomainCount { get; set; } = 64;

    /// <summary>Most computers to return.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumTargetCount { get; set; } = 1024;

    /// <summary>Budget for each native Event Log probe in milliseconds.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int ProbeTimeoutMs { get; set; } = 15000;

    /// <summary>Maximum records inspected by each probe.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaxEventsToScan { get; set; } = 4096;

    /// <summary>
    /// Optional maximum accepted age, in minutes, for each WEC source heartbeat.
    /// Requires Collector and SubscriptionName. Omit this parameter when the organization
    /// has not selected a heartbeat-lag policy.
    /// </summary>
    [Parameter]
    [ValidateRange(1, 525600)]
    public int MaximumHeartbeatAgeMinutes { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        var request = new EventReadinessRequest {
            Types = ParameterSetName == "Type" ? Type : Array.Empty<EventType>(),
            Scenario = ParameterSetName == "Scenario" ? Scenario : EventReadinessScenario.None,
            TargetDiscovery = new EventTargetDiscoveryRequest {
                Scope = ActiveDirectory,
                Name = Name,
                IncludeTrustedForests = IncludeTrustedForests.IsPresent,
                Credential = DirectoryCredential?.GetNetworkCredential(),
                Timeout = TimeSpan.FromMilliseconds(DiscoveryTimeoutMs),
                MaximumDomainCount = MaximumDomainCount,
                MaximumTargetCount = MaximumTargetCount
            },
            Collector = Collector,
            SubscriptionName = SubscriptionName,
            ExpectedSources = ExpectedSource,
            EventLogCredential = EventLogCredential?.GetNetworkCredential(),
            Authentication = Authentication,
            ProbeTimeout = TimeSpan.FromMilliseconds(ProbeTimeoutMs),
            MaxEventsToScan = MaxEventsToScan,
            MaximumCollectorHeartbeatAge = MaximumHeartbeatAgeMinutes > 0
                ? TimeSpan.FromMinutes(MaximumHeartbeatAgeMinutes)
                : null
        };
        WriteObject(EventReadinessEngine.Evaluate(request, CancelToken));
        return Task.CompletedTask;
    }
}
