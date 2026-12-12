using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestEventReportAnalysis {
    private const string Security = "Microsoft-Windows-Security-Auditing";
    private static readonly DateTime Start = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Analyze_RepeatedSignInFailures_BecomeOneProblemWithCauseAndNextStep() {
        EventReportAnalysis analysis = Analyze(Enumerable.Range(0, 12).Select(index =>
            Row(Security, 4625, index, ("TargetUserName", "svc-scan"), ("SubStatus", "0xc000006a"), ("IpAddress", "10.20.4.17"))));

        EventReportIssue issue = Assert.Single(analysis.Problems);
        Assert.Equal("svc-scan failed to sign in 12 times on DC01", issue.Title);
        Assert.Equal("The password was wrong.", issue.LikelyCause);
        Assert.Equal(12, issue.Count);
        Assert.NotEmpty(issue.NextSteps);
        Assert.Contains(issue.Evidence, static fact => fact.Label == "From address" && fact.Value == "10.20.4.17");
    }

    [Fact]
    public void Analyze_UnknownErrorEvent_IsReportedAsUnrecognizedInsteadOfHidden() {
        EventReportRow row = Row("Contoso Backup", 9001, 0);
        row.LevelValue = 2;
        row.Message = "Job finished with 2 skipped databases.";

        EventReportIssue issue = Assert.Single(Analyze(new[] { row }).Problems);

        Assert.False(issue.IsRecognized);
        Assert.Contains(issue.Evidence, static fact => fact.Value.Contains("2 skipped databases"));
    }

    [Theory]
    [InlineData("None (0x00000000)", true, "Accepted")]
    [InlineData("0x0", true, "Accepted")]
    [InlineData("KdcErrPreauthFailed (0x00000018)", false, "The password was wrong")]
    [InlineData("0x12", false, "The account is disabled, expired or locked out")]
    public void SignIns_ReadKerberosResultsFromTypedAndRawRecords(string status, bool succeeded, string result) {
        EventReportSignIn signIn = Assert.Single(Analyze(new[] {
            Row(Security, 4768, 0, ("AccountName", @"CORP\jamie.stone"), ("StatusText", status), ("IpAddress", "::ffff:10.20.6.11"))
        }).SignIns);

        Assert.Equal(succeeded, signIn.Succeeded);
        Assert.Equal(result, signIn.Result);
        Assert.Equal("jamie.stone", signIn.Account);
        Assert.Equal("10.20.6.11", signIn.Origin);
    }

    [Fact]
    public void ServiceTickets_GroupRequestsAndMarkOutdatedEncryption() {
        EventReportAnalysis analysis = Analyze(new[] {
            Ticket(0, "svc-sql", "0x12"), Ticket(1, "svc-sql", "0x12"), Ticket(2, "svc-old", "RC4_HMAC (0x17)"),
            // A renewal isn't another request.
            Row(Security, 4770, 3, ("AccountName", "jamie.stone@CORP.EXAMPLE.COM"), ("ServiceName", "krbtgt"))
        });

        Assert.Equal(2, analysis.ServiceTickets.Count);
        Assert.Equal(("svc-old", "RC4"), (analysis.ServiceTickets[0].Service, analysis.ServiceTickets[0].Weakness));
        Assert.Equal(("svc-sql", 2), (analysis.ServiceTickets[1].Service, analysis.ServiceTickets[1].Count));
        Assert.Null(analysis.ServiceTickets[1].Weakness);
        Assert.Equal("jamie.stone", analysis.ServiceTickets[1].Account);

        static EventReportRow Ticket(int second, string service, string encryption) => Row(Security, 4769, second,
            ("AccountName", "jamie.stone@CORP.EXAMPLE.COM"), ("ServiceName", service), ("StatusText", "None (0x00000000)"), ("EncryptionTypeText", encryption));
    }

    [Fact]
    public void GroupLookups_SeparateGroupsFromUsersAndRecognizeAdministrativeGroupsBySid() {
        EventReportAnalysis analysis = Analyze(new[] {
            Row(Security, 4799, 0, ("SubjectUserName", "kit"), ("SubjectDomainName", "CORP"), ("TargetUserName", "Administratoren"), ("TargetSid", "S-1-5-32-544")),
            Row(Security, 4798, 1, ("SubjectUserName", "kit"), ("SubjectDomainName", "CORP"), ("TargetUserName", "Administrators"))
        });

        Assert.Equal(2, analysis.GroupLookups.Count);
        EventReportGroupLookup group = Assert.Single(analysis.GroupLookups, static item => item.IsGroup);
        Assert.True(group.IsPrivileged);
        Assert.Equal(@"CORP\kit", group.Actor);
        Assert.False(Assert.Single(analysis.GroupLookups, static item => !item.IsGroup).IsPrivileged);
    }

    [Fact]
    public void LdapSummary_CountsTheDayAndNamesTheAccountsFromTheDetailedRecords() {
        const string directory = "Microsoft-Windows-ActiveDirectory_DomainService";
        EventReportIssue issue = Assert.Single(Analyze(new[] {
            Row(directory, 2887, 0, ("SimpleBindsWithoutTls", 7), ("NegotiateBindsWithoutSigning", 2)),
            Row(directory, 2889, 1, ("AccountName", @"CORP\svc-phone"), ("RemoteIp", "10.20.9.5"))
        }).Problems);

        Assert.Equal("9 LDAP sign-ins without protection were accepted on DC01", issue.Title);
        Assert.Contains(issue.Evidence, static fact => fact.Label == "Accounts" && fact.Value == @"CORP\svc-phone");
    }

    [Fact]
    public void SecurityLogFull_IsAProblem() {
        EventReportIssue issue = Assert.Single(Analyze(new[] { Row("Microsoft-Windows-Eventlog", 1104, 0) }).Problems);

        Assert.Equal("The Security log was full on DC01", issue.Title);
        Assert.True(issue.NeedsAttention);
    }

    [Fact]
    public void Actions_DirectoryValuePair_BecomesOneChangeWithBeforeAndAfter() {
        EventReportRow[] rows = {
            Row(Security, 5136, 0, ("ObjectDN", "CN=Jamie Stone,OU=People,DC=corp,DC=example"), ("ObjectClass", "user"), ("AttributeLDAPDisplayName", "title"),
                ("OperationType", "Value Deleted"), ("AttributeValue", "Analyst"), ("Who", @"CORP\adm.robin")),
            Row(Security, 5136, 0, ("ObjectDN", "CN=Jamie Stone,OU=People,DC=corp,DC=example"), ("ObjectClass", "user"), ("AttributeLDAPDisplayName", "title"),
                ("OperationType", "Value Added"), ("AttributeValue", "Manager"), ("Who", @"CORP\adm.robin"))
        };

        EventReportAction action = Assert.Single(Analyze(rows).Actions);

        Assert.Equal(("Analyst", "Manager"), (action.Before, action.After));
        Assert.Equal("Job title changed on Jamie Stone", action.Summary);
        Assert.Equal(EventReportArea.Users, action.Area);
        Assert.Equal(2, action.Rows.Count);
    }

    [Fact]
    public void Access_AdditionAndRemoval_ShowHowLongAdministrativeRightsLasted() {
        EventReportAnalysis analysis = Analyze(new[] { Member(4728, 0), Member(4729, 35 * 60) });

        EventReportAccessPeriod period = Assert.Single(analysis.AccessPeriods);
        Assert.Equal(TimeSpan.FromMinutes(35), period.Duration);
        Assert.Equal(("Domain Admins", "Kit Marlow"), (period.Group, period.Member));
        Assert.NotNull(period.Concern);

        static EventReportRow Member(int eventId, int second) => Row(Security, eventId, second,
            ("TargetUserName", "Domain Admins"), ("TargetSid", "S-1-5-21-1-2-3-512"), ("MemberName", "CN=Kit Marlow,OU=People,DC=corp,DC=example"), ("Who", @"CORP\adm.robin"));
    }

    [Fact]
    public void Lockouts_CollectFailuresSourcesAndUnlocks() {
        EventReportLockout lockout = Assert.Single(Analyze(new[] {
            Row(Security, 4625, 0, ("TargetUserName", "mia"), ("SubStatus", "0xc000006a"), ("WorkstationName", "PC022")),
            Row(Security, 4740, 5, ("TargetUserName", "mia"), ("TargetDomainName", "PC022")),
            Row(Security, 4767, 600, ("TargetUserName", "mia"))
        }).Lockouts);

        Assert.Equal("mia", lockout.Account);
        Assert.Equal("PC022", Assert.Single(lockout.Sources));
        Assert.Single(lockout.Failures);
        Assert.True(lockout.UnlockedAfter);
    }

    [Fact]
    public void Restarts_PairShutdownWithStartAndKeepACrashSeparate() {
        const string kernel = "Microsoft-Windows-Kernel-General";
        IReadOnlyList<EventReportRestart> restarts = Analyze(new[] {
            Row(kernel, 13, 0), Row(kernel, 12, 240),
            Row(kernel, 12, 86_400), Row("Microsoft-Windows-Kernel-Power", 41, 86_403)
        }).Restarts;

        Assert.Equal(2, restarts.Count);
        Assert.Equal(TimeSpan.FromMinutes(4), Assert.Single(restarts, static item => item.Planned).Downtime);
        Assert.Single(restarts, static item => !item.Planned);
    }

    [Fact]
    public void Render_EveryPageTheEventsCallForHasTabsAndDrawers() {
        EventReport report = Report(new[] {
            Row(Security, 4740, 0, ("TargetUserName", "mia"), ("TargetDomainName", "PC022")),
            Row(Security, 4724, 1, ("TargetUserName", "mia"), ("Who", @"CORP\adm.robin")),
            Row(Security, 4769, 2, ("AccountName", "mia@CORP"), ("ServiceName", "svc-sql"), ("Status", "0x0")),
            Row(Security, 4799, 3, ("TargetUserName", "Administrators"), ("Who", @"CORP\adm.robin"))
        });

        HtmlForgeX.ReportPackage package = EventReportHtmlRenderer.Build(report);
        string html = ReportHtml.Expand(package.ToHtml());

        foreach (string id in new[] { "overview", "problems", "changes", "users", "lockouts", "service-tickets", "membership-lookups", "events", "sources" }) {
            Assert.Contains("\"" + id + "\"", html, StringComparison.Ordinal);
        }
        // Pages appear only when there is something on them.
        Assert.DoesNotContain("\"restarts\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("\"group-policy\"", html, StringComparison.Ordinal);
        Assert.Contains("mia was locked out", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_EventTextIsEncoded() {
        EventReportRow row = Row("Contoso", 1, 0, ("Value", "<img src=x onerror=alert(1)>"));
        row.LevelValue = 2;
        row.Message = "</script><script>alert('message')</script>";

        string html = ReportHtml.Expand(EventReportHtmlRenderer.Render(Report(new[] { row })), tables: false);

        Assert.DoesNotContain("<img src=x", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script>alert(", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Email_ExplainsTheFirstProblemsAndListsTheRestByTitle() {
        EventReport report = Report(Enumerable.Range(0, 3).SelectMany(account => Enumerable.Range(0, 12).Select(index =>
            Row(Security, 4625, account * 100 + index, ("TargetUserName", "account" + account), ("SubStatus", "0xc000006a")))));

        EventEmailPackage email = await EventReportEmailRenderer.RenderAsync(report, maximumProblems: 1);

        Assert.Contains("3 problems need attention", email.Subject, StringComparison.Ordinal);
        Assert.Contains("Also needs attention", email.PlainText, StringComparison.Ordinal);
        Assert.Contains("account2 failed to sign in 12 times", email.PlainText, StringComparison.Ordinal);
        Assert.Equal(2, email.PlainText.Split(new[] { "The password was wrong." }, StringSplitOptions.None).Length);
    }

    private static EventReportAnalysis Analyze(IEnumerable<EventReportRow> rows) => EventReportAnalyzer.Analyze(Report(rows));

    private static EventReport Report(IEnumerable<EventReportRow> rows) =>
        EventReportEngine.CreateStored(rows.ToArray(), new[] { EventReportSectionSchema.CreateGeneric() }, "Synthetic report");

    private static EventReportRow Row(string provider, int eventId, int second, params (string Name, object? Value)[] values) => new() {
        Type = "Generic", Provider = provider, EventId = eventId, TimeCreated = Start.AddSeconds(second), RecordId = second + 1,
        SourceComputer = "DC01.corp.example.com", SourceLog = "Security", Message = "Synthetic event",
        Values = values.ToDictionary(static item => item.Name, static item => item.Value)
    };
}
