namespace PSEventViewer;

/// <summary>Collects events of other computers in the Forwarded Events log of this one.</summary>
/// <para>Sets this computer up as a Windows Event Collector, creates a subscription, sets up the computers that send the events, and waits until they report. Run it as administrator on the collector. The other computers need nothing installed, only an account with administrator rights, a running Remote Registry service, and a firewall that lets the collector manage their services and event logs remotely. Windows Remote Management restarts on them, which closes open remote sessions.</para>
/// <para>What was changed is remembered, so Uninstall-EVXCollector undoes these changes and leaves everything else alone. Two things stay: Windows Remote Management keeps accepting connections on the collector, and a subscription that -Force replaced does not come back.</para>
/// <example>
///   <summary>See what would change</summary>
///   <code>Install-EVXCollector -Name DomainControllers -Type ActiveDirectoryAuthentication -SourceComputer DC01,DC02 -WhatIf</code>
///   <para>Lists the planned changes on the collector and on the computers. Nothing is changed.</para>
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
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md">Uninstall-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md">Test-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md">Add-EVXCollectorSource</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSource.md">Remove-EVXCollectorSource</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
[Cmdlet(VerbsLifecycle.Install, "EVXCollector", SupportsShouldProcess = true, DefaultParameterSetName = "Type")]
[OutputType(typeof(EventForwardingCheckResult))]
public sealed class CmdletInstallEVXCollector : EventForwardingCmdlet {
    /// <summary>Name of the subscription.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    [ValidateNotNullOrEmpty]
    public string Name { get; set; } = string.Empty;

    /// <summary>Event types to collect.</summary>
    [Parameter(Mandatory = true, Position = 1, ParameterSetName = "Type")]
    [Selection]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>Logs to collect.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Log")]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    [Selection]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Event IDs to collect from LogName. Without them, all events are collected.</summary>
    [Alias("Id")]
    [Parameter(ParameterSetName = "Log")]
    [ValidateRange(0, 65535)]
    [WholeNumbers]
    [Selection]
    public int[]? EventId { get; set; }

    /// <summary>Computers that send their events.</summary>
    [Alias("ComputerName")]
    [Parameter]
    [Selection]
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

    /// <summary>Replaces an existing subscription of this name. The replaced one can not be brought back, so save it first if you still need it.</summary>
    [Parameter]
    public SwitchParameter Force { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() {
        string name = Name.Trim();
        string[] computers = Trim(SourceComputer);
        string[] groups = Trim(SourceGroup);
        if (computers.Length + groups.Length == 0) { throw new PSArgumentException("Name the computers that send events with -SourceComputer, or a group with -SourceGroup."); }

        CollectorSubscriptionDefinition definition = EventForwardingSetup.CreateDefinition(
            name,
            ParameterSetName == "Type"
                ? EventDefinitionCompiler.BuildQueryXml(Type)
                : EventFilterCompiler.BuildChannelUnionQueryXml(EventLogCommandTargets.Names(LogName, nameof(LogName)), EventFilterPartitioner.Partition(new EventFilter { EventIds = EventId })),
            computers,
            groups,
            CollectorHostName);
        definition.Description = Description;
        definition.ReadExistingEvents = ReadExistingEvents.IsPresent;
        definition.Validate();

        if (!Workflow(write: false).Install(definition, computers, groups, Force.IsPresent)) { return; }
        if (!IsWhatIf) { WriteObject(WaitForSources(name), enumerateCollection: true); }
    }

    private IReadOnlyList<EventForwardingCheckResult> WaitForSources(string name) {
        var progress = new ProgressRecord(1, $"Event collector {name}", "Waiting for the computers to report");
        IReadOnlyList<EventForwardingCheckResult> found = EventForwardingSetup.WaitForSources(name, TimeSpan.FromSeconds(TimeoutSeconds), (results, elapsed) => {
            progress.StatusDescription = $"{results.Count(static result => result.State == EventForwardingState.Working)} of {results.Count} report";
            progress.PercentComplete = (int)Math.Min(100, elapsed.TotalSeconds * 100 / TimeoutSeconds);
            WriteProgress(progress);
        }, StopToken);
        progress.RecordType = ProgressRecordType.Completed;
        WriteProgress(progress);
        return found;
    }
}
