using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

internal static partial class EventIssueCatalog {
    internal const string SignInArea = "Sign-in";
    private const string AccountArea = "Accounts and groups";
    private const string AuditArea = "Auditing";
    private const string AntivirusArea = "Microsoft Defender";
    private const string Defender = "Microsoft-Windows-Windows Defender";

    private static readonly string[] SignInReason = { "SubStatus", "Status", "FailureReason" };
    private static readonly string[] SourceAddress = { "IpAddress", "ClientAddress" };
    internal static readonly string[] LockoutSource = { "ComputerLockoutOn", "CallerComputerName", "TargetDomainName" };
    internal static readonly string[] AffectedAccount = { "UserAffected", "ObjectAffected", "TargetUserName", "AccountName" };

    private static IEnumerable<EventIssueDefinition> SecurityRules() {
        yield return Problem("failed-sign-in", SignInArea, Security, new[] { 4625 }, (events, text) => {
            text.Title = $"{events.Subject ?? "An account"} failed to sign in {events.Times}{events.OnComputers}";
            text.Severity = FailureSeverity(events.Count);
            text.LikelyCause = events.Common(SignInFailure) ?? string.Empty;
            text.Impact = events.Count >= 10
                ? "This many failures is either something retrying an old password, which can lock the account, or someone guessing."
                : "A few failures are normal when people mistype a password.";
            text.Fact("Reason", events.Summary(static row => SignInFailure(row)?.TrimEnd('.') ?? Field(row, SignInReason)));
            text.Fact("From address", events.Summary(SourceAddress));
            text.Fact("From computer", events.Summary(Workstation));
            text.Step("Check whether the account normally signs in from the addresses and computers in the evidence.");
            text.Step("Look there for saved passwords: services, scheduled tasks, mapped drives and phones.");
        }).GroupBy(AffectedAccount);

        yield return Problem("kerberos-failure", SignInArea, Security, new[] { 4771 }, (events, text) => {
            text.Title = $"{events.Subject ?? "An account"} was refused by a domain controller {events.Times}";
            text.Severity = FailureSeverity(events.Count);
            text.Impact = "The account couldn't sign in to the domain on these attempts.";
            text.LikelyCause = KerberosFailure(events.Common("Status", "FailureCode")) ?? string.Empty;
            text.Fact("From address", events.Summary(SourceAddress));
            text.Step("Check the address in the evidence for a saved or outdated password.");
        }).GroupBy(AffectedAccount);

        yield return Problem("account-lockout", SignInArea, Security, new[] { 4740 }, (events, text) => {
            string account = events.Subject ?? "An account";
            // The domain controller that handled a lockout and the PDC emulator both record it; the evidence keeps both.
            int lockouts = EventActivityBuilder.SameLockouts(events.Rows.Reverse()).Length;
            text.Title = lockouts == 1 ? $"{account} was locked out" : $"{account} was locked out {EventIssueContext.TimesText(lockouts)}";
            text.Severity = lockouts >= 3 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = "The person or service using it can't sign in until the lockout ends or someone unlocks it.";
            text.LikelyCause = lockouts > 1
                ? "Something keeps using an old password, most likely a service, scheduled task, mapped drive or phone."
                : "Too many wrong passwords in a short time.";
            text.Fact("Locked out from", events.Summary(LockoutSource));
            text.Step(events.Common(LockoutSource) is { } caller
                ? $"Look on {caller} for saved credentials of this account."
                : "Find the source computer in the domain controller's failed sign-in events.");
            text.Step("Remove the old password before unlocking the account, or it will lock again.");
        }).GroupBy(AffectedAccount);

        yield return Problem("log-cleared", AuditArea, "Microsoft-Windows-Eventlog", new[] { 104, 1102 }, (events, text) => {
            bool security = events.Only(1102).Count > 0;
            text.Title = $"{(security ? "The Security log" : "An event log")} was cleared{events.OnComputers}";
            text.Severity = security ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = "Earlier events on this computer are gone, so this report can't show what happened before.";
            text.Fact("By", Actors(events));
            text.Fact("Log", events.Summary(new[] { "LogFileCleared", "Channel" }));
            text.Step(security
                ? "Ask the person named in the evidence why. Clearing the Security log is rarely needed and can hide activity."
                : "Confirm the log was cleared on purpose.");
            text.Step("Check your central log collection for the events that were removed.");
        }).OnEachComputer();

        yield return Problem("log-full", AuditArea, "Microsoft-Windows-Eventlog", new[] { 1104 }, (events, text) => {
            text.Title = $"The Security log was full{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Windows can't record more security events until there is room, so later activity may be missing.";
            text.LikelyCause = "The log is set to keep old events and reached its maximum size.";
            text.Step("Archive the log, then clear it or raise its maximum size.");
            text.Step("Let the log overwrite old events or archive itself when full, and forward its events to a central collector.");
        }).OnEachComputer();

        yield return Change("audit-policy", AuditArea, Security, new[] { 4719 }, (events, text) => {
            text.Title = $"The audit policy was changed{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "Windows may no longer record some activity.";
            text.Fact("By", Actors(events));
            text.Step("Confirm the change was planned, and compare auditpol /get /category:* with your baseline.");
        });

        yield return Change("group-membership", AccountArea, Security, new[] { 4728, 4729, 4732, 4733, 4756, 4757 }, DescribeGroup)
            .GroupBy("GroupName", "TargetUserName");

        yield return Account("account-created", 4720, "created", EventDetectionSeverity.Low, "Confirm each account was requested.");
        yield return Account("account-deleted", 4726, "deleted", EventDetectionSeverity.Medium, "Confirm the deletion. The AD Recycle Bin can restore a deleted account for a limited time.");
        yield return Account("account-disabled", 4725, "disabled", EventDetectionSeverity.Low, "Confirm the change was planned.");
        yield return Account("account-enabled", 4722, "enabled", EventDetectionSeverity.Low, "Confirm the change was planned, especially for accounts that had been disabled for a long time.");
        yield return Account("password-reset", 4724, "given a new password by someone else", EventDetectionSeverity.Low, "Confirm the resets match help desk requests.");
        yield return Account("account-unlocked", 4767, "unlocked", EventDetectionSeverity.Informational, "Check that whatever locked the account has been fixed.");

        yield return Change("scheduled-task", "Scheduled tasks", Security, new[] { 4698 }, (events, text) => {
            text.Title = $"Scheduled task {events.Subject ?? "with no recorded name"} was created{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Low;
            text.Impact = "It can run a program later without anyone signed in.";
            text.Fact("By", Actors(events));
            text.Step("Confirm the task belongs to software or an administrator you expect.");
        }).GroupBy("TaskName");

        yield return Problem("malware", AntivirusArea, Defender, new[] { 1116 }, (events, text) => {
            // Without the detection itself, the action taken is what this issue consists of.
            EventReportRow[] all = events.Rows.Concat(events.RelatedRows).ToArray();
            bool failed = all.Any(static row => row.EventId is 1118 or 1119);
            EventReportRow[] open = Unhandled(all);
            bool handled = !failed && open.Length == 0 && all.Any(static row => row.EventId == 1117);
            text.Title = $"Defender found {events.Subject ?? "malware"}{events.OnComputers}";
            text.Severity = handled ? EventDetectionSeverity.High : EventDetectionSeverity.Critical;
            text.Impact = failed ? "Defender couldn't remove it, so it may still be active."
                : handled ? "Defender acted on it. How it got there is still open."
                : "These events don't show that Defender removed it" + (all.Any(static row => row.EventId == 1117)
                    ? " on " + List(CountComputers(open).Select(static item => ShortName(item.Computer)).ToArray()) + "." : ".");
            text.Fact("File", events.Summary(new[] { "Path" }, maximum: 3));
            text.Fact("User", events.Summary(new[] { "User", "Detection User" }));
            text.Step(handled
                ? "Find out how the file arrived: mail, download or removable drive."
                : "Disconnect the affected computers from the network and run a full scan.");
            text.Step("Check the other computers the same person uses.");
        }).Related(Defender, 1117, 1118, 1119).GroupBy("ThreatName", "Threat Name");

        yield return Problem("defender-off", AntivirusArea, Defender, new[] { 5001, 5010, 5012 }, (events, text) => {
            text.Title = $"Defender protection was turned off{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Malware can run on these computers without being stopped, unless another product protects them.";
            text.Step("Check whether other antivirus software took over. If not, turn protection back on and find out what changed it.");
        });

        yield return Change("defender-settings", AntivirusArea, Defender, new[] { 5007 }, (events, text) => {
            text.Title = $"Defender settings changed {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Low;
            text.Impact = "Most of these come from updates, but a new exclusion weakens protection.";
            text.Fact("Setting", events.Summary(new[] { "New Value", "NewValue", "Configuration" }, static value => Shorten(value, 120), maximum: 3));
            text.Step("Look for new exclusions among the changed settings.");
        });
    }

    internal static void DescribePasswordSpray(EventPasswordSpray spray, EventIssueContext events, EventIssueText text) {
        string[] signedIn = spray.SignedIn.Select(static item => item.Account).ToArray();
        text.Title = $"{spray.Source} failed to sign in to {Number(spray.Accounts.Count)} accounts{events.OnComputers}";
        text.Severity = signedIn.Length > 0 ? EventDetectionSeverity.Critical : EventDetectionSeverity.High;
        text.Impact = signedIn.Length > 0
            ? $"{List(signedIn)} then signed in from the same source, so a password may have been guessed."
            : "Trying a few common passwords on many accounts avoids lockouts. A single weak password is enough to get in.";
        text.LikelyCause = "Password spraying, unless many people share this source: a NAT gateway, proxy, jump host, Exchange or AD FS server.";
        text.Fact("Source", spray.Source);
        text.Fact("From computer", events.Summary(Workstation));
        text.Fact("Accounts", List(spray.Accounts, 20));
        text.Fact("Locked out", spray.LockedOut.Count == 0 ? "None recorded" : List(spray.LockedOut, 20));
        text.Fact("Signed in afterwards", signedIn.Length == 0 ? "None recorded" : List(spray.SignedIn
            .Select(static item => item.Account + " at " + item.Time.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC").ToArray(), 20));
        text.Fact("Reason", events.Summary(static row => (row.EventId is 4768 or 4771
            ? KerberosFailure(Field(row, "Status", "FailureCode", "StatusText"))
            : SignInFailure(row))?.TrimEnd('.')));
        if (signedIn.Length > 0) {
            text.Step($"Ask the owner of {List(signedIn)} about the sign-in. If they don't recognize it, reset the password, end the sessions and check what was done with the account.");
        }
        text.Step($"Find out what {spray.Source} is, and block it if you don't know it.");
        text.Step("If it is a shared address or a server that signs people in for others, find the real source in its own log.");
        text.Step("Check that the accounts don't have common passwords, and require a second factor where they can be reached from the internet.");
    }

    /// <summary>The computer a sign-in came from. Typed failed sign-ins keep it where other records name a person.</summary>
    internal static string? Workstation(EventReportRow row) => Field(row, "WorkstationName", "Workstation")
        ?? (row.Type == nameof(EventType.ADUserLogonFailed) ? Field(row, "Who") : null);

    // Defender gives a detection and what it did about it the same id; without one, the action has to follow on the same computer.
    private static EventReportRow[] Unhandled(EventReportRow[] rows) {
        var acted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var last = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var lastWithoutId = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (EventReportRow action in rows.Where(static row => row.EventId == 1117)) {
            Note(last, action);
            if (Id(action) is { } id) {
                acted.Add(action.SourceComputer + "\0" + id);
            } else {
                Note(lastWithoutId, action);
            }
        }
        return rows.Where(row => row.EventId == 1116 && !(Id(row) is { } id
            ? acted.Contains(row.SourceComputer + "\0" + id) || Follows(lastWithoutId, row)
            : Follows(last, row))).ToArray();

        static string? Id(EventReportRow row) => Field(row, "Detection ID", "DetectionId");

        static void Note(Dictionary<string, DateTime> times, EventReportRow action) {
            DateTime time = EventAggregationEngine.NormalizeDateTimeUtc(action.TimeCreated);
            if (!times.TryGetValue(action.SourceComputer, out DateTime known) || time > known) {
                times[action.SourceComputer] = time;
            }
        }

        static bool Follows(Dictionary<string, DateTime> times, EventReportRow detection) =>
            times.TryGetValue(detection.SourceComputer, out DateTime time) && time >= EventAggregationEngine.NormalizeDateTimeUtc(detection.TimeCreated);
    }

    private static EventDetectionSeverity FailureSeverity(int count) => count >= 50 ? EventDetectionSeverity.High
        : count >= 10 ? EventDetectionSeverity.Medium
        : EventDetectionSeverity.Low;

    private static EventIssueDefinition Account(string id, int eventId, string verb, EventDetectionSeverity severity, string step) =>
        Change(id, AccountArea, Security, new[] { eventId }, (events, text) => {
            string[] accounts = events.Values("UserAffected", "TargetUserName").Select(static item => item.Key).ToArray();
            text.Title = accounts.Length switch {
                0 => $"{Plural(events.Count, "account")} {(events.Count == 1 ? "was" : "were")} {verb}",
                1 => $"{accounts[0]} was {verb}",
                _ => $"{Number(accounts.Length)} accounts were {verb}"
            };
            text.Severity = severity;
            text.Fact("Accounts", accounts.Length < 2 ? null : List(accounts, 8));
            text.Fact("By", Actors(events));
            text.Step(step);
        });

    private static void DescribeGroup(EventIssueContext events, EventIssueText text) {
        string group = events.Subject ?? "a group";
        EventIssueContext additions = events.Only(4728, 4732, 4756);
        EventIssueContext removals = events.Only(4729, 4733, 4757);
        bool privileged = events.Rows.Any(row => IsPrivilegedGroup(Field(row, "TargetSid"), group));
        text.Title = removals.Count == 0 ? $"{Plural(additions.Count, "member")} added to {group}"
            : additions.Count == 0 ? $"{Plural(removals.Count, "member")} removed from {group}"
            : $"{group}: {Plural(additions.Count, "member")} added, {Number(removals.Count)} removed";
        text.Severity = !privileged ? EventDetectionSeverity.Low : additions.Count > 0 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
        text.Impact = privileged ? "Members of this group have administrative rights." : "Members get whatever access the group has been given.";
        text.Fact("Added", Members(additions));
        text.Fact("Removed", Members(removals));
        text.Fact("By", Actors(events));
        text.Step(privileged && additions.Count > 0
            ? "Confirm the new membership was approved, and remove it if it wasn't."
            : "Confirm the change was planned.");
    }

    private static string? Members(EventIssueContext events) {
        string[] members = events.Rows.Select(static row => Field(row, "MemberName", "MemberSid")).OfType<string>()
            .Select(LeafName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return members.Length == 0 ? null : List(members, 8);
    }

    // The well-known SID is exact in every language; the name is all a projected record keeps.
    internal static bool IsPrivilegedGroup(string? sid, string name) {
        if (sid != null && sid.StartsWith("S-1-5-", StringComparison.OrdinalIgnoreCase)) {
            string relative = sid.Substring(sid.LastIndexOf('-') + 1);
            return sid.StartsWith("S-1-5-32-", StringComparison.OrdinalIgnoreCase)
                ? relative is "544" or "548" or "549" or "550" or "551"
                : sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) && relative is "512" or "518" or "519" or "526" or "527";
        }
        return FileName(name).ToLowerInvariant() is "domain admins" or "enterprise admins" or "schema admins" or "administrators"
            or "account operators" or "server operators" or "backup operators" or "print operators" or "key admins" or "enterprise key admins";
    }

    /// <summary>Why a sign-in was refused, from the most specific code the event carries.</summary>
    internal static string? SignInFailure(EventReportRow row) => SignInReason
        .Select(field => SignInFailure(Field(row, field))).FirstOrDefault(static reason => reason != null);

    internal static string? SignInFailure(string? status) => NormalizeHex(status) switch {
        "c0000064" or "statusnosuchuser" => "The account name doesn't exist.",
        "c000006a" or "statuswrongpassword" => "The password was wrong.",
        "c000006d" or "statuslogonfailure" or "%%2313" => "The account name or password was wrong.",
        "c000006e" or "statusaccountrestriction" => "An account restriction blocked the sign-in.",
        "c000006f" or "statusinvalidlogonhours" => "The account isn't allowed to sign in at this time.",
        "c0000070" or "statusinvalidworkstation" => "The account isn't allowed to sign in to this computer.",
        "c0000071" or "statuspasswordexpired" => "The password has expired.",
        "c0000072" or "statusaccountdisabled" => "The account is disabled.",
        "c0000133" or "statustimedifferenceatdomaincontroller" => "The clocks are too far apart.",
        "c000015b" or "statuslogontypenotgranted" => "The account doesn't have the right to sign in this way on this computer.",
        "c0000193" or "statusaccountexpired" => "The account has expired.",
        "c0000224" or "statuspasswordmustchange" => "The password has to be changed first.",
        "c0000234" or "statusaccountlockedout" => "The account is locked out.",
        _ => null
    };

    /// <summary>Whether a status code says the request succeeded; null when there is no code.</summary>
    internal static bool? IsSuccess(string? status) => NormalizeHex(status) is { } code ? code.Trim('0').Length == 0 : null;

    internal static string? KerberosFailure(string? status) => NormalizeHex(status)?.TrimStart('0') switch {
        "6" or "kdcerrcprincipalunknown" => "The account doesn't exist.",
        "7" => "No account offers this service.",
        "c" => "A policy or logon restriction blocked the request.",
        "e" => "The account and the domain controller have no encryption type in common.",
        "12" or "kdcerrclientrevoked" => "The account is disabled, expired or locked out.",
        "17" or "kdcerrkeyexpired" => "The password has expired.",
        "18" or "kdcerrpreauthfailed" => "The password was wrong.",
        "25" => "The clocks are too far apart.",
        _ => null
    };
}
