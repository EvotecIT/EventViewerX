using System.Net;
using System.Net.Sockets;
using System.Text;
using EventViewerX.Reporting;
using EventViewerX.Reporting.Scheduling;

namespace EventViewerX.Tests;

/// <summary>Scheduled reports in a temporary folder, with logs, a clock and a mail server of their own.</summary>
internal sealed class ScheduledReportFixture : IDisposable {
    internal static readonly DateTime Start = new(2026, 3, 2, 6, 0, 0, DateTimeKind.Utc);

    internal ScheduledReportFixture() {
        Folder = Directory.CreateTempSubdirectory("evx-scheduled-").FullName;
        Store = new ScheduledReportStore(Path.Combine(Folder, "setup"), new OpenGuard());
        Runner = new ScheduledReportRunner(Store, Logs, () => Now, () => ScheduledReportMailozaurr.FindModule(new[] { Path.Combine(Folder, "modules") }));
        Directory.CreateDirectory(Mailozaurr);
        File.WriteAllText(Path.Combine(Mailozaurr, "Mailozaurr.psd1"), "@{ RootModule = 'Mailozaurr.psm1'; ModuleVersion = '4.0.0'; FunctionsToExport = 'Send-EmailMessage' }");
        File.WriteAllText(Path.Combine(Mailozaurr, "Mailozaurr.psm1"), """
            # Logs the values that commands get, like the policy "Turn on Module Logging".
            Import-Module Microsoft.PowerShell.Security, Microsoft.PowerShell.Utility -Global
            Get-Module Microsoft.PowerShell.Security, Microsoft.PowerShell.Utility | ForEach-Object { $_.LogPipelineExecutionDetails = $true }
            function Send-EmailMessage {
                [CmdletBinding(SupportsShouldProcess)]
                param($From, [string[]] $To, $Content, [string[]] $Attachment, [switch] $Graph, [int] $Port, [string[]] $Server, [pscredential] $Credential, [string] $Region)
                Write-Output "Text of another command in $PSScriptRoot"
                [Console]::Out.WriteLine('Text on the console')
                @{
                    From = $From; To = $To -join ','; Subject = $Content.Subject; Html = $Content.Html; Attachment = $Attachment -join ','; Graph = "$Graph"; Port = $Port; Server = $Server -join ','
                    User = $Credential.UserName; Password = if ($Credential) { $Credential.GetNetworkCredential().Password }; Region = $Region
                } | ConvertTo-Json | Set-Content -LiteralPath "$PSScriptRoot\sent.json" -Encoding UTF8
                $Refused = if ($Region -like 'refuse *') { $Region.Substring(7) }
                if ($Region -like 'reject *') { return [pscustomobject] @{ Status = $false; Error = 'No such mailbox.'; RejectedRecipients = @($Region.Substring(7)); IsTransient = $false } }
                [pscustomobject] @{ Status = $Region -eq 'fail' -eq $false; Error = if ($Region -eq 'fail') { "The mailbox isn't licensed." }; RejectedRecipients = @($Refused); IsTransient = [bool] $Refused }
            }
            """);
    }

    internal string Folder { get; }
    internal string Mailozaurr => Path.Combine(Folder, "modules", "Mailozaurr", "4.0.0");
    internal string Saved => Path.Combine(Folder, "saved");
    internal DateTime Now { get; set; } = Start;
    internal FakeLogs Logs { get; } = new();
    internal ScheduledReportStore Store { get; }
    internal ScheduledReportRunner Runner { get; }

    internal ScheduledReportPlan Plan(LoopbackSmtpServer? mail = null, bool save = true, params string[] computers) => new() {
        Name = "AD changes",
        Source = new ScheduledReportSource { Kind = ScheduledReportSourceKind.Computers, Computers = computers.Length > 0 ? computers : new[] { "DC1" } },
        Sections = new[] { new ScheduledReportSection { Types = new[] { EventType.ADUserLockouts } } },
        Deliveries = new ScheduledReportDeliveries {
            Folder = save ? new ScheduledReportFolderDelivery { Path = Saved } : null,
            Mail = mail == null ? null : new ScheduledReportMailDelivery {
                To = new[] { "admins@contoso.com" }, From = "evx@contoso.com", Server = "127.0.0.1", Port = mail.Port, Tls = false
            }
        }
    };

    internal void Setup(ScheduledReportPlan plan, byte[]? logo = null, string? secret = null) {
        Store.WriteNew(new ScheduledReportSetup(plan, secret == null ? null : MachineSecret.Protect(secret), logo));
        Store.ActivateNew(plan.Name, static () => { });
    }

    internal Task<ScheduledReportRunResult> RunAsync(bool test = false) => Runner.RunAsync("AD changes", test, isNew: false, CancellationToken.None);

    /// <summary>Record IDs in the last report that was created.</summary>
    internal long[] LastReport => Logs.Reports[Logs.Reports.Count - 1];

    public void Dispose() => Directory.Delete(Folder, recursive: true);

    /// <summary>A temporary folder belongs to the user of the test. The rules for the real folder have their own test.</summary>
    internal sealed class OpenGuard : IScheduledReportGuard {
        public void Prepare(string root, IEnumerable<string> runAs) => Directory.CreateDirectory(root);
        internal bool Fails { get; set; }
        public void PrepareReport(string reportFolder, string stateFolder, IEnumerable<string> runAs) {
            if (Fails) { throw new UnauthorizedAccessException("The permissions can't be set."); }
            Directory.CreateDirectory(stateFolder);
        }
        public void Verify(string root, string? reportFolder) { }
    }
}

/// <summary>Logs with events that a test adds, clears or makes unreadable. The query applies the same limits as Windows would.</summary>
internal sealed class FakeLogs : IScheduledReportLogs {
    private readonly Dictionary<string, List<(long Id, DateTime Time, string Identity)>> _events = new(StringComparer.OrdinalIgnoreCase);

    internal HashSet<string> Unreadable { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal HashSet<string> BreakingOff { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal List<long[]> Reports { get; } = new();
    internal Action? BeforeQuery { get; set; }
    internal Action? AfterQuery { get; set; }

    internal void Add(string computer, long id, DateTime time, string? identity = null) => Events(computer).Add((id, time, identity ?? "event " + id));
    internal void Remove(string computer, Func<long, bool> which) => Events(computer).RemoveAll(item => which(item.Id));

    private List<(long Id, DateTime Time, string Identity)> Events(string? computer) =>
        _events.TryGetValue(computer ?? "", out var found) ? found : _events[computer ?? ""] = new();

    private IEnumerable<LogPoint> Read(string? computer) {
        if (Unreadable.Contains(computer ?? "")) { throw new UnauthorizedAccessException("Attempted to perform an unauthorized operation."); }
        return Events(computer).OrderBy(static item => item.Id).Select(static item => new LogPoint(item.Id, item.Identity, item.Time));
    }

    public IReadOnlyList<string> FindDomainControllers(ICollection<string> problems, CancellationToken cancellationToken) => _events.Keys.ToArray();
    public (LogPoint? Oldest, LogPoint? Newest) ReadRange(string? machine, string log, CancellationToken cancellationToken) => (Read(machine).FirstOrDefault(), Read(machine).LastOrDefault());
    public LogPoint? Find(string? machine, string log, long position, CancellationToken cancellationToken) => Read(machine).FirstOrDefault(item => item.Position == position);
    public LogPoint? FindSince(string? machine, string log, DateTime sinceUtc, CancellationToken cancellationToken) =>
        Events(machine).Where(item => item.Time >= sinceUtc).OrderBy(static item => item.Id).Select(static item => new LogPoint(item.Id, item.Identity)).FirstOrDefault();

    public Task<EventReport> QueryAsync(IReadOnlyList<EventReportRequest> requests, string title, IReadOnlyList<EventReportCoverage> unread, string? diagnostic, CancellationToken cancellationToken) {
        BeforeQuery?.Invoke();
        var found = new List<EventObject>();
        var coverage = new List<EventReportCoverage>(unread);
        foreach (EventReportRequest request in requests) {
            foreach (string? machine in request.MachineNames ?? Array.Empty<string?>()) {
                long after = request.MinimumRecordIdExclusiveResolver!(machine, "Security") ?? 0;
                found.AddRange(Events(machine).Where(item => item.Id > after).Select(item => new TestEventObject(new Record(item.Id, machine!, item.Time), machine!)).Where(request.SourcePredicate!));
                coverage.Add(new EventReportCoverage { MachineName = machine!, LogName = "Security", Succeeded = !BreakingOff.Contains(machine!), Status = "Tested", Detail = "The connection was lost." });
            }
            foreach (string? collector in request.Collectors ?? Array.Empty<string?>()) {
                long after = request.BookmarkXmlResolver!(collector, "ForwardedEvents") is { } bookmark ? EventViewerX.Native.EventBookmarkXml.GetRecordId(bookmark) : 0;
                var next = Events(collector).Where(item => item.Id > after).ToArray();
                // Windows refuses a strict bookmark that nothing follows.
                bool fails = request.StrictBookmark && after > 0 && next.Length == 0;
                found.AddRange(next.Select(item => new TestEventObject(new ForwardedRecord(item.Id, collector!, item.Time), collector!, includeBookmark: true)).Where(request.SourcePredicate!));
                coverage.Add(new EventReportCoverage { MachineName = collector!, LogName = "ForwardedEvents", Succeeded = !fails, Status = "Tested", Detail = "Element not found." });
            }
        }
        AfterQuery?.Invoke();
        Reports.Add(found.Select(static item => item.RecordId!.Value).ToArray());
        return Task.FromResult(EventReportEngine.Create(found, title, coverage, diagnostic));
    }

    private class Record(long id, string computer, DateTime time) : TestEventRecord {
        public override long? RecordId => id;
        public override string MachineName => computer;
        public override DateTime? TimeCreated => time;
        public override string ToXml() => "<Event><EventData><Data Name=\"TargetUserName\">&lt;script&gt;alert(1)&lt;/script&gt;</Data></EventData></Event>";
    }

    private sealed class ForwardedRecord(long position, string computer, DateTime time) : Record(position + 1000, computer, time) {
        public override string LogName => "ForwardedEvents";
        public override EventBookmark Bookmark => new(EventViewerX.Native.EventBookmarkXml.Create("ForwardedEvents", position));
    }
}

/// <summary>A mail server on this computer that keeps what it gets. It never offers STARTTLS.</summary>
internal sealed class LoopbackSmtpServer : IDisposable {
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    internal LoopbackSmtpServer() {
        _listener.Start();
        _ = AcceptAsync();
    }

    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    internal List<string> Messages { get; } = new();
    internal List<string> Commands { get; } = new();
    internal bool RefusesMail { get; set; }
    internal string? RefusedRecipient { get; set; }
    internal string RefusalReply { get; set; } = "550 no such mailbox";

    public void Dispose() => _listener.Stop();

    private async Task AcceptAsync() {
        try {
            while (true) {
                using TcpClient client = await _listener.AcceptTcpClientAsync();
                await ServeAsync(client);
            }
        } catch (Exception exception) when (exception is SocketException or ObjectDisposedException or IOException) {
        }
    }

    private async Task ServeAsync(TcpClient client) {
        using var reader = new StreamReader(client.GetStream(), Encoding.ASCII);
        using var writer = new StreamWriter(client.GetStream(), new ASCIIEncoding()) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 mail.contoso.com");
        while (await reader.ReadLineAsync() is { } command) {
            lock (Commands) { Commands.Add(command); }
            if (command.StartsWith("EHLO", StringComparison.Ordinal)) {
                await writer.WriteLineAsync("250-mail.contoso.com");
                await writer.WriteLineAsync("250 AUTH LOGIN PLAIN");
            } else if (command.StartsWith("MAIL", StringComparison.Ordinal) && RefusesMail) {
                await writer.WriteLineAsync("451 try later");
            } else if (RefusedRecipient != null && command.StartsWith("RCPT", StringComparison.Ordinal) && command.Contains(RefusedRecipient, StringComparison.Ordinal)) {
                await writer.WriteLineAsync(RefusalReply);
            } else if (command == "DATA") {
                await writer.WriteLineAsync("354 go on");
                var message = new StringBuilder();
                while (await reader.ReadLineAsync() is { } line && line != ".") { message.Append(line.StartsWith("..", StringComparison.Ordinal) ? line.Substring(1) : line).Append("\r\n"); }
                Messages.Add(message.ToString());
                await writer.WriteLineAsync("250 kept");
            } else if (command == "QUIT") {
                await writer.WriteLineAsync("221 bye");
                return;
            } else {
                await writer.WriteLineAsync("250 ok");
            }
        }
    }
}

/// <summary>Keeps tasks and runs a test task at once, as the Task Scheduler would do in another process.</summary>
internal sealed class FakeScheduler : IReportTaskScheduler {
    internal Dictionary<string, string> Xml { get; } = new();
    internal Action Run { get; set; } = static () => { };

    public void Register(string name, string xml, string? runAs) => Xml[name] = xml;
    public void Start(string name) => Run();
    public void Delete(string name) => Xml.Remove(name);
    public ReportTaskState? Get(string name) => Xml.ContainsKey(name) ? new ReportTaskState(false, true, null, null, 0) : null;
}
