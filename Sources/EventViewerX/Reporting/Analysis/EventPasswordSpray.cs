using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

/// <summary>One source that failed to sign in to many accounts in a short time, with what happened to those accounts.</summary>
internal sealed class EventPasswordSpray {
    private static readonly Func<IReadOnlyDictionary<string, object?>, bool> IsGuessedPassword =
        EventPredicateEvaluator.CompileFields(EventSignInSource.CreateGuessedPasswordPredicate());

    private EventPasswordSpray(string source, Attempt[] attempts, Attempt[] lockouts, Attempt[] signIns, EventAccountNames names) {
        Source = source;
        Failures = attempts.Select(static attempt => attempt.Row).ToArray();
        FollowUps = lockouts.Concat(signIns).Select(static attempt => attempt.Row).ToArray();
        Accounts = Labels(attempts);
        LockedOut = Labels(lockouts);
        SignedIn = signIns.Select(attempt => (names.Label(attempt.Row), attempt.Time)).ToArray();

        string[] Labels(Attempt[] items) => items.GroupBy(static item => item.Account, StringComparer.OrdinalIgnoreCase)
            .Select(group => names.Label(group.First().Row)).OrderBy(static name => name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal string Source { get; }
    internal IReadOnlyList<EventReportRow> Failures { get; }
    /// <summary>The lockouts of these accounts, and the first sign-in of each that then came from the source.</summary>
    internal IReadOnlyList<EventReportRow> FollowUps { get; }
    internal IReadOnlyList<string> Accounts { get; }
    internal IReadOnlyList<string> LockedOut { get; }
    internal IReadOnlyList<(string Account, DateTime Time)> SignedIn { get; }

    /// <summary>Uses the number of accounts and the time of the built-in detection rule, so that both agree.</summary>
    internal static EventPasswordSpray[] Find(IReadOnlyList<EventReportRow> rows, EventAccountNames names) {
        Attempt[] security = rows.Where(static row => row.EventId is 4624 or 4625 or 4740 or 4768 or 4771 or 4776
                && row.Provider.Equals(EventIssueCatalog.Security, StringComparison.OrdinalIgnoreCase))
            .Select(row => new Attempt(row, names.Key(row))).OrderBy(static attempt => attempt.Time).ToArray();
        ILookup<string, Attempt> lockouts = security.Where(static attempt => attempt.Row.EventId == 4740)
            .ToLookup(static attempt => attempt.Account, StringComparer.OrdinalIgnoreCase);
        ILookup<string, Attempt> signIns = security.Where(static attempt => IsAccepted(attempt.Row) && Source(attempt.Row) != null)
            .ToLookup(static attempt => Source(attempt.Row)!, StringComparer.OrdinalIgnoreCase);
        return security.Where(attempt => attempt.Row.EventId is 4625 or 4768 or 4771 && IsUser(names.Label(attempt.Row))
                && Source(attempt.Row) != null && IsGuessedPassword(attempt.Row.Values))
            .GroupBy(static attempt => Source(attempt.Row)!, StringComparer.OrdinalIgnoreCase)
            .Select(group => Create(group.Key, group.ToArray(), lockouts, signIns[group.Key], names))
            .OfType<EventPasswordSpray>().ToArray();

        static string? Source(EventReportRow row) => EventSignInSource.Resolve(Address(row), EventIssueCatalog.Workstation(row));

        // Like in the detection rule, "-" means that there was no address, so another field doesn't replace it.
        static string? Address(EventReportRow row) => row.Values.TryGetValue("IpAddress", out object? value) && value?.ToString()?.Trim() == "-"
            ? null : Field(row, "IpAddress", "ClientAddress", "SourceNetworkAddress");

        static bool IsAccepted(EventReportRow row) => row.EventId == 4624
            || row.EventId is 4768 or 4776 && EventIssueCatalog.IsSuccess(Field(row, "StatusText", "Status")) == true;

        static bool IsUser(string account) => account != "Not recorded" && !account.EndsWith("$", StringComparison.Ordinal);
    }

    private static EventPasswordSpray? Create(string source, Attempt[] attempts, ILookup<string, Attempt> lockouts, IEnumerable<Attempt> signIns, EventAccountNames names) {
        (int First, int Last)[] bursts = FindBursts(attempts);
        if (bursts.Length == 0) {
            return null;
        }
        Attempt[][] stretches = bursts.Select(burst => attempts.Skip(burst.First).Take(burst.Last - burst.First + 1).ToArray()).ToArray();
        Attempt[] spray = stretches.SelectMany(static stretch => stretch).ToArray();
        Dictionary<string, DateTime> firstFailure = FirstFailures(spray);
        // A lockout belongs to the stretch in which its account failed. Another domain controller can record it a little later.
        Attempt[] locked = stretches.SelectMany(stretch => FirstFailures(stretch).SelectMany(account => lockouts[account.Key]
            .Where(lockout => lockout.Time >= account.Value
                && lockout.Time <= stretch[stretch.Length - 1].Time + EventDetectionCatalog.PasswordSprayWindow))).Distinct().ToArray();
        Attempt[] accepted = signIns.Where(signIn => firstFailure.TryGetValue(signIn.Account, out DateTime failed) && signIn.Time >= failed)
            .GroupBy(static signIn => signIn.Account, StringComparer.OrdinalIgnoreCase).Select(static group => group.First()).ToArray();
        return new EventPasswordSpray(source, spray, locked, accepted, names);

        static Dictionary<string, DateTime> FirstFailures(Attempt[] items) => items
            .GroupBy(static attempt => attempt.Account, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.First().Time, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The stretches in which every window of attempts holds enough accounts. Overlapping windows are one stretch.</summary>
    private static (int First, int Last)[] FindBursts(Attempt[] attempts) {
        var bursts = new List<(int First, int Last)>();
        var accounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int first = 0;
        for (int last = 0; last < attempts.Length; last++) {
            accounts.TryGetValue(attempts[last].Account, out int count);
            accounts[attempts[last].Account] = count + 1;
            while (attempts[last].Time - attempts[first].Time > EventDetectionCatalog.PasswordSprayWindow) {
                string expired = attempts[first++].Account;
                if (--accounts[expired] == 0) {
                    accounts.Remove(expired);
                }
            }
            if (accounts.Count < EventDetectionCatalog.PasswordSprayAccounts) {
                continue;
            }
            if (bursts.Count > 0 && first <= bursts[bursts.Count - 1].Last) {
                bursts[bursts.Count - 1] = (bursts[bursts.Count - 1].First, last);
            } else {
                bursts.Add((first, last));
            }
        }
        return bursts.ToArray();
    }

    private sealed class Attempt {
        internal Attempt(EventReportRow row, string account) {
            Row = row;
            Account = account;
            Time = EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated);
        }

        internal EventReportRow Row { get; }
        internal string Account { get; }
        internal DateTime Time { get; }
    }
}
