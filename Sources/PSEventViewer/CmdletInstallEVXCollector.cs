using System.Diagnostics;
using System.Xml.Linq;

namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Collects events of other computers in the Forwarded Events log of this one.</para>
/// <para type="description">Sets this computer up as a Windows Event Collector, creates a subscription, sets up the computers that send the events, and waits until they report. Run it as administrator on the collector. The other computers need nothing installed, only an account with administrator rights and access to their Remote Registry service.</para>
/// <para type="description">What was changed is remembered, so Uninstall-EVXCollector undoes these changes and leaves everything else alone.</para>
/// </summary>
/// <example>
///   <summary>See what would change</summary>
///   <code>Install-EVXCollector -Name DomainControllers -Type ActiveDirectoryAuthentication -SourceComputer DC01,DC02 -WhatIf</code>
/// </example>
/// <example>
///   <summary>Collect sign-in events of two domain controllers</summary>
///   <code>Install-EVXCollector -Name DomainControllers -Type ActiveDirectoryAuthentication -SourceComputer DC01,DC02</code>
///   <para>Returns one row for each computer that says whether it reports, and if not, what to do.</para>
/// </example>
/// <example>
///   <summary>Collect from all computers of a group</summary>
///   <code>Install-EVXCollector -Name Servers -LogName System -EventId 41,6008 -SourceGroup 'Member Servers'</code>
///   <para>Allows the group and shows the group policy setting that its computers need.</para>
/// </example>
[Cmdlet(VerbsLifecycle.Install, "EVXCollector", SupportsShouldProcess = true, DefaultParameterSetName = "Type")]
[OutputType(typeof(EventForwardingCheckResult))]
public sealed class CmdletInstallEVXCollector : EventForwardingCmdlet {
    /// <summary>Name of the subscription.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    [ValidateNotNullOrEmpty]
    public string Name { get; set; } = string.Empty;

    /// <summary>Event types to collect.</summary>
    [Parameter(Mandatory = true, Position = 1, ParameterSetName = "Type")]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>Logs to collect.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Log")]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Event IDs to collect from LogName. Without them, all events are collected.</summary>
    [Alias("Id")]
    [Parameter(ParameterSetName = "Log")]
    [ValidateRange(0, 65535)]
    public int[]? EventId { get; set; }

    /// <summary>Computers that send their events.</summary>
    [Alias("ComputerName")]
    [Parameter]
    public string[] SourceComputer { get; set; } = Array.Empty<string>();

    /// <summary>Groups of computers that may send events. Their computers are set up with a group policy.</summary>
    [Parameter]
    public string[] SourceGroup { get; set; } = Array.Empty<string>();

    /// <summary>Name under which the computers reach this collector. Without it, the full name of this computer.</summary>
    [Parameter]
    public string? CollectorHostName { get; set; }

    /// <summary>Collects events that are already in the logs too.</summary>
    [Parameter]
    public SwitchParameter ReadExistingEvents { get; set; }

    /// <summary>Description of the subscription.</summary>
    [Parameter]
    public string? Description { get; set; }

    /// <summary>Longest time to wait until the computers report. 0 does not wait.</summary>
    [Parameter]
    [ValidateRange(0, 3600)]
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Replaces an existing subscription of this name.</summary>
    [Parameter]
    public SwitchParameter Force { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() {
        string name = Name.Trim();
        string[] computers = Trim(SourceComputer);
        string[] groups = Trim(SourceGroup);
        if (computers.Length + groups.Length == 0) { throw new PSArgumentException("Name the computers that send events with -SourceComputer, or a group with -SourceGroup."); }

        string collector = string.IsNullOrWhiteSpace(CollectorHostName) ? EventLogTarget.LocalMachineName : CollectorHostName!.Trim();
        var definition = new CollectorSubscriptionDefinition {
            SubscriptionId = name,
            Description = Description,
            SubscriptionType = CollectorSubscriptionType.SourceInitiated,
            DeliveryMode = CollectorSubscriptionDeliveryMode.Push,
            CollectorHostName = collector,
            ReadExistingEvents = ReadExistingEvents.IsPresent,
            AllowedSourceDomainComputersSddl = CollectorSourcePolicy.BuildAllowedSourceSddl(
                computers.Select(static computer => CollectorSubscriptionManager.ResolveSourceSid(computer))
                    .Concat(groups.Select(static group => CollectorSubscriptionManager.ResolveSourceSid(group, group: true)))),
            QueryXml = ParameterSetName == "Type"
                ? EventDefinitionCompiler.BuildQueryXml(Type)
                : EventFilterCompiler.BuildChannelUnionQueryXml(EventLogCommandTargets.Names(LogName, nameof(LogName)), EventFilterPartitioner.Partition(new EventFilter { EventIds = EventId }))
        };
        definition.Validate();

        if (!TryRun(Environment.MachineName, () => CollectorSubscriptionManager.PlanCollectorSetup(StopToken), write: false) && !IsWhatIf) { return; }
        if (!TryRun(name, () => CollectorSubscriptionManager.PlanInstall(definition, Force.IsPresent, StopToken), write: false) && !IsWhatIf) { return; }
        EnableSources(computers, collector, EventForwardingCheck.LogsOf(XDocument.Parse(definition.ToXml())), write: false);
        if (groups.Length > 0) {
            WriteWarning($"Set up the computers of {string.Join(", ", groups)} with a group policy: Computer Configuration > Administrative Templates > Windows Components > Event Forwarding > Configure target Subscription Manager = {definition.SourceSubscriptionManagerValue}");
        }
        if (!IsWhatIf) { WriteObject(WaitForSources(name), enumerateCollection: true); }
    }

    private bool IsWhatIf => MyInvocation.BoundParameters.TryGetValue("WhatIf", out object? value) && value is SwitchParameter { IsPresent: true } ||
                             SessionState.PSVariable.GetValue("WhatIfPreference") is true or SwitchParameter { IsPresent: true };

    private IReadOnlyList<EventForwardingCheckResult> WaitForSources(string name) {
        var progress = new ProgressRecord(1, $"Event collector {name}", "Waiting for the computers to report");
        var elapsed = Stopwatch.StartNew();
        while (true) {
            IReadOnlyList<EventForwardingCheckResult> results = EventForwardingCheck.Run(name, StopToken);
            int waiting = results.Count(static result => result.State != EventForwardingState.Working);
            if (waiting == 0 || elapsed.Elapsed.TotalSeconds >= TimeoutSeconds) {
                progress.RecordType = ProgressRecordType.Completed;
                WriteProgress(progress);
                return results;
            }
            progress.StatusDescription = $"{results.Count - waiting} of {results.Count} report";
            progress.PercentComplete = (int)Math.Min(100, elapsed.Elapsed.TotalSeconds * 100 / TimeoutSeconds);
            WriteProgress(progress);
            StopToken.WaitHandle.WaitOne(3000);
            StopToken.ThrowIfCancellationRequested();
        }
    }
}
