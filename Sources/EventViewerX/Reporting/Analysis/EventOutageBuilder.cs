using EventViewerX.Rules;
using EventViewerX.Rules.ActiveDirectory;
using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

/// <summary>Joins replication events into outages: when each one began, what it was about and whether it ended.</summary>
internal static class EventOutageBuilder {
    // Active Directory repeats a problem at least once a day and never says that it is over.
    private static readonly TimeSpan DirectorySilence = TimeSpan.FromHours(36);
    // Partners notice a restart before the last shutdown record is written, and services take a while to start.
    private static readonly TimeSpan BeforeRestart = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AfterRestart = TimeSpan.FromMinutes(15);
    // A corrected clock moves by hours at most, and the record numbers stay close. Numbers that start again belong to a new log.
    private static readonly TimeSpan ClockCorrection = TimeSpan.FromDays(1);

    internal static EventReportOutage[] Build(IReadOnlyList<EventReportRow> rows, IReadOnlyList<EventReportRestart> restarts, DateTime? periodEndUtc) {
        var outages = new List<EventReportOutage>();
        var known = new RestartIndex(restarts);
        foreach (IGrouping<string, EventReportRow> computer in rows.Where(static row => IsFileReplication(row) || IsDirectoryReplication(row))
                     .GroupBy(static row => row.SourceComputer, StringComparer.OrdinalIgnoreCase)) {
            var open = new Dictionary<string, Pending>(StringComparer.OrdinalIgnoreCase);
            // Events can share a time, and a report can have the newest first.
            foreach (EventReportRow row in computer.OrderBy(Time).ThenBy(static row => row.RecordId)) {
                Read(row, open, item => outages.Add(Finish(computer.Key, item, known, periodEndUtc)));
            }
            outages.AddRange(open.Values.Select(item => Finish(computer.Key, item, known, periodEndUtc)));
        }
        return outages.OrderByDescending(static outage => outage.State == EventReportOutageState.NotRecovered)
            .ThenByDescending(static outage => outage.StartedUtc).ToArray();
    }

    private static void Read(EventReportRow row, Dictionary<string, Pending> open, Action<Pending> finish) {
        bool directory = IsDirectoryReplication(row);
        string? state = directory ? null : SysvolReplicationState.StateOf(row.EventId);
        if (!directory && string.IsNullOrEmpty(state)) {
            return;
        }
        string? partner = directory ? DirectoryPartner(row) : Field(row, "Partner") ?? FileField(row, SysvolReplicationState.PartnerField(row.EventId));
        // Some Windows versions leave the partner out and write a flag in its place.
        partner = partner is "0" or "1" ? null : partner;
        string subject = directory ? "Active Directory" : FileSubject(row);
        // Partners fail one by one, a volume or folder as a whole.
        string key = directory ? "AD\0" + row.EventId + "\0" + partner
            : state is "PartnerUnavailable" or "PartnerReady" ? "Partner\0" + FileGroup(row) + "\0" + partner
            : Field(row, "Volume", "Folder") ?? FileField(row, "NoNameA" + (SysvolReplicationState.FolderField(row.EventId) ?? 1)) ?? subject;
        open.TryGetValue(key, out Pending? pending);
        EventReportRow? last = pending?.Rows[pending.Rows.Count - 1];
        if (last != null && row.RecordId == last.RecordId && row.EventId == last.EventId && row.TimeCreated == last.TimeCreated && row.RecordId.HasValue) {
            // The same event, read twice, for example from the computer and from a collector.
            pending!.Rows.Add(row);
            return;
        }
        if (state is "PartnerReady" or "Recovered" or "Ready") {
            // With a clock set back, an earlier recovery can have the later time. The record number tells.
            if (pending != null && !(row.RecordId < last!.RecordId && last.RecordId <= row.RecordId * 2 && Time(row) - Time(last) < ClockCorrection)) {
                pending.EndedUtc = Time(row);
                pending.Ended = true;
                open.Remove(key);
                finish(pending);
            }
            return;
        }
        // Only a working connection can be closed, so it had recovered from the problem before.
        bool recovered = row.EventId == 5014 && pending != null;
        if (recovered || directory && pending != null && Time(row) - Time(pending.Rows[pending.Rows.Count - 1]) > DirectorySilence) {
            pending!.Ended = recovered;
            finish(pending);
            pending = null;
        }
        if (pending == null) {
            open[key] = pending = new Pending(subject, partner, directory);
        }
        pending.Rows.Add(row);
    }

    private static EventReportOutage Finish(string computer, Pending item, RestartIndex known, DateTime? periodEndUtc) {
        RestartTimes own = known.Of(computer);
        DateTime started = Time(item.Rows[0]);
        DateTime last = Time(item.Rows[item.Rows.Count - 1]);
        bool silent = item.IsDirectory
            ? periodEndUtc - last > DirectorySilence
            // The service reports a partner again after it starts, so silence after a restart is a good sign but no proof.
            : own.LastUpUtc > last;
        EventReportOutageState state = item.Ended ? EventReportOutageState.Recovered
            : silent ? EventReportOutageState.NotReportedSince : EventReportOutageState.NotRecovered;
        EventReportRestart? cause = own.Around(started)
            .Concat(item.Partner == null ? Array.Empty<EventReportRestart>() : known.Of(item.Partner).Around(started))
            .OrderBy(restart => ((restart.DownUtc ?? restart.UpUtc)!.Value - started).Duration()).FirstOrDefault();
        // The first error says why it began. Later ones often only say that the partner still can't be reached.
        string? reason = item.Rows.Select(Reason).FirstOrDefault(static text => text != null);
        return new EventReportOutage(computer, item.Subject, Problem(item.Rows[0]), item.Partner, started, last, item.EndedUtc, state, reason, cause, item.Rows.ToArray());
    }

    private static string Problem(EventReportRow row) => row.EventId switch {
        1311 => "No route to every domain controller",
        1388 or 1988 => "A deleted object is still on a partner",
        1864 => "Partners haven't replicated for too long",
        1925 => "The link to a partner failed",
        2042 => "A partner was away for longer than the tombstone lifetime",
        2087 or 2088 => "The partner's name wasn't found in DNS",
        2095 => "A domain controller was restored from an old copy",
        2104 => "Stopped after a database error",
        2212 => "Repairing its database after an unclean shutdown",
        2213 => "Stopped after an unclean shutdown, waits to be resumed",
        4004 => "Stopped for this folder",
        4012 => "Stopped, away from its partners for too long",
        4612 or 4614 => "Waiting for the first replication",
        _ => "Connection to the partner lost"
    };

    private static string? Reason(EventReportRow row) {
        string? code = Field(row, "ErrorCode") ?? (IsFileReplication(row)
            ? FileField(row, SysvolReplicationState.ErrorField(row.EventId))
            : row.EventId switch { 1925 => Field(row, "NoNameA5"), 2087 or 2088 => Field(row, "NoNameA2"), _ => null });
        return RuleHelpers.ParseCode(code) switch {
            null or 0 => null,
            5 => "Access was denied",
            1256 or 1722 => "The partner couldn't be reached",
            1726 => "The connection broke",
            1753 => "The partner's replication service wasn't running",
            1908 => "No domain controller could be found",
            8453 => "Replication wasn't allowed",
            8524 or 11001 or 11004 => "The partner's name wasn't found in DNS",
            8606 or 8614 => "The partner was away for too long",
            9033 => "The service was shutting down",
            9036 => "Paused for a backup",
            0x80090322 => "The partner's computer password doesn't match",
            _ => Field(row, "Error") ?? "Error " + code
        };
    }

    private static string? FileGroup(EventReportRow row) =>
        Field(row, "ReplicationGroup", "ReplicationGroupName") ?? FileField(row, SysvolReplicationState.GroupField(row.EventId));

    private static string FileSubject(EventReportRow row) {
        string? group = FileGroup(row);
        return group == null ? "DFS Replication"
            : group.Equals("Domain System Volume", StringComparison.OrdinalIgnoreCase) ? "SYSVOL"
            : group;
    }

    private static string? DirectoryPartner(EventReportRow row) {
        string? partner = Field(row, "Partner") ?? (ADReplicationProblem.PartnerField(row.EventId) is { } field ? Field(row, field) : null);
        return partner == null ? null : ADReplicationProblem.ServerName(partner) is { Length: > 0 } name ? name : partner;
    }

    // Partners are named with or without the domain. Two full names have to agree completely.
    private static bool IsSameComputer(string left, string right) => left.IndexOf('.') > 0 && right.IndexOf('.') > 0
        ? left.Equals(right, StringComparison.OrdinalIgnoreCase)
        : ShortName(left).Equals(ShortName(right), StringComparison.OrdinalIgnoreCase);

    private static string? FileField(EventReportRow row, int? position) => position is { } index ? FileField(row, "NoNameA" + index) : null;
    private static string? FileField(EventReportRow row, string field) => Field(row, field);

    internal static bool IsFileReplication(EventReportRow row) => row.Provider.Equals("DFSR", StringComparison.OrdinalIgnoreCase);

    private static bool IsDirectoryReplication(EventReportRow row) => row.EventId is 1311 or 1388 or 1864 or 1925 or 1988 or 2042 or 2087 or 2088 or 2095
        && (row.Provider.Equals("Microsoft-Windows-ActiveDirectory_DomainService", StringComparison.OrdinalIgnoreCase)
            || row.Provider.Equals("NTDS Replication", StringComparison.OrdinalIgnoreCase) || row.Provider.Equals("NTDS KCC", StringComparison.OrdinalIgnoreCase));

    private static DateTime Time(EventReportRow row) => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated);

    /// <summary>The restarts of each computer. A partner can be named in several ways.</summary>
    private sealed class RestartIndex {
        private readonly ILookup<string, EventReportRestart> _byShortName;
        private readonly Dictionary<string, RestartTimes> _byName = new(StringComparer.OrdinalIgnoreCase);

        internal RestartIndex(IEnumerable<EventReportRestart> restarts) =>
            _byShortName = restarts.ToLookup(static restart => ShortName(restart.Computer), StringComparer.OrdinalIgnoreCase);

        internal RestartTimes Of(string computer) {
            if (!_byName.TryGetValue(computer, out RestartTimes? times)) {
                times = new RestartTimes(_byShortName[ShortName(computer)].Where(restart => IsSameComputer(restart.Computer, computer)));
                _byName.Add(computer, times);
            }
            return times;
        }
    }

    /// <summary>The restarts of one computer in time order, so that an outage doesn't look at all of them.</summary>
    private sealed class RestartTimes {
        private readonly (DateTime From, DateTime To, EventReportRestart Restart)[] _spans;
        // The latest end of a restart and all before it.
        private readonly DateTime[] _latestTo;

        internal RestartTimes(IEnumerable<EventReportRestart> restarts) {
            _spans = restarts.Where(static restart => (restart.DownUtc ?? restart.UpUtc).HasValue)
                .Select(static restart => (From: (restart.DownUtc ?? restart.UpUtc)!.Value - BeforeRestart, To: (restart.UpUtc ?? restart.DownUtc)!.Value + AfterRestart, restart))
                .OrderBy(static span => span.From).ToArray();
            _latestTo = new DateTime[_spans.Length];
            for (int index = 0; index < _spans.Length; index++) {
                _latestTo[index] = index > 0 && _latestTo[index - 1] > _spans[index].To ? _latestTo[index - 1] : _spans[index].To;
            }
            LastUpUtc = _spans.Max(static span => span.Restart.UpUtc);
        }

        internal DateTime? LastUpUtc { get; }

        /// <summary>Gets the restarts during which something at this time can have begun.</summary>
        internal IEnumerable<EventReportRestart> Around(DateTime time) {
            int low = 0;
            int high = _spans.Length;
            while (low < high) {
                int middle = (low + high) / 2;
                if (_spans[middle].From <= time) { low = middle + 1; } else { high = middle; }
            }
            for (int index = low - 1; index >= 0 && _latestTo[index] >= time; index--) {
                if (_spans[index].To >= time) { yield return _spans[index].Restart; }
            }
        }
    }

    private sealed class Pending {
        internal Pending(string subject, string? partner, bool isDirectory) {
            Subject = subject;
            Partner = partner;
            IsDirectory = isDirectory;
        }

        internal string Subject { get; }
        internal string? Partner { get; }
        internal bool IsDirectory { get; }
        internal bool Ended { get; set; }
        internal DateTime? EndedUtc { get; set; }
        internal List<EventReportRow> Rows { get; } = new();
    }
}
