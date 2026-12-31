using System.Globalization;
using System.Text.RegularExpressions;
using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

internal static partial class EventActivityBuilder {
    // A restart that took longer than this is two separate events: a shutdown, and a later start.
    private static readonly TimeSpan LongestRestart = TimeSpan.FromDays(3);
    // Installing updates can hold the last shutdown record back.
    private static readonly TimeSpan LongestShutdown = TimeSpan.FromHours(1);
    private static readonly TimeSpan RequestToShutdown = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan StartToCrashRecord = TimeSpan.FromMinutes(10);
    private const string NoResult = "Result not recorded";

    internal static EventReportSignIn[] BuildSignIns(IReadOnlyList<EventReportRow> rows, EventAccountNames accounts) {
        var found = new List<(string Account, string Origin, string Method, bool? Succeeded, string Result, string? Weakness, EventReportRow Row)>();
        foreach (EventReportRow row in rows) {
            bool security = row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase);
            bool ldap = EventIssueCatalog.IsUnprotectedLdap(row);
            if (!security && !ldap) {
                continue;
            }
            string origin = Address(Field(row, "IpAddress", "RemoteIp", "ClientAddress", "CallingStationID", "ClientFriendlyName")
                ?? EventIssueCatalog.Workstation(row) ?? (ldap ? EventIssueCatalog.LdapClient(row) : null));
            (string Method, bool? Succeeded, string Result, string? Weakness)? signIn = row.EventId switch {
                4624 => (SignInMethod(row), true, "Accepted",
                    // An anonymous connection proves no password, so the version means nothing.
                    Field(row, "LmPackageName")?.IndexOf("V1", StringComparison.OrdinalIgnoreCase) >= 0
                        && Field(row, "TargetUserSid", "SecurityId") != "S-1-5-7" ? "NTLM version 1" : null),
                4625 => (SignInMethod(row), false, Sentence(EventIssueCatalog.SignInFailure(row)), null),
                4771 => ("Kerberos", false, Sentence(EventIssueCatalog.KerberosFailure(Field(row, "Status", "FailureCode"))), null),
                4768 => KerberosResult(row),
                4776 => EventIssueCatalog.IsSuccess(Field(row, "Status")) switch {
                    true => ("NTLM", true, "Accepted", null),
                    false => ("NTLM", false, Sentence(EventIssueCatalog.SignInFailure(Field(row, "Status"))), null),
                    _ => ("NTLM", null, NoResult, null)
                },
                6272 => ("Network access", true, "Access granted", null),
                6273 => ("Network access", false, Field(row, "Reason") ?? "Access denied", null),
                2889 when ldap => ("LDAP", true, "Accepted", "LDAP without signing or encryption"),
                _ => null
            };
            if (signIn is { } result) {
                found.Add((accounts.Label(row), origin, result.Method, result.Succeeded, result.Result, result.Weakness, row));
            }
        }
        return found.GroupBy(static item => string.Join("\0", item.Account, item.Origin, item.Method, item.Result, item.Weakness), StringComparer.OrdinalIgnoreCase)
            .Select(static group => new EventReportSignIn(group.First().Account, group.First().Origin, group.First().Method, group.First().Succeeded,
                group.First().Result, group.First().Weakness, group.Select(static item => item.Row).ToArray()))
            .OrderByDescending(static item => item.Refused).ThenByDescending(static item => item.Weakness != null)
            .ThenByDescending(static item => item.Count).ThenBy(static item => item.Account, StringComparer.OrdinalIgnoreCase).ToArray();

        static string Sentence(string? reason) => reason?.TrimEnd('.') ?? "Reason not recorded";
    }

    private static (string Method, bool? Succeeded, string Result, string? Weakness) KerberosResult(EventReportRow row) {
        (bool? succeeded, string result) = KerberosOutcome(row, "Accepted");
        return ("Kerberos", succeeded, result, succeeded == true && WeakEncryption(row) is { } weak ? "Kerberos with " + weak : null);
    }

    // An event without a status doesn't say how the request ended.
    private static (bool? Succeeded, string Result) KerberosOutcome(EventReportRow row, string success) {
        string? status = Field(row, "StatusText", "Status");
        return EventIssueCatalog.IsSuccess(status) switch {
            true => (true, success),
            false => (false, EventIssueCatalog.KerberosFailure(status)?.TrimEnd('.') ?? status!),
            _ => (null, NoResult)
        };
    }

    /// <summary>"RC4" or "DES" when the ticket relies on one of them, otherwise null.</summary>
    private static string? WeakEncryption(EventReportRow row) {
        string encryption = Field(row, "EncryptionTypeText", "TicketEncryptionType", "EncryptionType")?.ToUpperInvariant() ?? string.Empty;
        return encryption.Contains("RC4") || encryption is "0X17" or "0X18" ? "RC4"
            : encryption.Contains("DES_") || encryption is "0X1" or "0X3" ? "DES"
            : null;
    }

    /// <summary>Who asked for access to which service, with repeated requests counted together.</summary>
    internal static EventReportServiceTicket[] BuildServiceTickets(IReadOnlyList<EventReportRow> rows, EventAccountNames accounts) => rows
        .Where(static row => row.EventId == 4769 && row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase))
        .Select(row => {
            (bool? succeeded, string result) = KerberosOutcome(row, "Issued");
            return (Account: accounts.Label(row),
                Service: Name(Field(row, "ServiceName")) ?? "Not recorded",
                Origin: Address(Field(row, "IpAddress")),
                Succeeded: succeeded,
                Result: result,
                Weakness: succeeded == true ? WeakEncryption(row) : null,
                Row: row);
        })
        .GroupBy(static item => string.Join("\0", item.Account, item.Service, item.Origin, item.Result, item.Weakness), StringComparer.OrdinalIgnoreCase)
        .Select(static group => new EventReportServiceTicket(group.First().Account, group.First().Service, group.First().Origin, group.First().Succeeded,
            group.First().Result, group.First().Weakness, group.Select(static item => item.Row).ToArray()))
        .OrderByDescending(static item => item.Weakness != null).ThenByDescending(static item => item.Refused)
        .ThenByDescending(static item => item.Count).ThenBy(static item => item.Account, StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>Who listed the members of which group, or the groups of which user.</summary>
    internal static EventReportGroupLookup[] BuildGroupLookups(IReadOnlyList<EventReportRow> rows) => rows
        .Where(static row => row.EventId is 4798 or 4799 && row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase))
        .Select(static row => (Actor: EventIssueCatalog.Actor(row) ?? "Not recorded", Target: Name(Field(row, "GroupName", "UserAffected", "TargetUserName")) ?? "Not recorded",
            IsGroup: row.EventId == 4799, Row: row))
        .GroupBy(static item => string.Join("\0", item.Actor, item.Target, item.IsGroup), StringComparer.OrdinalIgnoreCase)
        .Select(static group => new EventReportGroupLookup(group.First().Actor, group.First().Target, group.First().IsGroup,
            group.First().IsGroup && group.Any(static item => EventIssueCatalog.IsPrivilegedGroup(Field(item.Row, EventIssueCatalog.GroupSid), item.Target)),
            group.Select(static item => item.Row).ToArray()))
        .OrderByDescending(static item => item.Count).ThenBy(static item => item.Actor, StringComparer.OrdinalIgnoreCase)
        .ThenBy(static item => item.Target, StringComparer.OrdinalIgnoreCase).ToArray();

    private static string Address(string? address) => address == null ? "Not recorded"
        : CanonicalAddress(address);

    internal static string CanonicalAddress(string address) => EventAddress.Normalize(address);

    private static string SignInMethod(EventReportRow row) => Field(row, "LogonType")?.ToLowerInvariant() switch {
        "0" or "system" => "System start",
        "2" or "interactive" => "At the computer",
        "3" or "network" => "Over the network",
        "4" or "batch" => "Scheduled task",
        "5" or "service" => "Service",
        "7" or "unlock" => "Unlock",
        "8" or "networkcleartext" => "Network, readable password",
        "9" or "newcredentials" => "Other credentials",
        "10" or "remoteinteractive" => "Remote Desktop",
        "11" or "cachedinteractive" => "Cached password",
        "12" or "cachedremoteinteractive" => "Remote Desktop, cached password",
        "13" or "cachedunlock" => "Unlock, cached password",
        _ => "Sign-in"
    };

    internal static EventReportLockout[] BuildLockouts(IReadOnlyList<EventReportRow> rows, EventAccountNames accounts) {
        EventReportRow[] security = rows.Where(static row => row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase))
            .OrderBy(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated)).ToArray();
        ILookup<string, EventReportRow> related = security.Where(static row => row.EventId is 4625 or 4771 or 4767 or 4776)
            .ToLookup(accounts.Key, StringComparer.OrdinalIgnoreCase);
        return security.Where(static row => row.EventId == 4740)
            .GroupBy(accounts.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => {
                IReadOnlyList<EventReportRow>[] lockouts = SameLockouts(group);
                EventReportRow[] failures = related[group.Key].Where(static row => row.EventId != 4767
                    && (row.EventId != 4776 || EventIssueCatalog.IsSuccess(Field(row, "Status")) == false)).ToArray();
                string[] sources = lockouts.Select(static copies => Field(copies[0], EventIssueCatalog.LockoutSource))
                    .Concat(failures.Select(static row => EventIssueCatalog.Workstation(row) ?? Field(row, "IpAddress", "ClientAddress")))
                    .OfType<string>().Select(static source => source.TrimStart('\\'))
                    .GroupBy(static source => source, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(static source => source.Count()).Select(static source => source.Key).ToArray();
                return new EventReportLockout(accounts.Label(lockouts[0][0]), lockouts, failures, related[group.Key].Where(static row => row.EventId == 4767).ToArray(), sources);
            })
            .OrderByDescending(static lockout => lockout.Lockouts.Count).ThenByDescending(static lockout => lockout.LastLockoutUtc).ToArray();
    }

    /// <summary>Within this time, records of one account from the same source on different computers are one lockout.</summary>
    private static readonly TimeSpan LockoutCopies = TimeSpan.FromSeconds(5);

    /// <summary>Groups the copies of each lockout: the domain controller that handled it and the PDC emulator both record it.</summary>
    internal static IReadOnlyList<EventReportRow>[] SameLockouts(IEnumerable<EventReportRow> records) {
        var lockouts = new List<List<EventReportRow>>();
        foreach (EventReportRow row in records) {
            DateTime time = EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated);
            string? source = Field(row, EventIssueCatalog.LockoutSource)?.TrimStart('\\');
            List<EventReportRow>? same = lockouts.LastOrDefault(copies => time - EventAggregationEngine.NormalizeDateTimeUtc(copies[0].TimeCreated) <= LockoutCopies
                && !copies.Any(copy => copy.SourceComputer.Equals(row.SourceComputer, StringComparison.OrdinalIgnoreCase))
                && copies.Select(static copy => Field(copy, EventIssueCatalog.LockoutSource)?.TrimStart('\\')).All(other =>
                    other == null || source == null || other.Equals(source, StringComparison.OrdinalIgnoreCase)));
            if (same != null) {
                same.Add(row);
            } else {
                lockouts.Add(new List<EventReportRow> { row });
            }
        }
        return lockouts.Select(static copies => (IReadOnlyList<EventReportRow>)copies).ToArray();
    }

    /// <summary>Pairs each shutdown or crash with the start that followed on the same computer.</summary>
    internal static EventReportRestart[] BuildRestarts(IReadOnlyList<EventReportRow> rows) {
        var restarts = new List<EventReportRestart>();
        foreach (IGrouping<string, (EventReportRow Row, PowerEvent Kind, DateTime Time)> computer in rows
                     .Select(static row => (Row: row, Kind: PowerKind(row), Time: EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated)))
                     .Where(static item => item.Kind != PowerEvent.None)
                     .GroupBy(static item => item.Row.SourceComputer, StringComparer.OrdinalIgnoreCase)) {
            var pending = new PendingRestart();
            foreach ((EventReportRow row, PowerEvent kind, DateTime time) in computer.OrderBy(static item => item.Time)
                         .ThenBy(static item => item.Kind)) {
                // Windows notes a crash only after it starts again, so the record belongs to the start before it.
                bool running = pending.UpUtc.HasValue || pending.Crashed;
                // It notes each crash once per kind of record, shortly after one another, so anything else is another crash.
                // The same goes for the records of a start and of a shutdown.
                bool repeated = kind >= PowerEvent.Stopped && pending.Rows.Any(earlier => earlier.EventId == row.EventId
                    && earlier.Provider.Equals(row.Provider, StringComparison.OrdinalIgnoreCase) && EventAggregationEngine.NormalizeDateTimeUtc(earlier.TimeCreated) < time);
                if (repeated || running && kind < PowerEvent.Started || time - pending.UpUtc > StartToCrashRecord || time - pending.CrashNotedUtc > StartToCrashRecord
                    || !running && time - pending.DownUtc > (kind < PowerEvent.Started ? LongestShutdown : LongestRestart)) {
                    Finish(computer.Key, pending);
                    pending = new PendingRestart();
                }
                pending.Rows.Add(row);
                switch (kind) {
                    case PowerEvent.Requested:
                        pending.RequestedUtc = time;
                        pending.Actor = Field(row, "Who", "param7", "User");
                        pending.RequestReason = Field(row, "param3", "Reason");
                        break;
                    case PowerEvent.Stopped:
                        pending.DownUtc ??= time;
                        break;
                    case PowerEvent.Started:
                        pending.UpUtc ??= time;
                        break;
                    default:
                        pending.Crashed = true;
                        pending.CrashNotedUtc ??= time;
                        pending.DownUtc = LastAlive(row) is { } alive && alive < (pending.UpUtc ?? time) ? alive : pending.DownUtc;
                        if (kind == PowerEvent.StopError) {
                            pending.Reason = "Windows stopped with error " + (BugCheckCode(row) ?? "not recorded");
                        }
                        break;
                }
            }
            Finish(computer.Key, pending);
        }
        return restarts.OrderByDescending(static restart => restart.UpUtc ?? restart.DownUtc).ToArray();

        void Finish(string computer, PendingRestart item) {
            if (!item.DownUtc.HasValue && !item.UpUtc.HasValue && !item.Crashed) {
                return;
            }
            item.UpUtc ??= item.CrashNotedUtc;
            // Without a record of the shutdown, the next start has to follow soon.
            bool requested = item.RequestedUtc.HasValue && (item.DownUtc.HasValue
                ? item.DownUtc - item.RequestedUtc <= RequestToShutdown
                : !(item.UpUtc - item.RequestedUtc > LongestShutdown));
            restarts.Add(new EventReportRestart(computer, item.DownUtc, item.UpUtc, !item.Crashed,
                requested ? item.Actor : null, item.Reason ?? (requested ? item.RequestReason : null) ?? (item.Crashed ? "Windows stopped without shutting down" : null), item.Rows.ToArray()));
        }
    }

    // The order is the order Windows writes them in when several share a second.
    private enum PowerEvent { None, Requested, Stopped, Started, Crashed, StopError }

    private sealed class PendingRestart {
        internal DateTime? RequestedUtc { get; set; }
        internal DateTime? DownUtc { get; set; }
        internal DateTime? UpUtc { get; set; }
        internal bool Crashed { get; set; }
        internal DateTime? CrashNotedUtc { get; set; }
        internal string? Actor { get; set; }
        internal string? Reason { get; set; }
        internal string? RequestReason { get; set; }
        internal List<EventReportRow> Rows { get; } = new();
    }

    // The Event Log service writes as "EventLog" or as "Microsoft-Windows-Eventlog".
    private static PowerEvent PowerKind(EventReportRow row) => (row.Provider.ToLowerInvariant(), row.EventId) switch {
        ("user32", 1074) => PowerEvent.Requested,
        ("microsoft-windows-kernel-general", 13) or ("eventlog" or "microsoft-windows-eventlog", 6006) => PowerEvent.Stopped,
        ("microsoft-windows-kernel-general", 12) or ("eventlog" or "microsoft-windows-eventlog", 6005) => PowerEvent.Started,
        ("microsoft-windows-kernel-power", 41) or ("eventlog" or "microsoft-windows-eventlog", 6008) => PowerEvent.Crashed,
        ("microsoft-windows-wer-systemerrorreporting", 1001) or ("bugcheck", 1001) => PowerEvent.StopError,
        _ => PowerEvent.None
    };

    // Event 6008 keeps the last time Windows noted it was running, in the computer's own language and time zone,
    // so only the unambiguous form a typed record carries is used.
    private static DateTime? LastAlive(EventReportRow row) =>
        row.EventId == 6008 && DateTimeOffset.TryParseExact(Field(row, "ActionTimestampIso"), "o", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset alive)
            ? alive.UtcDateTime
            : null;

    private static string? BugCheckCode(EventReportRow row) {
        Match match = Regex.Match(Field(row, "BugcheckCode", "param1", "ActionDetails") ?? string.Empty, "0x[0-9a-fA-F]+");
        return match.Success ? match.Value : null;
    }
}
