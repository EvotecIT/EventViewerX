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
    public void Analyze_PasswordSpray_IsOneProblemWithLockoutsAndLaterSignIns() {
        EventReportAnalysis analysis = Analyze(Enumerable.Range(0, 64).Select(index => Failure(index * 9, "user" + index % 16, "10.20.4.17"))
            .Append(Failure(30, "robin", "10.20.4.99"))
            .Append(Row(Security, 4740, 400, ("TargetUserName", "user3"), ("TargetDomainName", "PC022")))
            .Append(SignIn(5, "user7", "10.20.4.50"))
            .Append(SignIn(900, "user7", "10.20.4.17"))
            .Append(SignIn(901, "robin", "10.20.4.17")));

        EventReportIssue spray = Assert.Single(analysis.Problems, static issue => issue.RuleId == "password-spray");
        Assert.Equal("10.20.4.17 failed to sign in to 16 accounts on DC01", spray.Title);
        Assert.Equal((64, 2, EventDetectionSeverity.Critical), (spray.Count, spray.RelatedCount, spray.Severity));
        Assert.Equal("user3", Fact(spray, "Locked out"));
        Assert.Equal("user7 at 2026-12-01 08:15 UTC", Fact(spray, "Signed in afterwards"));
        Assert.Contains(spray.NextSteps, static step => step.Contains("user7", StringComparison.Ordinal));
        // The accounts of the spray aren't problems of their own; the failure from elsewhere still is.
        Assert.Equal("robin failed to sign in once on DC01", Assert.Single(analysis.Problems, issue => issue != spray).Title);

        static string Fact(EventReportIssue issue, string label) => Assert.Single(issue.Evidence, fact => fact.Label == label).Value;
        static EventReportRow SignIn(int second, string account, string address) =>
            Row(Security, 4624, second, ("TargetUserName", account), ("IpAddress", address));
    }

    [Fact]
    public void Analyze_SeparateBurstsFromOneSource_ExcludeWhatHappenedBetween() {
        EventReportRow[] rows = new[] { 0, 7200 }.SelectMany(static start => Enumerable.Range(0, 10)
                .Select(index => Failure(start + index, "user" + index, "10.20.4.17")))
            .Append(Failure(3600, "user1", "10.20.4.17"))
            .Append(Row(Security, 4740, 3601, ("TargetUserName", "user1"), ("TargetDomainName", "PC022"))).ToArray();

        EventReportAnalysis analysis = Analyze(rows);

        EventReportIssue spray = Assert.Single(analysis.Problems, static issue => issue.RuleId == "password-spray");
        Assert.Equal((20, 0, EventDetectionSeverity.High), (spray.Count, spray.RelatedCount, spray.Severity));
        Assert.Contains(analysis.Problems, static issue => issue.Title == "user1 was locked out");
    }

    [Fact]
    public void Analyze_LockoutDuringALaterBurst_BelongsToTheBurstOfItsAccount() {
        EventReportAnalysis analysis = Analyze(Enumerable.Range(0, 10).Select(static index => Failure(index, "user" + index, "10.20.4.17"))
            .Concat(Enumerable.Range(10, 10).Select(static index => Failure(7200 + index, "user" + index, "10.20.4.17")))
            .Append(Lockout(7215, "user1"))
            .Append(Lockout(7216, "user10")));

        EventReportIssue spray = Assert.Single(analysis.Problems, static issue => issue.RuleId == "password-spray");
        Assert.Equal("user10", Assert.Single(spray.Evidence, static fact => fact.Label == "Locked out").Value);
        Assert.Contains(analysis.Problems, static issue => issue.Title == "user1 was locked out");

        static EventReportRow Lockout(int second, string account) =>
            Row(Security, 4740, second, ("TargetUserName", account), ("TargetDomainName", "PC022"));
    }

    [Theory]
    [InlineData("StatusPasswordExpired (0xC0000071)", false)]
    [InlineData("0xc0000133", false)]
    [InlineData("0xc000015b", false)]
    [InlineData("None (0x00000000)", true)]
    public void Analyze_GeneralLogonFailure_IsASprayOnlyWithoutASpecificReason(string subStatus, bool isSpray) =>
        Assert.Equal(isSpray, Analyze(Enumerable.Range(0, 10).Select(index => Row(Security, 4625, index, ("TargetUserName", "user" + index),
            ("Status", "StatusLogonFailure (0xC000006D)"), ("SubStatus", subStatus), ("SourceNetworkAddress", "10.20.4.17"))))
            .Problems.Any(static issue => issue.RuleId == "password-spray"));

    [Fact]
    public void Analyze_FailuresWithoutAnAddress_AreGroupedByWorkstation() =>
        Assert.DoesNotContain(Analyze(Enumerable.Range(0, 10).Select(index => Row(Security, 4625, index, ("TargetUserName", "user" + index),
            ("SubStatus", "0xc000006a"), ("IpAddress", "-"), ("SourceNetworkAddress", "10.20.4.17"), ("WorkstationName", "PC" + index)))).Problems,
            static issue => issue.RuleId == "password-spray");

    [Theory]
    [InlineData("Status", "0x6", true)]
    [InlineData("StatusText", "KdcErrCPrincipalUnknown (0x00000006)", true)]
    [InlineData("Status", "KdcErrCPrincipalUnknown", true)]
    [InlineData("Status", "0x0", false)]
    public void Analyze_KerberosTicketRequests_AreASprayOnlyWhenTheAccountsDoNotExist(string field, string status, bool isSpray) {
        EventReportIssue[] sprays = Analyze(Enumerable.Range(0, 10).Select(index => Row(Security, 4768, index, ("TargetUserName", "user" + index),
            (field, status), ("IpAddress", "::ffff:10.20.4.17")))).Problems.Where(static issue => issue.RuleId == "password-spray").ToArray();

        Assert.Equal(isSpray ? new[] { "The account doesn't exist" } : Array.Empty<string>(),
            sprays.Select(static issue => issue.Evidence.Single(static fact => fact.Label == "Reason").Value));
    }

    [Fact]
    public void Analyze_PasswordSpray_TellsAccountsOfTwoDomainsApart() =>
        Assert.Contains(Analyze(Enumerable.Range(0, 10).Select(static index => Row(Security, 4625, index, ("TargetUserName", "user" + index / 2),
            ("TargetDomainName", index % 2 == 0 ? "CORP" : "LAB"), ("SubStatus", "0xc000006a"), ("IpAddress", "10.20.4.17")))).Problems,
            static issue => issue.RuleId == "password-spray");

    [Theory]
    [InlineData(9, 1, "0xc000006a")]
    [InlineData(16, 300, "0xc000006a")]
    [InlineData(16, 1, "0xc0000071")]
    public void Analyze_ScatteredFailures_AreNotAPasswordSpray(int accounts, int secondsApart, string reason) =>
        Assert.DoesNotContain(Analyze(Enumerable.Range(0, accounts).Select(index => Failure(index * secondsApart, "user" + index, "10.20.4.17", reason))).Problems,
            static issue => issue.RuleId == "password-spray");

    private static EventReportRow Failure(int second, string account, string address, string reason = "0xc000006a") =>
        Row(Security, 4625, second, ("TargetUserName", account), ("SubStatus", reason), ("IpAddress", address));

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
    public void TypedGroupEvents_AreRecognizedBySidInEveryLanguage() {
        EventReportAnalysis analysis = Analyze(new[] {
            Row(Security, 4799, 0, ("Who", @"CORP\kit"), ("GroupName", @"BUILTIN\Administratoren"), ("GroupSid", "S-1-5-32-544")),
            Row(Security, 4728, 1, ("Who", @"CORP\kit"), ("GroupName", @"CORP\Domänen-Admins"),
                ("GroupSid", "S-1-5-21-1000-2000-3000-512"), ("MemberName", "CN=Mia,DC=corp"))
        });

        Assert.True(Assert.Single(analysis.GroupLookups).IsPrivileged);
        Assert.Contains(analysis.Problems.Concat(analysis.Changes), static issue => issue.Severity == EventDetectionSeverity.High);
        Assert.NotNull(Assert.Single(analysis.Actions).Concern);
    }

    [Theory]
    [InlineData("0", "System")]
    [InlineData("12", "CachedRemoteInteractive")]
    [InlineData("13", "CachedUnlock")]
    public void SignInMethods_ReadTheSameForNumbersAndNames(string number, string name) {
        string[] methods = Analyze(new[] { number, name }.Select(static (type, index) =>
                Row(Security, 4624, index, ("TargetUserName", "user" + index), ("TargetDomainName", "CORP"), ("LogonType", type))))
            .SignIns.Select(static item => item.Method).Distinct().ToArray();

        Assert.NotEqual("Sign-in", Assert.Single(methods));
        Assert.Equal(name, ((LogonType)int.Parse(number)).ToString());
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
    public void Restarts_CrashRecordsWithoutStarts_AreOneRestartPerCrash() {
        const string power = "Microsoft-Windows-Kernel-Power";
        EventReportRestart[] restarts = Analyze(new[] {
            // One crash leaves several records; a computer that keeps crashing leaves the same one again.
            Row(power, 41, 0), Row("EventLog", 6008, 5), Row(power, 41, 300), Row(power, 41, 172_800)
        }).Restarts.ToArray();

        Assert.Equal(new[] { 1, 1, 2 }, restarts.Select(static item => item.Rows.Count));
        Assert.Equal(new DateTime?[] { Start.AddDays(2), Start.AddSeconds(300), Start }, restarts.Select(static item => item.UpUtc));
        Assert.DoesNotContain(restarts, static item => item.Planned);
    }

    [Theory]
    [InlineData(-90, true)]
    [InlineData(5, false)]
    public void Restarts_ACrashNeverStartsBeforeItEnds(int lastRunning, bool isKnown) {
        EventReportRestart restart = Assert.Single(Analyze(new[] {
            Row("EventLog", 6008, 5, ("ActionTimestampIso", Start.AddSeconds(lastRunning).ToString("o"))),
            Row("Microsoft-Windows-Kernel-General", 12, 0)
        }).Restarts);

        Assert.Equal(isKnown ? Start.AddSeconds(lastRunning) : null, restart.DownUtc);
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

    [Fact]
    public void Actions_TwoEditsOfOneSettingWithinASecond_StayTwoChanges() {
        EventReportAnalysis analysis = Analyze(new[] {
            Title(0, "Value Deleted", "Analyst", "op-1"), Title(0, "Value Deleted", "Manager", "op-2"),
            Title(0, "Value Added", "Manager", "op-1"), Title(0, "Value Added", "Director", "op-2")
        });

        Assert.Equal(new[] { ("Analyst", "Manager"), ("Manager", "Director") },
            analysis.Actions.Select(static action => (action.Before, action.After)).OrderBy(static change => change.Before));
    }

    [Fact]
    public void Actions_SameNameInTwoUnits_AreTwoObjects() => Assert.Equal(2, Analyze(new[] {
        Title(0, "Value Added", "Lead", "op-1", "OU=Sales"), Title(0, "Value Added", "Lead", "op-1", "OU=Research")
    }).Actions.Count);

    [Fact]
    public void Actions_AccountOptionsAndDelegationInOneEvent_AreBothReviewed() {
        EventReportAnalysis analysis = Analyze(new[] {
            Row(Security, 4742, 0, ("TargetUserName", "APP02$"), ("UserAccountControl", "%%2098"), ("AllowedToDelegateTo", "cifs/FS01")),
        });

        Assert.Equal(2, analysis.Actions.Count);
        Assert.All(analysis.Actions, static action => Assert.NotNull(action.Concern));
        Assert.Contains(analysis.Actions, static action => action.After == "cifs/FS01");
    }

    [Fact]
    public void Actions_MergedRecords_KeepTheEarliestTime() {
        EventReportAction action = Assert.Single(Analyze(new[] {
            Row(Security, 4738, 0, ("TargetUserName", "kit")), Row(Security, 4722, 1, ("TargetUserName", "kit"))
        }).Actions);

        Assert.Equal((EventReportActionKind.Enabled, Start), (action.Kind, action.TimeUtc));
    }

    [Theory]
    [InlineData("S-1-5-32-544", "Builtin", 4732, 2)]
    [InlineData("S-1-5-21-1-2-3-512", "CORP", 4728, 1)]
    public void Access_RemovalOnAnotherComputer_EndsOnlyDomainWideAccess(string sid, string domain, int added, int periods) {
        EventReportRow addition = Member(added, 0, "ONE");
        EventReportRow removal = Member(added + 1, 60, "TWO");

        Assert.Equal(periods, Analyze(new[] { addition, removal }).AccessPeriods.Count);

        EventReportRow Member(int eventId, int second, string computer) {
            EventReportRow row = Row(Security, eventId, second, ("TargetUserName", "Admins"), ("TargetDomainName", domain), ("TargetSid", sid),
                ("MemberName", "CN=Kit Marlow,DC=corp"));
            row.SourceComputer = computer;
            return row;
        }
    }

    [Theory]
    [InlineData("[LDAP://cn={11111111-1111-1111-1111-111111111111},cn=policies;0]", EventReportActionKind.Linked)]
    [InlineData("[LDAP://cn={11111111-1111-1111-1111-111111111111},cn=policies;0][LDAP://cn={22222222-2222-2222-2222-222222222222},cn=policies;0]", EventReportActionKind.Changed)]
    public void Actions_PolicyLinksWithoutTheEarlierList_ClaimOnlyWhatIsCertain(string links, EventReportActionKind kind) {
        EventReportAction action = Assert.Single(Analyze(new[] {
            Row(Security, 5136, 0, ("ObjectDN", "OU=Sales,DC=corp"), ("AttributeLDAPDisplayName", "gPLink"), ("OperationType", "Value Added"), ("AttributeValue", links))
        }).Actions);

        Assert.Equal(kind, action.Kind);
    }

    [Fact]
    public void Actions_SeveralPolicyLinks_KeepTheirRecordedState() => Assert.Equal("Policy {11111111…} (Link disabled), Policy {22222222…} (Enforced)", Assert.Single(Analyze(new[] {
        Row(Security, 5136, 0, ("ObjectDN", "OU=Sales,DC=corp"), ("AttributeLDAPDisplayName", "gPLink"), ("OperationType", "Value Added"), ("AttributeValue",
            "[LDAP://cn={11111111-1111-1111-1111-111111111111},cn=policies;1][LDAP://cn={22222222-2222-2222-2222-222222222222},cn=policies;2]"))
    }).Actions).After);

    [Fact]
    public void SignIns_SeparateDomainsAndUnknownResults() {
        EventReportAnalysis analysis = Analyze(new[] {
            SignIn(0, "CORP"), SignIn(1, "LAB"), SignIn(2, "corp.example.com"), Row(Security, 4776, 3, ("TargetUserName", "noah"))
        });

        Assert.Equal(new[] { @"CORP\jamie", @"LAB\jamie", "noah" }, analysis.SignIns.Select(static item => item.Account).OrderBy(static name => name, StringComparer.Ordinal));
        EventReportSignIn unknown = Assert.Single(analysis.SignIns, static item => item.Account == "noah");
        Assert.False(unknown.Succeeded || unknown.Refused);

        static EventReportRow SignIn(int second, string domain) => Row(Security, 4624, second, ("TargetUserName", "jamie"), ("TargetDomainName", domain), ("LogonType", "3"));
    }

    [Theory]
    [InlineData(new[] { "corp.a.test", "corp.b.test" }, new[] { @"CORP.A.TEST\alice", @"CORP.B.TEST\alice" })]
    [InlineData(new[] { "CORP", "corp.a.test", "eu.corp.a.test" }, new[] { @"CORP\alice", @"EU.CORP.A.TEST\alice" })]
    public void SignIns_DomainsThatShareAShortName_StaySeparate(string[] domains, string[] accounts) => Assert.Equal(accounts,
        Analyze(domains.Select(static (domain, index) => Row(Security, 4624, index, ("TargetUserName", "alice"), ("TargetDomainName", domain), ("LogonType", "3"))))
            .SignIns.Select(static item => item.Account).OrderBy(static name => name, StringComparer.Ordinal));

    [Fact]
    public void SignIns_NetworkAccessRecords_KeepTheAccountDomain() => Assert.Equal(new[] { @"CORP\alex", @"LAB\alex" },
        Analyze(new[] { "CORP", "LAB" }.Select(static (domain, index) => Row(Security, 6272, index, ("AccountName", "alex"), ("AccountDomain", domain))))
            .SignIns.Select(static item => item.Account).OrderBy(static name => name, StringComparer.Ordinal));

    [Fact]
    public void SignIns_RawNetworkAccessRecords_KeepTheirAccounts() => Assert.Equal(new[] { "alex", "kim" },
        Analyze(new[] { "alex", "kim" }.Select(static (name, index) => Row(Security, 6272, index, ("SubjectUserName", name), ("SubjectDomainName", "CORP"))))
            .SignIns.Select(static item => item.Account).OrderBy(static name => name, StringComparer.Ordinal));

    [Fact]
    public void Actions_RawMove_NamesTheObject() {
        EventReportAction action = Assert.Single(Analyze(new[] {
            Row(Security, 5139, 0, ("OldObjectDN", "CN=Jamie Stone,OU=Sales,DC=corp"), ("NewObjectDN", "CN=Jamie Stone,OU=Leavers,DC=corp"), ("ObjectClass", "user"))
        }).Actions);

        Assert.Equal(("Jamie Stone", "corp / Sales", "corp / Leavers"), (action.Target, action.Before, action.After));
    }

    [Fact]
    public void Lockouts_RecordedByTheDomainControllerAndThePdc_CountOnce() {
        EventReportRow[] rows = { Lockout(0, "DC01"), Lockout(2, "PDC01"), Lockout(300, "DC01") };

        EventReportAnalysis analysis = Analyze(rows);
        EventReportLockout lockout = Assert.Single(analysis.Lockouts);
        EventReportIssue problem = Assert.Single(analysis.Problems);

        Assert.Equal((2, 3), (lockout.Lockouts.Count, lockout.Records.Count));
        Assert.Equal(("mia was locked out twice", EventDetectionSeverity.Medium), (problem.Title, problem.Severity));
        Assert.Equal(new[] { "DC01", "PDC01" }, lockout.RecordedOn(lockout.Lockouts[0]));
        Assert.Equal(new[] { "DC01" }, lockout.RecordedOn(lockout.Lockouts[1]));

        static EventReportRow Lockout(int second, string computer) {
            EventReportRow row = Row(Security, 4740, second, ("UserAffected", @"CORP\mia"), ("ComputerLockoutOn", "PC022"));
            row.SourceComputer = computer;
            return row;
        }
    }

    [Fact]
    public void Lockouts_IgnoreTheSameNameInAnotherDomainAndTheCallingComputer() {
        EventReportAnalysis analysis = Analyze(new[] {
            Row(Security, 4740, 0, ("UserAffected", @"PC022\mia"), ("Who", @"CORP\DC01$")),
            Row(Security, 4740, 60, ("UserAffected", @"PC031\mia"), ("Who", @"CORP\DC01$")),
            Row(Security, 4767, 120, ("TargetUserName", "mia"), ("TargetDomainName", "LAB"))
        });

        EventReportLockout lockout = Assert.Single(analysis.Lockouts);
        Assert.Equal((@"CORP\mia", 2, false), (lockout.Account, lockout.Lockouts.Count, lockout.UnlockedAfter));
        Assert.Equal(@"CORP\mia was locked out twice", Assert.Single(analysis.Problems).Title);
    }

    [Fact]
    public void FailedSignIn_WithoutSubStatus_ExplainsTheStatus() => Assert.Equal("The account is locked out.", Assert.Single(Analyze(new[] {
        Row(Security, 4625, 0, ("TargetUserName", "mia"), ("SubStatus", "0x0"), ("Status", "0xc0000234"))
    }).Problems).LikelyCause);

    [Theory]
    [InlineData(false, EventDetectionSeverity.Critical)]
    [InlineData(true, EventDetectionSeverity.High)]
    public void Malware_IsHandledOnlyWhenEveryDetectionWas(bool handled, EventDetectionSeverity severity) {
        EventReportRow[] rows = { Detection(1116, 0, "PC01"), Detection(1116, 1, "PC02"), Detection(1117, 2, "PC02"), Detection(1117, 3, handled ? "PC01" : "PC02") };

        EventReportIssue issue = Assert.Single(Analyze(rows).Problems);

        Assert.Equal(severity, issue.Severity);
        Assert.Equal(!handled, issue.Impact.EndsWith("removed it on PC01.", StringComparison.Ordinal));

        static EventReportRow Detection(int eventId, int second, string computer) {
            EventReportRow row = Row("Microsoft-Windows-Windows Defender", eventId, second, ("Threat Name", "Test"));
            row.SourceComputer = computer;
            return row;
        }
    }

    [Fact]
    public void Malware_ADetectionIsHandledByItsOwnIdOrALaterActionWithoutOne() {
        Assert.Equal(EventDetectionSeverity.Critical, Severity(Defender(1116, 0, "a"), Defender(1116, 1, "b"), Defender(1117, 2, "a")));
        Assert.Equal(EventDetectionSeverity.High, Severity(Defender(1116, 0, "a"), Defender(1116, 1, "b"), Defender(1117, 2, "a"), Defender(1117, 3, null)));
        Assert.Equal(EventDetectionSeverity.Critical, Severity(Defender(1117, 0, "a"), Defender(1116, 1, null)));

        static EventDetectionSeverity Severity(params EventReportRow[] rows) => Assert.Single(Analyze(rows).Problems).Severity;
        static EventReportRow Defender(int eventId, int second, string? id) => Row("Microsoft-Windows-Windows Defender", eventId, second, ("Threat Name", "Test"), ("Detection ID", id));
    }

    [Fact]
    public void ARecoveryPasswordWithoutAResultIsNotCalledAChange() =>
        Assert.Contains("tried", Assert.Single(Analyze(new[] { Row(Security, 4794, 0, ("SubjectUserName", "admin"), ("Status", "-")) }).Changes).Title, StringComparison.Ordinal);

    [Fact]
    public void AnOldShutdownRequestDoesNotExplainALaterCrash() {
        const int week = 7 * 24 * 3600;
        EventReportRestart restart = Assert.Single(Analyze(new[] {
            Row("User32", 1074, 0, ("param7", "CORP\\bob"), ("param3", "Planned")),
            Row("Microsoft-Windows-Kernel-General", 12, week), Row("Microsoft-Windows-Kernel-Power", 41, week + 5)
        }).Restarts);

        Assert.False(restart.Planned);
        Assert.Null(restart.Actor);
        Assert.DoesNotContain("Planned", restart.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("S-1-5-7", null)]
    [InlineData("S-1-5-21-1-2-3-1105", "NTLM version 1")]
    public void AnAnonymousConnectionIsNoWeakSignIn(string sid, string? expected) =>
        Assert.Equal(expected, Assert.Single(Analyze(new[] { Row(Security, 4624, 0, ("TargetUserName", "account"), ("TargetUserSid", sid), ("LmPackageName", "NTLM V1")) }).SignIns).Weakness);

    [Fact]
    public void ASignInWithoutATargetIsNotBlamedOnTheCaller() =>
        Assert.Equal("Not recorded", Assert.Single(Analyze(new[] { Row(Security, 4625, 0, ("TargetUserName", "-"), ("SubjectUserName", "SYSTEM")) }).SignIns).Account);

    [Theory]
    [InlineData("Status", "0x0", null)]
    [InlineData("Status", "0xc000006a", "failed")]
    [InlineData("Status", "0xc0000022", "failed")]
    public void ARefusedRecoveryPasswordIsNoChange(string field, string value, string? expected) {
        EventReportAnalysis analysis = Analyze(new[] { Row(Security, 4794, 0, ("SubjectUserName", "admin"), (field, value)) });
        Assert.Equal(expected == null ? 1 : 0, analysis.Changes.Count);
        if (expected != null) { Assert.Contains(expected, Assert.Single(analysis.Problems).Title, StringComparison.Ordinal); }
    }

    [Theory]
    [InlineData(Security, 4739, "MachineAccountQuota", "0", "The domain policy")]
    [InlineData(Security, 4739, "LockoutThreshold", "5", "The password or lockout policy")]
    [InlineData("Microsoft-Windows-User Profiles Service", 1515, "x", "", "Windows set a user profile aside")]
    [InlineData("Microsoft-Windows-User Profiles Service", 1511, "x", "", "Somebody got a temporary profile")]
    [InlineData("Microsoft-Windows-TaskScheduler", 201, "ResultCode", "2147942402", "Scheduled task")]
    [InlineData("DFSR", 4004, "x", "", "DFS Replication has stopped")]
    [InlineData("DFSR", 5014, "x", "", "DFS Replication couldn't reach a partner")]
    [InlineData("Microsoft-Windows-Hyper-V-VMMS", 21024, "VmName", "APP01", "Virtual machine APP01 couldn't be moved")]
    [InlineData("MSSQLSERVER", 8957, "NoNameA7", "3", "A check of SQL Server database")]
    public void AServerEventIsDescribedByWhatItRecords(string provider, int eventId, string field, string value, string title) {
        EventReportAnalysis analysis = Analyze(new[] { Row(provider, eventId, 0, (field, value)) });
        Assert.StartsWith(title, Assert.Single(analysis.Problems.Concat(analysis.Changes)).Title, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryBuiltInRuleExplainsItselfAndNamesItsTechnique() {
        foreach (EventDetectionRuleDefinition rule in EventDetectionCatalog.GetBuiltInRules().Select(static rule => rule.Definition)) {
            Assert.True(EventIssueCatalog.DetectionGuide(rule.RuleId) != null, rule.RuleId + " has no explanation");
            foreach (string tag in rule.Tags.Where(static tag => tag.StartsWith("attack.t", StringComparison.Ordinal))) {
                string id = tag.Substring(7).ToUpperInvariant();
                Assert.NotEqual(id, EventIssueCatalog.TechniqueName(id));
            }
        }
    }

    [Fact]
    public async Task OtherChanges_AreListedOnTheOverviewAndCountedInTheEmail() {
        EventReportRow service = Row("Service Control Manager", 7045, 0, ("ServiceName", "Backup agent"));
        Assert.Contains("1 change on computers", ReportHtml.Expand(EventReportHtmlRenderer.Render(Report(new[] { service }))), StringComparison.Ordinal);

        EventEmailPackage email = await EventReportEmailRenderer.RenderAsync(Report(new[] { service, Row(Security, 4720, 1, ("TargetUserName", "mia")) }));
        Assert.Contains("Changes on computers", email.PlainText, StringComparison.Ordinal);
        Assert.Contains("Backup agent", email.PlainText, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherChanges_AreCountedByOccurrence() {
        EventReportAnalysis analysis = Analyze(new[] {
            Row("Microsoft-Windows-Windows Defender", 5007, 0), Row("Microsoft-Windows-Windows Defender", 5007, 1), Row(Security, 4720, 2, ("TargetUserName", "mia"))
        });

        Assert.Single(EventReportWording.OtherChanges(analysis));
        Assert.Equal(2, EventReportWording.CountOtherChanges(analysis));
    }

    [Fact]
    public void SignIns_RawLdapRecords_KeepTheAccountAndTheAddress() => Assert.Equal(
        new[] { ("svc-phone", "10.20.9.5", 2), ("svc-scan", "fd00::5", 1) },
        Analyze(new[] { ("10.20.9.5:50112", @"CORP\svc-phone"), ("10.20.9.5:50118", @"CORP\svc-phone"), ("[fd00::5]:50120", @"CORP\svc-scan") }
            .Select(static (item, index) => Row("Microsoft-Windows-ActiveDirectory_DomainService", 2889, index, ("NoNameA0", item.Item1), ("NoNameA1", item.Item2), ("NoNameA2", "1"))))
            .SignIns.Select(static item => (item.Account, item.Origin, item.Count)));

    [Theory]
    [InlineData(4723)]
    [InlineData(4724)]
    public void FailedPasswordAttempts_AreNotChanges(int eventId) {
        EventReportAnalysis analysis = EventReportAnalyzer.Analyze(EventReportEngine.Create(new object[] { Attempt("mia", Keywords.AuditFailure), Attempt("alex", Keywords.AuditSuccess) }));

        EventReportAction change = Assert.Single(analysis.Actions);
        Assert.Equal("alex", change.Target);
        Assert.Equal(true, Assert.Single(change.Rows).ToDictionary()["AuditSucceeded"]);
        Assert.Contains(analysis.Activity, static item => item.Title.EndsWith("that failed", StringComparison.Ordinal) && item.Count == 1);

        EventObject Attempt(string account, Keywords outcome) => new SavedEventRecord {
            EventId = eventId, ProviderName = Security, Channel = "Security", Computer = "DC01.corp.example.com", TimeCreatedUtc = Start,
            Keywords = (long)outcome, Data = new Dictionary<string, string> { ["TargetUserName"] = account }
        }.ToEventObject("synthetic.evtx", EventReadMode.StructuredData);
    }

    [Fact]
    public void Actions_TypedPolicyChanges_KeepPoliciesApart() {
        EventReportAnalysis analysis = Analyze(new[] { Change(0, "11111111", "%%14675", "Old"), Change(1, "22222222", "%%14674", "New") });

        Assert.Equal(2, analysis.Actions.Count);
        Assert.All(analysis.Actions, static action => Assert.StartsWith("CN={", action.TargetPath, StringComparison.Ordinal));

        static EventReportRow Change(int second, string id, string operation, string value) => Row(Security, 5136, second,
            ("GpoName", "CN={" + id + "-0000-0000-0000-000000000000},CN=Policies,CN=System,DC=corp"), ("ObjectClass", "groupPolicyContainer"),
            ("AttributeLDAPDisplayName", "displayName"), ("OperationType", operation), ("AttributeValue", value), ("Who", @"CORP\adm.robin"));
    }

    [Fact]
    public void Actions_ChangesWithoutATimeStillFormAPair() {
        EventReportRow[] rows = { Title(0, "%%14675", "Old", "operation"), Title(0, "%%14674", "New", "operation") };
        foreach (EventReportRow row in rows) {
            row.TimeCreated = DateTime.MinValue;
        }

        Assert.Single(Analyze(rows).Actions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Actions_ManyValuesAtOnceKeepTheirPairs(bool removedFirst) {
        // A script replaces thousands of values within one second.
        const int count = 20000;
        var rows = new List<EventReportRow>();
        for (int half = 0; half < 2; half++) {
            rows.AddRange(Enumerable.Range(0, count).Select(index => {
                bool removed = half == 0 == removedFirst;
                EventReportRow row = Title(0, removed ? "%%14675" : "%%14674", (removed ? "Old" : "New") + index, "operation-" + index);
                row.RecordId = rows.Count + index;
                return row;
            }).ToArray());
        }
        var time = System.Diagnostics.Stopwatch.StartNew();
        EventReportAnalysis analysis = Analyze(rows);

        Assert.Equal(count, analysis.Actions.Count);
        Assert.All(analysis.Actions, static action => Assert.Equal(action.Before!.Substring(3), action.After!.Substring(3)));
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(10), $"The analysis took {time.Elapsed}.");
    }

    [Fact]
    public void Findings_KeepTheHighestSeverityAndAddNoActivity() {
        EventReport report = Report(new[] { Finding(4720, 0, EventDetectionSeverity.High), Finding(4625, 60, EventDetectionSeverity.Low) });
        foreach (EventReportRow row in report.Rows) {
            row.Type = "DetectionFinding";
        }

        EventReportAnalysis analysis = EventReportAnalyzer.Analyze(report);

        Assert.Equal(EventDetectionSeverity.High, Assert.Single(analysis.Problems).Severity);
        Assert.Empty(analysis.Actions);
        Assert.Empty(analysis.SignIns);

        static EventReportRow Finding(int eventId, int second, EventDetectionSeverity severity) =>
            Row(Security, eventId, second, ("RuleId", "synthetic-rule"), ("Status", "Open"), ("Severity", severity.ToString()));
    }

    [Fact]
    public void Findings_AfterPrivacyReduction_StillAddNoActivity() {
        EventReport report = Report(new[] {
            Row(Security, 4720, 0, ("RuleId", "synthetic-rule"), ("Status", "Open"), ("UserAffected", @"CORP\kit")),
            Row(Security, 4720, 1, ("UserAffected", @"CORP\kit"))
        });
        report.Rows[0].Type = "DetectionFinding";
        report.Rows[1].Type = "IncidentTimeline";
        report.Rows[1].Values = new Dictionary<string, object?> { ["Kind"] = "Finding", ["UserAffected"] = @"CORP\kit" };

        EventReport reduced = EventReportPrivacy.Apply(report);
        EventReportAnalysis analysis = EventReportAnalyzer.Analyze(reduced);

        Assert.Empty(analysis.Actions);
        Assert.Equal(0, analysis.Timeline.Sum(static bucket => bucket.Changes));
        Assert.Equal(0, EventReportWording.EventCount(reduced));
        var options = new EventReportPrivacyOptions { PseudonymizedValueFields = new[] { "Kind" } };
        Assert.Throws<ArgumentException>(() => EventReportPrivacy.Apply(report, options, new byte[32]));
    }

    [Fact]
    public void Findings_ReportSaysWhatTheBuiltInRulesMeanAndCountsEachEventOnce() {
        EventObservation[] observations = EventDetectionCatalog.GetBuiltInFixtures().SelectMany(static fixture => fixture.Observations)
            .GroupBy(static observation => observation.Identity, StringComparer.Ordinal).Select(static copies => copies.First()).ToArray();
        EventDetectionFinding[] findings = EventDetectionEngine.Evaluate(observations, EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules())).Findings
            .Where(static finding => finding.Status == EventDetectionFindingStatus.Matched).ToArray();
        EventReport report = EventDetectionReportEngine.Create(observations, findings).PresentationReport;

        EventReportAnalysis analysis = EventReportAnalyzer.Analyze(report);
        string html = ReportHtml.Expand(EventReportHtmlRenderer.Render(report), tables: false);

        // The findings and the timeline that repeats them aren't more events.
        Assert.Equal(observations.Length, EventReportWording.EventCount(report));
        Assert.Contains("\"detections\"", html, StringComparison.Ordinal);
        Assert.All(analysis.Problems, static issue => Assert.DoesNotContain("Observation matched", issue.Impact, StringComparison.Ordinal));
        EventReportIssue cleared = Assert.Single(analysis.Problems, static issue => issue.Evidence.Any(static fact => fact.Value.StartsWith("EVX-EVENTING-0001", StringComparison.Ordinal)));
        Assert.Contains("Security log", cleared.Impact, StringComparison.Ordinal);
    }

    [Fact]
    public void Findings_AccountsKeepTheirDomainOnlyWhenTwoDomainsShareTheName() {
        EventReport report = Report(new[] { @"CORP\alex", "alex@CORP.EXAMPLE.COM", @"LAB\alex", @"CORP\robin" }.Select(static (account, index) =>
            Row(Security, 4625, index, ("RuleId", "synthetic-rule"), ("Severity", "Medium"), ("Account", account))));
        foreach (EventReportRow row in report.Rows) {
            row.Type = "DetectionFinding";
        }

        EventReportIssue issue = Assert.Single(EventReportAnalyzer.Analyze(report).Problems);

        Assert.Equal(@"CORP\alex (2), LAB\alex (1), robin (1)", Assert.Single(issue.Evidence, static fact => fact.Label == "Accounts").Value);
    }

    [Fact]
    public void Findings_NameTheDomainOfALockedAccountInsteadOfTheCallingComputer() {
        EventObject lockout = new SavedEventRecord {
            EventId = 4740, RecordId = 1, ProviderName = Security, Channel = "Security", Computer = "DC01", TimeCreatedUtc = Start, RawXml = "<Event/>",
            Data = new Dictionary<string, string> { ["TargetUserName"] = "alex", ["TargetDomainName"] = "PC022", ["SubjectUserName"] = "DC01$", ["SubjectDomainName"] = "CORP" }
        }.ToEventObject("synthetic.evtx", EventReadMode.StructuredData);
        EventObservation observation = EventObservation.Create(lockout);

        Assert.Equal(@"CORP\alex", EventReportProjectionFactory.FindingAccount(observation));
        Assert.Equal("PC022", EventReportProjectionFactory.FindingAddress(observation));
    }

    [Fact]
    public void Findings_CountOnlyRulesThatMatchedAndKeepWhatWasNotCovered() {
        EventReport report = Report(new[] { "Matched", "Error" }.Select(static (status, index) =>
            Row(Security, 4625, index, ("RuleId", "synthetic-rule"), ("Severity", "Medium"), ("Status", status), ("MissingCoverage", "target:DC09"))));
        foreach (EventReportRow row in report.Rows) {
            row.Type = "DetectionFinding";
        }

        string html = ReportHtml.Expand(EventReportHtmlRenderer.Render(report));

        Assert.Contains("2 findings from 1 rule.", html, StringComparison.Ordinal);
        Assert.Contains("target:DC09", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Findings_AccountsOfDomainsWithTheSameFirstLabelStayApart() {
        EventReport report = Report(new[] { "alex@corp.example.com", "alex@corp.example.org", @"CORP\robin" }.Select(static (account, index) =>
            Row(Security, 4625, index, ("RuleId", "synthetic-rule"), ("Severity", "Medium"), ("Tags", "attack.t1110"), ("Account", account))));
        foreach (EventReportRow row in report.Rows) {
            row.Type = "DetectionFinding";
        }

        EventReportIssue issue = Assert.Single(EventReportAnalyzer.Analyze(report).Problems);

        Assert.Equal(@"CORP.EXAMPLE.COM\alex (1), CORP.EXAMPLE.ORG\alex (1), robin (1)", Assert.Single(issue.Evidence, static fact => fact.Label == "Accounts").Value);
        Assert.Equal("T1110 Brute Force", Assert.Single(issue.Evidence, static fact => fact.Label == "ATT&CK technique").Value);
    }

    [Theory]
    [InlineData("2001:4860:4860:0:0:0:0:8888", "2001:4860:4860::8888")]
    [InlineData("::ffff:10.0.0.5", "10.0.0.5")]
    [InlineData("10.0.0.5", "10.0.0.5")]
    [InlineData("PC01", "PC01")]
    public void SignIns_OneAddressHasOneSpelling(string recorded, string expected) =>
        Assert.Equal(expected, EventActivityBuilder.CanonicalAddress(recorded));

    [Fact]
    public void Findings_NameTheAffectedAccountForSignInsAndTheActorForChanges() {
        EventReportRow[] rows = EventDetectionEngine.Evaluate(
                EventDetectionCatalog.GetBuiltInFixtures().SelectMany(static fixture => fixture.Observations).ToArray(),
                EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules())).Findings
            .Select(static finding => EventReportProjectionFactory.Create(finding).Row).ToArray();

        Assert.All(rows.Where(static row => row.EventId == 4625), static row => Assert.StartsWith(@"CONTOSO\fixture-user", row.Values["Account"]!.ToString(), StringComparison.Ordinal));
        Assert.All(rows.Where(static row => row.EventId == 4740), static row => Assert.Equal(@"CONTOSO\fixture-user", row.Values["Account"]));
        Assert.All(rows.Where(static row => row.EventId == 4728), static row =>
            Assert.Equal((@"CONTOSO\fixture-admin", @"CONTOSO\Domain Admins"), (row.Values["Account"], row.Values["Target"])));
    }

    [Fact]
    public void Render_SignInsPointOutASourceThatTriedSeveralAccounts() {
        string html = ReportHtml.Expand(EventReportHtmlRenderer.Render(Report(new[] {
            Refused(0, "admin", "203.0.113.45"), Refused(1, "test", "203.0.113.45"), Refused(2, "guest", "203.0.113.45"),
            Refused(3, "robin", "10.20.4.17"), Refused(4, "robin", "10.20.4.17"), Refused(5, "alex", "10.20.4.17")
        })), tables: false);

        Assert.Contains("203.0.113.45 was refused for 3 accounts", html, StringComparison.Ordinal);
        Assert.DoesNotContain("10.20.4.17 was refused for", html, StringComparison.Ordinal);

        static EventReportRow Refused(int second, string account, string address) =>
            Row(Security, 4625, second, ("TargetUserName", account), ("SubStatus", "0xc000006a"), ("IpAddress", address));
    }

    [Fact]
    public void Crashes_FollowUpWithoutItsOwnRecord_CountsAsAnotherCrash() {
        EventReportIssue issue = Assert.Single(Analyze(new[] {
            Row("Application Error", 1000, 0, ("AppName", "worker.exe")), Runtime(1), Runtime(86_400), Runtime(172_800)
        }).Problems);

        Assert.Equal((3, 1, EventDetectionSeverity.Medium), (issue.Count, issue.RelatedCount, issue.Severity));
        Assert.Equal(Start.AddSeconds(172_800), issue.LastSeenUtc);

        static EventReportRow Runtime(int second) => Row(".NET Runtime", 1026, second, ("Data", "Application: worker.exe\nException Info: System.InvalidOperationException"));
    }

    [Fact]
    public void Actions_AuditPolicyTurnedOffAndOnAgain_AreTwoChanges() {
        EventReportAction[] changes = Analyze(new[] { "%%8448", "%%8449" }.Select(static (code, index) =>
                Row(Security, 4719, index, ("SubcategoryGuid", "{0CCE9215-69AE-11D9-BED3-505054503030}"), ("AuditPolicyChanges", code), ("SubjectUserName", "adm.robin"))))
            .Actions.OrderBy(static action => action.TimeUtc).ToArray();

        Assert.Equal(new[] { "Success auditing turned off", "Success auditing turned on" }, changes.Select(static action => action.After));
        Assert.Equal(new[] { true, false }, changes.Select(static action => action.Concern != null));
    }

    [Fact]
    public void Actions_AccountValuesWindowsWritesAsCodes_ReadAsWords() => Assert.Equal(new[] { "Never", "Not set" },
        Analyze(new[] { Row(Security, 4738, 0, ("UserAffected", @"CORP\kit"), ("AccountExpires", "%%1794"), ("ScriptPath", "<value not set>"),
                ("ProfilePath", "-"), ("Who", @"CORP\adm.robin")) })
            .Actions.Select(static action => action.After).OrderBy(static value => value, StringComparer.Ordinal));

    [Fact]
    public void Actions_SameNameInTwoDomains_StaySeparate() => Assert.Equal(new[] { @"corp.example.com\alex", @"lab.example.com\alex" },
        Analyze(new[] { "corp.example.com", "lab.example.com" }.Select(static (domain, index) => Row(Security, 4725, index, ("UserAffected", domain + @"\alex"), ("Who", @"CORP\adm.robin"))))
            .Actions.Select(static action => action.TargetDomain + @"\" + action.Target).OrderBy(static name => name, StringComparer.Ordinal));

    [Fact]
    public void Actions_FullDomainNameAndItsShortName_AreOneChange() => Assert.Single(Analyze(new[] {
        Row(Security, 4725, 0, ("UserAffected", @"corp.example.com\alex"), ("Who", @"CORP\adm.robin")),
        Row(Security, 4725, 1, ("UserAffected", @"CORP\alex"), ("Who", @"CORP\adm.robin"))
    }).Actions);

    [Fact]
    public void Actions_AccountsWhoseNamesDifferOnlyInPunctuation_StaySeparate() => Assert.Equal(new[] { "john-smith", "john.smith" },
        Analyze(new[] { "john.smith", "john-smith" }.Select(static (name, index) => Row(Security, 4725, index, ("UserAffected", @"CORP\" + name), ("Who", @"CORP\adm.robin"))))
            .Actions.Select(static action => action.Target));

    [Fact]
    public void SignIns_TypedFailures_KeepTheWorkstation() {
        EventReport report = Report(new[] { "PC01", "PC02" }.Select(static (computer, index) =>
            Row(Security, 4625, index, ("ObjectAffected", @"CORP\mia"), ("Who", computer), ("IpAddress", "-"))));
        foreach (EventReportRow row in report.Rows) {
            row.Type = nameof(EventType.ADUserLogonFailed);
        }

        Assert.Equal(new[] { "PC01", "PC02" }, EventReportAnalyzer.Analyze(report).SignIns.Select(static item => item.Origin).OrderBy(static name => name, StringComparer.Ordinal));
    }

    [Fact]
    public void Occurrences_AreAnalyzedFromTheEventsTheyStandFor() {
        EventReportRow created = Row(Security, 4720, 0, ("TargetUserName", "alex"), ("SubjectUserName", "adm.robin"));
        EventReport grouped = EventOccurrenceReportFactory.Create(EventOccurrenceEngine.Group(new[] { created, created }, new EventOccurrenceOptions { Mode = EventDuplicateMode.Transport }));

        Assert.Equal("alex", Assert.Single(EventReportAnalyzer.Analyze(grouped).Actions).Target);
        Assert.Contains("alex", EventReportHtmlRenderer.Render(grouped), StringComparison.Ordinal);
        Assert.DoesNotContain("alex", EventReportHtmlRenderer.Render(EventReportPrivacy.Apply(grouped)), StringComparison.Ordinal);
    }

    [Fact]
    public void SignIns_SameEventNumberFromAnotherProvider_IsNotLdap() => Assert.Empty(Analyze(new[] { Row("Contoso Backup", 2889, 0) }).SignIns);

    [Fact]
    public void Timeline_CountsEveryReconstructedChange() => Assert.Equal((1, 0), (
        Analyze(new[] { Row(Security, 4741, 0, ("TargetUserName", "PC01$")) }).Timeline.Sum(static bucket => bucket.Changes),
        Analyze(new[] { Row(Security, 4741, 0, ("TargetUserName", "PC01$")) }).Timeline.Sum(static bucket => bucket.Other)));

    [Theory]
    [InlineData(4728, 4729, EventReportActionKind.MemberAdded, EventReportActionKind.MemberRemoved)]
    [InlineData(4725, 4722, EventReportActionKind.Disabled, EventReportActionKind.Enabled)]
    [InlineData(4727, 4730, EventReportActionKind.Created, EventReportActionKind.Deleted)]
    public void Actions_UndoneAndRepeatedWithinTwoSeconds_KeepEveryChange(int change, int undo, EventReportActionKind changed, EventReportActionKind undone) => Assert.Equal(
        new[] { changed, undone, changed },
        Analyze(new[] { change, undo, change }.Select(static (id, index) => Row(Security, id, index, ("TargetUserName", "VPN Users"), ("MemberName", "CN=mia,DC=corp,DC=example,DC=com"), ("SubjectUserName", "adm.robin"))))
            .Actions.OrderBy(static action => action.TimeUtc).Select(static action => action.Kind));

    [Fact]
    public void Restarts_CrashFromTheEventlogProviderName_IsACrash() => Assert.False(Assert.Single(Analyze(new[] {
        Row("Microsoft-Windows-Eventlog", 6008, 0)
    }).Restarts).Planned);

    [Fact]
    public void Problems_UpdatesWhoseTitlesDifferOnlyAtTheEnd_StaySeparate() {
        string title = "Security Update for Microsoft .NET Framework 3.5, 4.8 and 4.8.1 for Windows Server 2022 for x64 (KB" + new string('0', 30);
        Assert.Equal(2, Analyze(new[] {
            Row("Microsoft-Windows-WindowsUpdateClient", 20, 0, ("UpdateTitle", title + "1)")),
            Row("Microsoft-Windows-WindowsUpdateClient", 20, 1, ("UpdateTitle", title + "2)"))
        }).Problems.Count);
    }

    [Fact]
    public void Actions_PasswordLastSetToZero_MeansChangeAtNextLogon() => Assert.Equal("Must change password at next logon", Assert.Single(Analyze(new[] {
        Row(Security, 5136, 0, ("ObjectDN", "CN=Jamie Stone,OU=People,DC=corp,DC=example"), ("ObjectClass", "user"), ("AttributeLDAPDisplayName", "pwdLastSet"),
            ("OperationType", "Value Added"), ("AttributeValue", "0"), ("Who", @"CORP\adm.robin"))
    }).Actions).After);

    [Fact]
    public void Restarts_ShutdownsWithoutStarts_StaySeparate() {
        const string kernel = "Microsoft-Windows-Kernel-General";
        EventReportRestart[] restarts = Analyze(new[] {
            Row("EventLog", 6006, 0), Row(kernel, 13, 20), Row(kernel, 13, 86_400), Row("EventLog", 6006, 172_800),
            Row("Microsoft-Windows-Kernel-Power", 41, 518_400), Row(kernel, 13, 604_800)
        }).Restarts.ToArray();

        Assert.Equal(new[] { 1, 1, 1, 1, 2 }, restarts.Select(static item => item.Rows.Count));
        Assert.Equal(new[] { true, false, true, true, true }, restarts.Select(static item => item.Planned));
    }

    [Fact]
    public void Restarts_TwoWithinMinutes_KeepTheirOwnStart() => Assert.Equal(new[] { 300, 0 },
        Analyze(new[] {
            Row("Microsoft-Windows-Kernel-General", 12, 0), Row("Microsoft-Windows-Kernel-Power", 41, 1),
            Row("Microsoft-Windows-Kernel-General", 12, 300), Row("Microsoft-Windows-Kernel-Power", 41, 301)
        }).Restarts.Select(static restart => (int)(restart.UpUtc!.Value - Start).TotalSeconds));

    [Fact]
    public void Render_LookupsOfAUserAndAGroupWithOneName_HaveTheirOwnColumns() {
        string html = ReportHtml.Expand(EventReportHtmlRenderer.Render(Report(new[] { 4798, 4799 }.Select(static (eventId, index) =>
            Row(Security, eventId, index, ("Who", @"CORP\kit"), ("TargetUserName", "Operators"))))));

        Assert.Contains("Operators (group)", html, StringComparison.Ordinal);
        Assert.Contains("Operators (user)", html, StringComparison.Ordinal);
    }

    [Fact]
    public void GroupPolicyAuditActor_IsTheResponsibleAccount() => Assert.Equal(@"CORP\adm.robin", Assert.Single(Analyze(new[] {
        Row(Security, 5136, 0, ("ObjectDN", "CN=x,DC=corp"), ("AttributeLDAPDisplayName", "displayName"), ("Actor", @"CORP\adm.robin"))
    }).Actions).Actor);

    [Theory]
    [InlineData(Security, 4766, "tried to add SID history")]
    [InlineData("Microsoft-Windows-LAPS", 10031, "stopped somebody from changing")]
    [InlineData("Microsoft-Windows-LAPS", 10028, "couldn't manage")]
    [InlineData("Microsoft-Windows-FailoverClustering", 1564, "witness")]
    [InlineData("Microsoft-Windows-FailoverClustering", 1135, "dropped out")]
    public void ServerProblems_SayWhatHappened(string provider, int eventId, string expected) {
        EventReportRow row = Row(provider, eventId, 0);
        // Windows records a refused SID history as a failure.
        if (eventId == 4766) { row.AuditSucceeded = false; }

        Assert.Contains(expected, Assert.Single(Analyze(new[] { row }).Problems).Title, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("NETLOGON", 5827, 5829, "refused", "accepted")]
    [InlineData("Microsoft-Windows-CertificationAuthority", 100, 74, "can't issue", "revocation list")]
    [InlineData("Microsoft-Windows-Hyper-V-Worker", 12030, 18560, "didn't start", "crashed")]
    [InlineData("Microsoft-Windows-FailoverClustering", 5142, 5120, "is unavailable", "interrupted")]
    [InlineData("Microsoft-Windows-FailoverClustering", 1177, 1135, "lost its quorum", "dropped out")]
    [InlineData("Microsoft-Windows-Hyper-V-VMMS", 16050, 15130, "run out of disk space", "didn't start")]
    [InlineData("Microsoft-Windows-Hyper-V-VMMS", 32086, 32022, "is suspended", "failed once")]
    public void ServerProblems_WithDifferentOutcomes_AreCountedApart(string provider, int first, int second, string firstTitle, string secondTitle) {
        IReadOnlyList<EventReportIssue> problems = Analyze(new[] { Row(provider, first, 0), Row(provider, second, 1) }).Problems;

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, issue => issue.Count == 1 && issue.Title.Contains(firstTitle, StringComparison.Ordinal));
        Assert.Contains(problems, issue => issue.Count == 1 && issue.Title.Contains(secondTitle, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(4885, 4896, "Auditing", "Records")]
    [InlineData(4706, 4707, "was created", "was removed")]
    public void ServerChanges_WithDifferentOutcomes_AreReportedApart(int first, int second, string firstTitle, string secondTitle) =>
        Assert.Collection(Analyze(new[] { Row(Security, first, 0), Row(Security, second, 1) }).Changes.OrderBy(static change => change.Title, StringComparer.Ordinal),
            change => Assert.Contains(firstTitle, change.Title, StringComparison.Ordinal),
            change => Assert.Contains(secondTitle, change.Title, StringComparison.Ordinal));

    [Fact]
    public void ServiceSignInFailure_AfterAnotherFailure_KeepsBothCauses() {
        EventReportIssue issue = Assert.Single(Analyze(new[] {
            Row("Service Control Manager", 7000, 0, ("param1", "Agent"), ("param2", "%%2")),
            Row("Service Control Manager", 7038, 7200, ("param1", "Agent"), ("param2", "svc"), ("param3", "%%1326"))
        }).Problems);

        Assert.Contains("program file", issue.LikelyCause, StringComparison.Ordinal);
        Assert.Contains("sign in", issue.LikelyCause, StringComparison.Ordinal);
        Assert.Contains(issue.Evidence, static fact => fact.Label == "Error" && fact.Value.Contains("1326", StringComparison.Ordinal));
    }

    [Fact]
    public void ServiceSignInFailure_RightAfterATimeout_IsPartOfTheSameFailure() {
        EventReportIssue issue = Assert.Single(Analyze(new[] {
            Row("Service Control Manager", 7009, 0, ("param1", "30000"), ("param2", "Agent")),
            Row("Service Control Manager", 7038, 1, ("param1", "Agent"), ("param2", "svc"), ("param3", "%%1326"))
        }).Problems);

        Assert.Equal(1, issue.Count);
        Assert.Contains("sign in", issue.LikelyCause, StringComparison.Ordinal);
        Assert.DoesNotContain("At another time", issue.LikelyCause, StringComparison.Ordinal);
        Assert.Contains(issue.Evidence, static fact => fact.Label == "Error" && fact.Value.Contains("1326", StringComparison.Ordinal));
    }

    [Fact]
    public void ServiceSignInFailure_LongAfterAFailedStart_CountsAgain() => Assert.Equal(2, Assert.Single(Analyze(new[] {
        Row("Service Control Manager", 7000, 1, ("param1", "Agent"), ("param2", "%%1069")),
        Row("Service Control Manager", 7038, 0, ("param1", "Agent"), ("param2", "svc"), ("param3", "%%1326")),
        Row("Service Control Manager", 7038, 7200, ("param1", "Agent"), ("param2", "svc"), ("param3", "%%1326"))
    }).Problems).Count);

    [Fact]
    public void ServiceSignInFailure_WithoutTheFailedStart_NamesTheAccountAndTheCause() {
        EventReportIssue issue = Assert.Single(Analyze(new[] {
            Row("Service Control Manager", 7038, 0, ("param1", "Agent"), ("param2", @"CORP\svc"), ("param3", "%%1326"))
        }).Problems);

        Assert.Contains("sign in", issue.LikelyCause, StringComparison.Ordinal);
        Assert.Contains(issue.Evidence, static fact => fact.Label == "Account" && fact.Value == @"CORP\svc");
        Assert.Contains(issue.Evidence, static fact => fact.Label == "Error" && fact.Value == "1326");
    }

    private static EventReportRow Title(int second, string operation, string value, string correlation, string unit = "OU=People") => Row(Security, 5136, second,
        ("ObjectDN", "CN=Jamie Stone," + unit + ",DC=corp"), ("ObjectClass", "user"), ("AttributeLDAPDisplayName", "title"),
        ("OperationType", operation), ("AttributeValue", value), ("OpCorrelationID", correlation));

    private static EventReportAnalysis Analyze(IEnumerable<EventReportRow> rows) => EventReportAnalyzer.Analyze(Report(rows));

    private static EventReport Report(IEnumerable<EventReportRow> rows) =>
        EventReportEngine.CreateStored(rows.ToArray(), new[] { EventReportSectionSchema.CreateGeneric() }, "Synthetic report");

    private static EventReportRow Row(string provider, int eventId, int second, params (string Name, object? Value)[] values) => new() {
        Type = "Generic", Provider = provider, EventId = eventId, TimeCreated = Start.AddSeconds(second), RecordId = second + 1,
        SourceComputer = "DC01.corp.example.com", SourceLog = "Security", Message = "Synthetic event",
        Values = values.ToDictionary(static item => item.Name, static item => item.Value)
    };
}
