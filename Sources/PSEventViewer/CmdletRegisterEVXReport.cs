using System.Collections;
using System.IO;

namespace PSEventViewer;

/// <summary>Creates an event report every day or every week, and sends it by email, saves it, or both.</summary>
/// <para>Windows runs the report as a scheduled task on this computer. The command tests it right away with the events of the last 24 hours: a test email arrives within minutes, a test file is saved, or both, depending on the parameters. Only then does the report get its schedule. When the test fails, the command says what to change. Run it again with the same name to change a report; give all parameters again, because they replace the earlier ones. If the changed report fails its test, the earlier one goes on.</para>
/// <para>Every report has the events since the previous one, also when the computer was off in between. When a log was cleared or overwrote events before they could be read, the email says so. Computers that couldn't be read are named, and the next report catches up with them. The same goes for an address that the mail server refused only for now.</para>
/// <para>Without MachineName and Collector, the command reads all domain controllers of the domain when an event type comes from them, and looks them up again at each run. Otherwise it reads this computer.</para>
/// <para>The task runs as Local System or as a group managed service account, so it needs PowerShell as administrator and a module that is installed for the whole computer: Install-Module PSEventViewer -Scope AllUsers.</para>
/// <example>
///   <summary>Send changes in Active Directory every morning</summary>
///   <code>Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges, ADUserLockouts -Daily 06:00 -MailTo admins@contoso.com -MailFrom evx@contoso.com -SmtpServer mail.contoso.com -SaveTo D:\Reports</code>
///   <para>Reads all domain controllers. The email has a summary, and the complete HTML report is saved in D:\Reports.</para>
/// </example>
/// <example>
///   <summary>Send a weekly report through a mail server that needs a password</summary>
///   <code>Register-EVXReport -Name 'Restarts' -Preset RestartHistory -MachineName SRV01, SRV02 -Weekly Monday -At 07:30 -MailTo ops@contoso.com -MailFrom evx@contoso.com -SmtpServer mail.contoso.com -SmtpPort 587 -MailCredential (Get-Credential) -Attach Excel</code>
///   <para>The password is stored encrypted for this computer, and is sent only over an encrypted connection.</para>
/// </example>
/// <example>
///   <summary>Open the saved report from the email</summary>
///   <code>Register-EVXReport -Name 'Failed logons' -Type ADUserLogonFailed -Daily 06:00 -MailTo admins@contoso.com -MailFrom evx@contoso.com -SmtpServer mail.contoso.com -SaveTo D:\Reports -KeepDays 90 -ReportUrl https://reports.contoso.com/events -RunAs 'CONTOSO\evx$'</code>
///   <para>A web server shows D:\Reports at that address. The email has a button that opens the report, and reports older than 90 days are deleted.</para>
/// </example>
/// <example>
///   <summary>Send with Microsoft 365 and an app registration</summary>
///   <code>$graph = ConvertTo-GraphCredential -ClientId $clientId -DirectoryId $tenantId -ClientSecretSecureString $secret
/// Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges -Daily 06:00 -MailTo admins@contoso.com -MailFrom evx@contoso.com -Mailozaurr @{ Graph = $true; Credential = $graph }</code>
///   <para>Mailozaurr has to be installed for the whole computer: Install-Module Mailozaurr -Scope AllUsers. The app registration needs the permission Mail.Send.</para>
/// </example>
/// <example>
///   <summary>Get a new access token for every report</summary>
///   <code>Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges -Daily 06:00 -MailTo admins@contoso.com -MailFrom evx@contoso.com -Mailozaurr @{ Graph = $true; Credential = { ConvertTo-GraphCredential -ManagedIdentity } }</code>
///   <para>A command in braces runs each time the report is sent, as the account of the report.</para>
/// </example>
/// <example>
///   <summary>See what would be set up</summary>
///   <code>Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges -Daily 06:00 -SaveTo D:\Reports -WhatIf</code>
///   <para>Checks the parameters, the rights and the module. Nothing is written or sent.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Register-EVXReport.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXReport.md">Get-EVXReport</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXReport.md">Invoke-EVXReport</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Unregister-EVXReport.md">Unregister-EVXReport</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Scheduled-Reports.md">Scheduled reports</seealso>
[Cmdlet(VerbsLifecycle.Register, "EVXReport", SupportsShouldProcess = true, DefaultParameterSetName = "TypeDaily")]
[OutputType(typeof(ScheduledReportInfo))]
public sealed class CmdletRegisterEVXReport : ScheduledReportCmdlet {
    /// <summary>Name of the report: up to 64 letters, digits, spaces and - _ . characters. The saved files start with it.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    [ArgumentCompleter(typeof(ReportNameCompleter))]
    public string Name { get; set; } = string.Empty;

    /// <summary>Built-in event types that the report shows.</summary>
    [Parameter(Mandatory = true, Position = 1, ParameterSetName = "TypeDaily")]
    [Parameter(Mandatory = true, Position = 1, ParameterSetName = "TypeWeekly")]
    [ValidateNotNullOrEmpty]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>Built-in selections of event types, some with a filter.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "PresetDaily")]
    [Parameter(Mandatory = true, ParameterSetName = "PresetWeekly")]
    [ValidateNotNullOrEmpty]
    public EventMonitoringPreset[] Preset { get; set; } = Array.Empty<EventMonitoringPreset>();

    /// <summary>Computers to read. Without it and Collector, all domain controllers are read when an event type comes from them, and otherwise this computer.</summary>
    [Alias("ComputerName", "Cn", "ServerName")]
    [Parameter]
    [Selection(LeaveOutTo = "use the usual computers")]
    public string[]? MachineName { get; set; }

    /// <summary>Windows Event Collectors to read from. The events come from their Forwarded Events log.</summary>
    [Parameter]
    [Selection(LeaveOutTo = "use the usual computers")]
    public string[]? Collector { get; set; }

    /// <summary>Creates the report every day at this time, such as 06:00.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "TypeDaily")]
    [Parameter(Mandatory = true, ParameterSetName = "PresetDaily")]
    public DateTime Daily { get; set; }

    /// <summary>Creates the report every week on these days.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "TypeWeekly")]
    [Parameter(Mandatory = true, ParameterSetName = "PresetWeekly")]
    [ValidateNotNullOrEmpty]
    public DayOfWeek[] Weekly { get; set; } = Array.Empty<DayOfWeek>();

    /// <summary>Time of a weekly report. The default is 06:00.</summary>
    [Parameter(ParameterSetName = "TypeWeekly")]
    [Parameter(ParameterSetName = "PresetWeekly")]
    public DateTime At { get; set; } = DateTime.Today.AddHours(6);

    /// <summary>Addresses that get the email. It is also sent when there is nothing to report, so that a missing email means a problem.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string[]? MailTo { get; set; }

    /// <summary>Address of the sender.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string? MailFrom { get; set; }

    /// <summary>Mail server. Use the name in its certificate.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string? SmtpServer { get; set; }

    /// <summary>Port of the mail server. The default is 25; many servers want 587 with a password. Port 465 isn't supported.</summary>
    [Parameter]
    [ValidateRange(1, ushort.MaxValue)]
    public int SmtpPort { get; set; } = 25;

    /// <summary>Sends the email without encryption, for a mail server that doesn't offer it. Not possible with MailCredential.</summary>
    [Parameter]
    public SwitchParameter NoTls { get; set; }

    /// <summary>User name and password for the mail server. The password is encrypted and never shown again.</summary>
    [Parameter]
    [Credential]
    public PSCredential? MailCredential { get; set; }

    /// <summary>Sends the email with the module Mailozaurr instead of SmtpServer, for example through Microsoft 365, Gmail, SendGrid or a server that needs port 465. The table has the parameters of Send-EmailMessage that say how to send, such as <c>@{ Graph = $true; Credential = $credential }</c>. A command in braces runs for each report. The values are stored encrypted for this computer.</summary>
    [Parameter]
    [ValidateNotNull]
    public Hashtable? Mailozaurr { get; set; }

    /// <summary>Folder in which each report is saved as a new file. The files hold account names and events, so decide who can read the folder.</summary>
    [Parameter]
    [FileSystemPath]
    public string? SaveTo { get; set; }

    /// <summary>File types to save: Html, Excel or both. The default is Html.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public ScheduledReportFormat[] Format { get; set; } = { ScheduledReportFormat.Html };

    /// <summary>Deletes saved files of this report after this number of days. The default 0 keeps them all. Other files in the folder stay.</summary>
    [Parameter]
    [ValidateRange(0, 36500)]
    public int KeepDays { get; set; }

    /// <summary>Web address at which SaveTo can be opened. The email then has a button for the full report. Whoever can open the address sees the account names in the report; the rights on the web server decide who that is.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string? ReportUrl { get; set; }

    /// <summary>File types to attach to the email: Html, Excel or both. Attachments over 10 MB are left out, and the email says so.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public ScheduledReportFormat[] Attach { get; set; } = Array.Empty<ScheduledReportFormat>();

    /// <summary>Title in the report and in the subject of the email. The default is the name.</summary>
    [Parameter]
    public string? Title { get; set; }

    /// <summary>Text above the summary in the email.</summary>
    [Parameter]
    public string? Intro { get; set; }

    /// <summary>PNG, JPG or GIF file shown at the top of the email, up to 1 MB. A copy is kept with the setup.</summary>
    [Parameter]
    [FileSystemPath]
    public string? Logo { get; set; }

    /// <summary>Group managed service account that creates the report, such as CONTOSO\evx$. The default is Local System, which other computers see as the account of this computer.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string? RunAs { get; set; }

    /// <summary>Schedules the report without testing it first.</summary>
    [Parameter]
    public SwitchParameter NoTest { get; set; }

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        ScheduledReportPlan plan;
        ScheduledReportRegistration options;
        try {
            plan = CreatePlan();
            options = new ScheduledReportRegistration {
                ModuleFolder = FindModuleFolder(),
                MailPassword = MailCredential?.GetNetworkCredential().Password,
                MailSettings = Mailozaurr == null ? null : ReadSettings(Mailozaurr),
                Logo = Logo == null ? null : File.ReadAllBytes(Logo),
                SkipTest = NoTest
            };
            ScheduledReportManager.Validate(plan, options);
        } catch (Exception exception) when (IsProblem(exception)) {
            ThrowTerminatingError(new ErrorRecord(exception, "EVXReportInvalid", ErrorCategory.InvalidArgument, Name));
            return;
        }
        if (!ShouldProcess($"Report '{plan.Name}'", Describe(plan))) {
            if (Manager.FindObstacle(options.ModuleFolder, plan) is { } obstacle) { WriteWarning(obstacle); }
            return;
        }
        try {
            if (!NoTest) { WriteProgress(new ProgressRecord(0, $"Testing report '{plan.Name}'", $"Windows creates the report as {plan.RunAs ?? "Local System"}. {plan.Source}. This can take a few minutes.")); }
            ScheduledReportRegistrationResult result = await Manager.RegisterAsync(plan, options, CancelToken);
            foreach (ScheduledReportUnreadLog log in result.Test?.NotRead ?? Array.Empty<ScheduledReportUnreadLog>()) { WriteWarning("Not read: " + log); }
            foreach (string note in result.Test?.Notes ?? Array.Empty<string>()) { WriteWarning(note); }
            WriteObject(result.Report);
            if (result.Test is { Succeeded: false } test) {
                WriteError(new ErrorRecord(new InvalidOperationException(
                    (result.IsApplied ? $"The report '{plan.Name}' isn't scheduled, because its test failed. " : $"The report '{plan.Name}' wasn't changed, because the test of the new setup failed. ") +
                    test.Error + (result.IsApplied ? " Its setup is kept. Solve the problem and run the same command again." : " The earlier setup goes on as before.")),
                    "EVXReportTestFailed", ErrorCategory.InvalidResult, plan.Name));
            }
        } catch (Exception exception) when (IsProblem(exception)) {
            WriteProblem(plan.Name, exception);
        }
    }

    private static string Describe(ScheduledReportPlan plan) {
        var places = new List<string>();
        if (plan.Deliveries.Mail is { } mail) { places.Add("send it to " + string.Join(", ", mail.To)); }
        if (plan.Deliveries.Folder is { } folder) { places.Add("save it in " + folder.Path); }
        return $"{plan.Trigger} as {plan.RunAs ?? "Local System"}, read: {plan.Source}; {string.Join(" and ", places)}";
    }

    private ScheduledReportPlan CreatePlan() {
        if (MachineName != null && Collector != null) { throw new PSArgumentException("Use MachineName or Collector, not both."); }
        RequireWith(nameof(MailTo), MailTo != null, nameof(MailFrom), nameof(SmtpServer), nameof(SmtpPort), nameof(NoTls), nameof(MailCredential), nameof(Mailozaurr), nameof(Attach), nameof(Intro), nameof(Logo), nameof(ReportUrl));
        RequireWith(nameof(SaveTo), SaveTo != null, nameof(Format), nameof(KeepDays), nameof(ReportUrl));
        if (MailTo != null && (MailFrom == null || SmtpServer == null && Mailozaurr == null)) { throw new PSArgumentException("An email also needs MailFrom, the address of the sender, and SmtpServer, the mail server. To send another way, use Mailozaurr instead of SmtpServer."); }
        if (Mailozaurr != null && new[] { nameof(SmtpServer), nameof(SmtpPort), nameof(NoTls), nameof(MailCredential) }.FirstOrDefault(MyInvocation.BoundParameters.ContainsKey) is { } direct) {
            throw new PSArgumentException($"{direct} isn't used together with Mailozaurr. Write the server, the port and the credential into its table, such as @{{ Server = 'mail.contoso.com'; Port = 465; Credential = $credential }}.");
        }
        // PowerShell reads a plain number such as 6 as a tiny part of the first day of the calendar.
        DateTime time = Weekly.Length > 0 ? At : Daily;
        if (time.Year < 2000) { throw new PSArgumentException("Write the time with a colon, such as 06:00."); }
        ScheduledReportSection[] sections = Preset.Length > 0
            ? Preset.Distinct().Select(static preset => new ScheduledReportSection { Preset = preset }).ToArray()
            : new[] { new ScheduledReportSection { Types = Type.Distinct().ToArray() } };
        return new ScheduledReportPlan {
            Name = Name,
            Title = string.IsNullOrWhiteSpace(Title) ? null : Title!.Trim(),
            Source = MachineName != null ? new ScheduledReportSource { Kind = ScheduledReportSourceKind.Computers, Computers = EventForwardingCmdlet.Trim(MachineName) }
                : Collector != null ? new ScheduledReportSource { Kind = ScheduledReportSourceKind.Collectors, Computers = EventForwardingCmdlet.Trim(Collector) }
                : ScheduledReportSource.ForSections(sections),
            Sections = sections,
            Trigger = new ScheduledReportTrigger { At = time.TimeOfDay, Days = Weekly.Distinct().ToArray() },
            Deliveries = new ScheduledReportDeliveries {
                Folder = SaveTo == null ? null : new ScheduledReportFolderDelivery { Path = SaveTo, Formats = Format.Distinct().ToArray(), KeepDays = KeepDays, Url = ReportUrl },
                Mail = MailTo == null ? null : new ScheduledReportMailDelivery {
                    To = EventForwardingCmdlet.Trim(MailTo),
                    From = MailFrom!.Trim(),
                    Server = SmtpServer?.Trim() ?? string.Empty,
                    Mailozaurr = Mailozaurr?.Keys.Cast<object>().Select(static key => key.ToString()!).OrderBy(static key => key, StringComparer.OrdinalIgnoreCase).ToArray(),
                    Port = SmtpPort,
                    Tls = !NoTls,
                    UserName = MailCredential?.UserName,
                    Attach = Attach.Distinct().ToArray(),
                    Intro = string.IsNullOrWhiteSpace(Intro) ? null : Intro
                }
            },
            RunAs = RunAs
        };
    }

    private static ScheduledReportMailSetting[] ReadSettings(Hashtable table) =>
        table.Cast<DictionaryEntry>().Select(static entry => ReadSetting(entry.Key.ToString()!, entry.Value is PSObject { BaseObject: not PSCustomObject } wrapped ? wrapped.BaseObject : entry.Value)).ToArray();

    private static ScheduledReportMailSetting ReadSetting(string name, object? value) {
        string Plain(object? item) => (item is PSObject wrapped ? wrapped.BaseObject : item) is string or Enum or IConvertible and not bool
            ? LanguagePrimitives.ConvertTo<string>(item)
            : throw new PSArgumentException($"The value of {name} in the settings for Mailozaurr can't be saved. Use text, numbers, $true, a list of texts, a credential, a secure string or a command in braces.");
        static string Reveal(System.Security.SecureString secret) => new System.Net.NetworkCredential(string.Empty, secret).Password;
        return value switch {
            PSCredential credential => new() { Name = name, Kind = ScheduledReportMailSettingKind.Credential, Text = credential.UserName, Secret = Reveal(credential.Password) },
            System.Security.SecureString secret => new() { Name = name, Kind = ScheduledReportMailSettingKind.SecureText, Secret = Reveal(secret) },
            ScriptBlock script => new() { Name = name, Kind = ScheduledReportMailSettingKind.Script, Text = script.ToString() },
            SwitchParameter flag => new() { Name = name, Kind = ScheduledReportMailSettingKind.Switch, Text = flag.IsPresent.ToString() },
            bool flag => new() { Name = name, Kind = ScheduledReportMailSettingKind.Switch, Text = flag.ToString() },
            Array or ArrayList => new() { Name = name, Kind = ScheduledReportMailSettingKind.List, Items = ((IEnumerable)value).Cast<object?>().Select(Plain).ToArray() },
            _ => new() { Name = name, Kind = ScheduledReportMailSettingKind.Text, Text = Plain(value) }
        };
    }

    private void RequireWith(string required, bool isPresent, params string[] parameters) {
        if (!isPresent && parameters.FirstOrDefault(MyInvocation.BoundParameters.ContainsKey) is { } parameter) {
            throw new PSArgumentException($"{parameter} is used only together with {required}.");
        }
    }
}
