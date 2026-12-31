using EventViewerX.Forwarding;
using EventViewerX.Providers;
using EventViewerX.Reporting;
using EventViewerX.Sigma;
using EventViewerX.Storage;

using EventViewerX.Native;
namespace EventViewerX.Tests;

/// <summary>Results of a fictional company, as the commands return them.</summary>
internal static class ResultSamples {
    private const string Server = "DC01.contoso.example";
    private static readonly DateTime Noon = new(2026, 3, 14, 12, 0, 0, DateTimeKind.Utc);

    internal static EventLogDetails Log(string name = "Security", bool enabled = true, long size = 96L << 20) => new(new InternalLogger(), Server, new EventLogConfiguration("Application", EventLogSession.Local), null) {
        LogName = name, IsEnabled = enabled, LogMode = "Circular", RecordCount = 48211, FileSize = size, MaximumSizeInBytes = 128L << 20, LastWriteTime = Noon.ToLocalTime()
    };

    internal static EventLogProbeResult Probe(string name = "Security", EventLogProbeStatus status = EventLogProbeStatus.Ok, string? message = null) =>
        new(name, Server, status == EventLogProbeStatus.Ok ? Noon : null, status, message, 1, status == EventLogProbeStatus.Ok ? 48211 : null, TimeSpan.FromMilliseconds(12), true);

    internal static EventReportRow Stored() => new() {
        TimeCreated = Noon, Type = "Generic", EventId = 7036, RecordId = 15, Provider = "Service Control Manager", SourceLog = "System", SourceComputer = Server,
        Level = "Information", Message = "The Print Spooler service entered the running state."
    };

    internal static EventReadinessReport Readiness(bool ready) {
        EventReadinessCheckResult Check(string name, string target, EventReadinessStatus status, string evidence, string remediation = "") =>
            new(default, name, target, status, default, evidence, remediation, true, null, TimeSpan.Zero, default);
        EventReadinessCheckResult[] checks = {
            Check("WindowsPlatform", Server, EventReadinessStatus.Pass, "EventViewerX is running on Windows."),
            Check("ChannelPolicy", Server + "/Security", EventReadinessStatus.Pass, "The channel is enabled and keeps up to 128 MB."),
            ready ? Check("AuditPolicy", Server, EventReadinessStatus.Pass, "Audit Logon records failures.")
                : Check("AuditPolicy", Server, EventReadinessStatus.Fail, "Audit Logon does not record failures.", "Turn on failure auditing for Audit Logon.")
        };
        return new EventReadinessReport(EventReadinessScenario.None, new[] { EventType.ADUserLogonFailed }, null!, new[] { Target() }, checks, TimeSpan.FromSeconds(1.4));
    }

    internal static CollectorReadinessStatus Collector() => new() {
        MachineName = "WEC01", IsAdministrator = true, CollectorServiceInstalled = true, CollectorServiceRunning = false, CollectorServiceStartMode = "Manual",
        WinRmServiceRunning = true, WinRmListenerAvailable = true, ForwardedEventsExists = true, ForwardedEventsEnabled = true,
        Issues = new[] { "Windows Event Collector service (Wecsvc) is not running." }
    };

    internal static object[] ForwardingChecks() => new object[] {
        new EventForwardingCheckResult { Subscription = "Logons", Computer = Server, State = EventForwardingState.Working, LastContact = Noon, LastEvent = Noon, EventsPerHour = 1240 },
        new EventForwardingCheckResult {
            Subscription = "Logons", Computer = "DC02.contoso.example", State = EventForwardingState.Problem,
            Problem = "The forwarding service may not read the Security log.", Fix = "Enable-EVXForwarding -ComputerName DC02 -Collector WEC01"
        }
    };

    internal static object[] ForwardingOverview() => new object[] {
        new EventForwardingOverviewResult { Computer = Server, Collector = "wec01.contoso.example", State = EventForwardingState.Working, Subscriptions = new[] { "Logons", "Changes" } },
        new EventForwardingOverviewResult { Computer = "DC02.contoso.example", State = EventForwardingState.NotSetUp }
    };

    internal static EventTargetInfo Target(string name = Server) => new(name, EventTargetKind.DomainController, "contoso.example", "contoso.example", "Warsaw", true);

    internal static EventTargetDiscoveryResult Targets() => new(EventTargetDiscoveryScope.Domain, "contoso.example", new[] { Target(), Target("DC02.contoso.example") },
        Array.Empty<EventTargetDomainResult>(), new[] { new EventTargetDiscoveryFailure("branch.contoso.example", "Bind", default, "The server is not operational.") }, "f1", TimeSpan.FromSeconds(2));

    internal static CollectorSubscriptionSnapshot Subscription() => new() {
        SubscriptionName = "Domain controllers", MachineName = "WEC01", IsEnabled = true, QueryCount = 2, DestinationLog = "ForwardedEvents", DeliveryMode = "Push",
        RuntimeStatus = new CollectorSubscriptionRuntimeStatus { Status = "Active", LastErrorCode = 0, Sources = new[] {
            new CollectorSubscriptionSourceRuntimeStatus { Address = Server, Status = "Active", LastErrorCode = 0, EventsProcessed = 1204, LastHeartbeatTime = Noon } } }
    };

    internal static WatcherInfo Watcher() => new("sign-ins", "DC01", "Security", new List<int> { 4625, 4740 }, new List<EventType>(), static _ => { }, false, false, 0, null);

    internal static EventDetectionFixtureResult PackTest(string name, bool passed) =>
        new(name, new EventDetectionExecutionResult(Array.Empty<EventObservation>(), Array.Empty<EventDetectionFinding>(), EventDetectionCoverage.Create()), passed ? Array.Empty<string>() : new[] { "CONTOSO-0002" });

    internal static EventDetectionPackComparison Comparison() => new("contoso.identity", "1.0.0", "1.1.0", new[] { "CONTOSO-0004" }, Array.Empty<string>(), new[] { "CONTOSO-0002" }, new[] { "CONTOSO-0001", "CONTOSO-0003" });

    internal static SigmaCompilationResult Sigma() => SigmaRuleCompiler.CompileYaml("""
        title: Service installed by a user
        id: 5c1f1b0e-2d0f-4a55-9d3b-0c1c3f0d7a01
        status: test
        description: A new service that runs from a user profile.
        logsource: { product: windows, service: system }
        detection:
          selection: { EventID: 7045 }
          condition: selection
        level: high
        ---
        title: Encoded command line
        id: 5c1f1b0e-2d0f-4a55-9d3b-0c1c3f0d7a02
        status: test
        description: PowerShell started with an encoded command.
        logsource: { product: windows, category: process_creation }
        detection:
          selection: { CommandLine|contains: ' -enc ' }
          condition: selection
        level: medium
        """);

    internal static EventProviderValidationResult Validation() => new(new[] {
        new EventProviderValidationIssue { Severity = EventProviderValidationSeverity.Error, Code = "EVP0102", Path = "Events[1].Id", Message = "Event 100 is defined twice." },
        new EventProviderValidationIssue { Severity = EventProviderValidationSeverity.Warning, Code = "EVP0201", Path = "Channels[0]", Message = "The channel has no maximum size." }
    });

    internal static EventStoreIntegrityResult Store(bool healthy) =>
        new(healthy, healthy ? Array.Empty<string>() : new[] { "row 12 missing from index IX_Events_Time" }, 1, 1, 1, 184320, 12, 214L << 20);

    internal static EventStoreBackupResult Backup() => new(@"D:\Backup\events.db", 214L << 20, new string('A', 64), Noon);

    internal static EventStoreRetentionResult Retention() => new(120400, 3, 214L << 20, 96L << 20, true, Noon);

    internal static EventInvestigationSession Investigation(string path) => EventInvestigationSession.Create(path, new EventInvestigationManifest {
        StartUtc = Noon.AddDays(-1), EndUtc = Noon, QueryIdentity = "sign-ins", ParserVersions = { ["EventViewerX"] = "1" },
        Sources = new[] { new EventCoverageWindow { ScopeIdentity = Server + "/Security", StartUtc = Noon.AddDays(-1), EndUtc = Noon, Diagnostic = "The oldest events were already overwritten." } }
    }, Array.Empty<EventObservation>(), EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules()));

    internal static EventForwardStatistics Forwarding() => new("https://siem.contoso.example:8088", 5000, 4990, 10, 3L << 20, 2, 0, 10);

    internal static RestoredPowerShellScript Script() => new() {
        ScriptBlockId = "0f8fad5b-d9cb-469f-a165-70867728950e", Script = "\nGet-Service -Name Spooler\nRestart-Service -Name Spooler", ExpectedPartCount = 3, AvailablePartCount = 2
    };

    internal static KerberosRc4ImpactReport Kerberos() => new(new[] {
        new KerberosRc4ImpactGroup(Server, "svc-print", "MSSQLSvc/SQL01.contoso.example", null, KerberosKdcRc4Issue.ServiceMissingAesKeys, KerberosRc4ImpactState.MayFailUnderEnforcement, 42, Noon, Array.Empty<string>(), false)
    }, 42, true, null);

    internal static EventDiagnosticReadResult Diagnostics() => new() {
        IsComplete = true, Records = new[] { new EventDiagnosticRecord { Timestamp = Noon, Severity = 3, Component = "AppEnforce", Message = "Installation failed with exit code 1603." } }
    };

    internal static EventCheckpointSnapshot Checkpoint() => new(@"D:\Data\positions.json", new Dictionary<string, EventCheckpointValue>());

    internal static ChannelPolicyApplyResult Policy() => new() { LogName = "Security", MachineName = Server, Success = false, PartialSuccess = true };
}
