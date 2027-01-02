
namespace EventViewerX.Reporting.Scheduling;

/// <summary>Creates a scheduled report once and brings it where it should go.</summary>
internal sealed class ScheduledReportRunner {
    private readonly ScheduledReportStore _store;
    private readonly IScheduledReportLogs _logs;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<string> _findMailozaurr;

    internal ScheduledReportRunner(ScheduledReportStore store, IScheduledReportLogs logs, Func<DateTime>? utcNow = null, Func<string>? findMailozaurr = null) {
        _store = store;
        _logs = logs;
        _utcNow = utcNow ?? (static () => DateTime.UtcNow);
        _findMailozaurr = findMailozaurr ?? ScheduledReportMailozaurr.FindModule;
    }

    /// <summary>Runs a report. Problems are in the result. Only a missing or unsafe setup and a second run at the same time throw.</summary>
    /// <param name="name">Name of the report.</param>
    /// <param name="isTest">Reads the last day and leaves the positions alone.</param>
    /// <param name="isNew">Uses the setup that is waiting for its test.</param>
    /// <param name="cancellationToken">Ends the run early.</param>
    /// <param name="patience">How long to wait for another run of the same report. Without it, a second run fails at once.</param>
    internal async Task<ScheduledReportRunResult> RunAsync(string name, bool isTest, bool isNew, CancellationToken cancellationToken, TimeSpan patience = default) {
        ScheduledReportSetup setup = _store.Read(name, isNew);
        using IDisposable running = await LockAsync(name, patience, cancellationToken).ConfigureAwait(false);
        // A changed setup can have replaced the first one before the lock was free.
        setup = _store.Read(name, isNew);
        var result = new ScheduledReportRunResult { Name = setup.Plan.Name, Test = isTest, StartedUtc = _utcNow() };
        _store.WriteResult(result, isNew);
        try {
            await new Run(this, setup, result).CreateAsync(cancellationToken).ConfigureAwait(false);
            result.Succeeded = result.Error == null;
        } catch (OperationCanceledException) {
            result.Error = "The report was stopped before it was finished. The next report has the events that weren't delivered.";
            throw;
        } catch (Exception exception) {
            result.Error = exception.Message;
        } finally {
            result.FinishedUtc = _utcNow();
            _store.WriteResult(result, isNew);
            _store.DeleteWorkFolder(name);
        }
        return result;
    }

    private async Task<IDisposable> LockAsync(string name, TimeSpan patience, CancellationToken cancellationToken) {
        if (_store.TryLock(name) is { } free) { return free; }
        var waiting = System.Diagnostics.Stopwatch.StartNew();
        while (waiting.Elapsed < patience) {
            await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            // A changed setup that was just tested comes first. Otherwise this run could keep it from being used.
            if (!_store.HasNew(name) && _store.TryLock(name) is { } freed) { return freed; }
        }
        return _store.Lock(name);
    }

    /// <summary>The state of one run.</summary>
    private sealed class Run {
        private readonly ScheduledReportRunner _owner;
        private readonly ScheduledReportSetup _setup;
        private readonly ScheduledReportRunResult _result;
        private readonly ScheduledReportQuery _query;
        private readonly ScheduledReportFiles _files;
        private readonly ScheduledReportPositions _positions;
        private readonly DateTime _firstPeriodUtc;
        private readonly List<string> _notes = new();
        private readonly List<string> _errors = new();
        private readonly List<Part> _parts = new();
        private IReadOnlyList<ScheduledReportLog> _allLogs = Array.Empty<ScheduledReportLog>();

        internal Run(ScheduledReportRunner owner, ScheduledReportSetup setup, ScheduledReportRunResult result) {
            _owner = owner;
            _setup = setup;
            _result = result;
            _query = new ScheduledReportQuery(setup.Plan, owner._logs);
            _files = new ScheduledReportFiles(owner._store.CreateWorkFolder(result.Name), result.Name, result.StartedUtc.ToLocalTime(), result.Test);
            _positions = new ScheduledReportPositions(owner._store, result.Name);
            _firstPeriodUtc = result.StartedUtc - (result.Test ? TimeSpan.FromDays(1) : setup.Plan.Trigger.FirstPeriod);
        }

        private ScheduledReportDeliveries Deliveries => _setup.Plan.Deliveries;

        internal async Task CreateAsync(CancellationToken cancellationToken) {
            if (!_result.Test) { _positions.Begin(Deliveries, _firstPeriodUtc); }
            _allLogs = _query.FindLogs(_notes, cancellationToken);
            if (!_result.Test) { _positions.Wait(_allLogs, _firstPeriodUtc); }
            Part? folder = Deliveries.Folder == null ? null : FindStarts(ScheduledReportPositions.Folder, Array.Empty<string>(), cancellationToken);
            if (Deliveries.Mail is { } mail) {
                ILookup<bool, string> isBehind = mail.To.ToLookup(address => !_result.Test && _positions.IsBehind(address));
                FindStarts(ScheduledReportPositions.Mail, isBehind[false].ToArray(), cancellationToken);
                // An address that the mail server refused last time gets its own email with what it missed.
                foreach (string address in isBehind[true]) { FindStarts(ScheduledReportPositions.ForAddress(address), new[] { address }, cancellationToken); }
            }

            SavedReport? saved = null;
            string? folderProblem = null;
            if (folder != null) {
                try {
                    saved = await SaveAsync(folder, cancellationToken).ConfigureAwait(false);
                    if (saved == null) { folderProblem = "The report wasn't saved, because no event log could be read."; }
                } catch (Exception exception) when (exception is not OperationCanceledException) {
                    folderProblem = $"The report wasn't saved to '{Deliveries.Folder!.Path}'. {exception.Message}" +
                        (exception is UnauthorizedAccessException ? " Give the account that creates the report the right to modify that folder. Local System uses the account of this computer for a share." : string.Empty);
                    _errors.Add(folderProblem);
                }
            }
            foreach (Part part in _parts.Where(part => part != folder)) {
                try {
                    await SendAsync(part, saved, folderProblem, cancellationToken).ConfigureAwait(false);
                } catch (Exception exception) when (exception is not OperationCanceledException) {
                    _errors.Add((part.IsBehind ? part.Recipients[0] + ": " : string.Empty) + (exception is ScheduledReportException ? exception.Message : "The email wasn't sent. " + exception.Message));
                }
            }
            if (_positions.IsChanged) {
                try {
                    _positions.Save();
                } catch (ScheduledReportException exception) {
                    _errors.Add("The report was delivered, but the next one will repeat its events. " + exception.Message);
                }
            }
            Summarize();
        }

        /// <summary>Finds where the events of a delivery start.</summary>
        private Part FindStarts(string delivery, IReadOnlyList<string> recipients, CancellationToken cancellationToken) {
            var part = new Part(delivery, recipients);
            foreach (ScheduledReportLog log in _allLogs.Where(static log => log.Error == null)) {
                LogPoint? FindSince(DateTime since) => _query.Ask(log, logs => logs.FindSince(log.Machine, log.Name, since, cancellationToken));
                LogPoint? FindAt(long position) => _query.Ask(log, logs => logs.Find(log.Machine, log.Name, position, cancellationToken));
                ScheduledReportStart start = _result.Test
                    ? ScheduledReportPositions.StartAt(log, _firstPeriodUtc, FindSince)
                    : _positions.GetStart(delivery, log, FindAt, FindSince);
                part.Starts[log] = start;
                if (start.SinceUtc is { } since && log.Error == null) { WarnAboutShortLog(part, log, start, since); }
                if (start.HasGap && log.Error == null) {
                    part.Gaps.Add($"The log {log.Name} on {log.Computer} was cleared, or it overwrote events before this report could read them. Events are missing. If this happens again, make the log larger or create the report more often.");
                }
            }
            // Usually all of them had the same reports before, so one report is enough.
            if (_parts.Find(part.IsSameAs) is { } same) { part.Use(same); }
            _parts.Add(part);
            return part;
        }

        /// <summary>
        /// Says that a log doesn't go back to the start of a report. When it can't keep the events until the next report
        /// either, the administrator should know it while setting up the report. The test covers only a day, so that can be
        /// true for a log that is long enough for the test.
        /// </summary>
        private void WarnAboutShortLog(Part part, ScheduledReportLog log, ScheduledReportStart start, DateTime sinceUtc) {
            string gap = start.IsShort ? EventLogReach.Describe(log.Name, log.Computer, log.Oldest!.TimeUtc!.Value, sinceUtc) : string.Empty;
            TimeSpan pause = _setup.Plan.Trigger.LongestPause;
            if (EventLogReach.MayLackEventsSince(log.Oldest?.Position, log.Oldest?.TimeUtc, _result.StartedUtc - pause)) {
                string covered = Describe(_result.StartedUtc - log.Oldest!.TimeUtc!.Value);
                string advice = $"goes back only {covered}, but up to {Describe(pause)} pass between two reports, so later reports can miss events. " +
                    "Make the log larger, or forward the events to a collector and use -Collector.";
                if (!start.IsShort) {
                    string note = $"The log {log.Name} on {log.Computer} {advice}";
                    if (!_notes.Contains(note)) { _notes.Add(note); }
                    return;
                }
                gap += " It " + advice;
            }
            if (start.IsShort) { part.Gaps.Add(gap); }
        }

        private static string Describe(TimeSpan time) => time.TotalHours <= 48
            ? EventReportWording.Plural(Math.Max(1, (int)time.TotalHours), "hour") : EventReportWording.Plural((int)time.TotalDays, "day");

        /// <summary>Saves the report. Returns null when no log could be read, because the email says that already.</summary>
        private async Task<SavedReport?> SaveAsync(Part part, CancellationToken cancellationToken) {
            ScheduledReportFolderDelivery folder = Deliveries.Folder!;
            EventReport report = await GetReportAsync(part, cancellationToken).ConfigureAwait(false);
            if (ReadLogs.Length == 0) { return null; }
            IReadOnlyDictionary<ScheduledReportFormat, string> files = _files.Render(report, folder.Formats.Concat(Deliveries.Mail?.Attach ?? Array.Empty<ScheduledReportFormat>()));
            _result.SavedFiles = ScheduledReportFiles.Publish(folder.Formats.Select(format => files[format]), folder.Path);
            Advance(part);
            if (!_result.Test) {
                try {
                    IReadOnlyList<string> kept = ScheduledReportFiles.DeleteOld(folder.Path, _result.Name, folder.KeepDays, _result.StartedUtc.ToLocalTime());
                    if (kept.Count > 0) { _notes.Add($"{EventReportWording.Plural(kept.Count, "old report")} in '{folder.Path}' couldn't be deleted. {kept[0]}"); }
                } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                    _notes.Add($"Old reports in '{folder.Path}' weren't deleted. {exception.Message}");
                }
            }
            return new SavedReport(report, files);
        }

        private async Task SendAsync(Part part, SavedReport? saved, string? folderProblem, CancellationToken cancellationToken) {
            ScheduledReportMailDelivery mail = Deliveries.Mail!;
            EventReport report = await GetReportAsync(part, cancellationToken).ConfigureAwait(false);
            bool isSaved = saved?.Report == report;
            var notes = part.AllGaps.Concat(_notes).Concat(Unread().Select(static log => "Not read: " + log)).ToList();
            IReadOnlyDictionary<ScheduledReportFormat, string> files = isSaved ? saved!.Files : _files.Render(report, mail.Attach);
            string[] attachments = mail.Attach.Select(format => files[format]).ToArray();
            if (attachments.Sum(static path => new FileInfo(path).Length) > ScheduledReportMailer.MaximumAttachmentBytes) {
                notes.Add("The report is larger than 10 MB, so it isn't attached." + (isSaved ? $" It is saved in {Deliveries.Folder!.Path}." : string.Empty));
                attachments = Array.Empty<string>();
            }
            if (folderProblem != null) { notes.Add(folderProblem); }
            Uri? url = null;
            if (Deliveries.Folder?.Url is { } address && saved != null) {
                if (isSaved) {
                    url = ScheduledReportFiles.GetUrl(address, saved.Files[ScheduledReportFormat.Html]);
                } else {
                    notes.Add("An earlier email or saved report failed, so this email and the saved report of today cover different periods, and there is no single report to open.");
                }
            }
            EventReport titled = _result.Test ? report.WithTitle("Test: " + report.Title) : report;
            EventEmailPackage content = await EventReportEmailRenderer.RenderAsync(titled, new EventReportEmailOptions {
                Intro = mail.Intro,
                Logo = _setup.Logo,
                ReportUrl = url,
                Attachments = attachments.Select(static path => Path.GetFileName(path)).ToArray(),
                Notes = notes,
                NoEventsText = DescribeNoEvents()
            }).ConfigureAwait(false);
            string? secret = _setup.ProtectedPassword == null ? null : MachineSecret.Unprotect(_setup.ProtectedPassword);
            IReadOnlyList<ScheduledReportRefusal> refused;
            try {
                refused = mail.Mailozaurr == null
                    ? await ScheduledReportMailer.SendAsync(mail, part.Recipients, secret, content, attachments, cancellationToken).ConfigureAwait(false)
                    : await ScheduledReportMailozaurr.SendAsync(_owner._findMailozaurr(), mail, part.Recipients, secret!, content, attachments, cancellationToken).ConfigureAwait(false);
            } catch (ScheduledReportException exception) when (part.IsBehind && exception.Refused.Count > 0) {
                // The other addresses have their email, so the report didn't fail.
                refused = exception.Refused;
            }
            _result.MailedTo = _result.MailedTo.Concat(part.Recipients.Except(refused.Select(static item => item.Address), StringComparer.OrdinalIgnoreCase)).ToArray();
            string[] problems = refused.Select(item => $"{item.Address}: {item.Message}" + (_result.Test ? string.Empty
                : item.IsTemporary ? " The next report tries again and includes what this address missed."
                : " This address won't get this report. Correct it, or register the report without it.")).ToArray();
            _result.Refused = _result.Refused.Concat(problems).ToArray();
            _notes.AddRange(problems.Select(static item => "The mail server refused " + item));
            if (_result.Test) { return; }
            string[] waiting = refused.Where(static item => item.IsTemporary).Select(static item => item.Address).ToArray();
            if (part.IsBehind && waiting.Length > 0) { return; }
            foreach (string refusedForNow in waiting) { _positions.KeepBehind(refusedForNow); }
            Advance(part);
        }

        private async Task<EventReport> GetReportAsync(Part part, CancellationToken cancellationToken) {
            part.Result.Report ??= await _query.RunAsync(_allLogs, part.Starts, part.Gaps, part.Result.LateGaps, cancellationToken).ConfigureAwait(false);
            EventReport report = part.Result.Report;
            report.PeriodStartUtc ??= _result.Test ? _firstPeriodUtc : _positions.GetCoveredUntil(part.Delivery);
            report.PeriodEndUtc ??= _result.StartedUtc;
            return report;
        }

        /// <summary>Moves the positions, now that the report has arrived. A log that wasn't read keeps its position.</summary>
        private void Advance(Part part) {
            if (_result.Test) { return; }
            _positions.Advance(part.Delivery, part.Starts.Keys.Where(static log => log.Error == null).ToArray(), _result.StartedUtc);
            try {
                _positions.Save();
            } catch (ScheduledReportException) {
                // The report has arrived, so this is tried again at the end and reported only then.
            }
        }

        private ScheduledReportLog[] ReadLogs => _allLogs.Where(static log => log.Error == null).ToArray();

        private (int Read, int All) CountComputers() {
            bool[] computers = _allLogs.GroupBy(static log => log.Computer, StringComparer.OrdinalIgnoreCase)
                .Select(static group => group.All(static log => log.Error == null)).ToArray();
            return (computers.Count(static read => read), computers.Length);
        }

        private string DescribeNoEvents() {
            (int read, int all) = CountComputers();
            return ReadLogs.Length == 0 ? "No event log could be read"
                : read == all ? $"Nothing to report, {EventReportWording.Plural(all, "computer")} read"
                : $"Nothing to report, {read} of {EventReportWording.Plural(all, "computer")} read completely";
        }

        /// <summary>One entry per log, or one per computer when all its logs have the same problem.</summary>
        private ScheduledReportUnreadLog[] Unread() => _allLogs.Where(static log => log.Error != null)
            .GroupBy(static log => log.Computer + "\0" + log.Error, StringComparer.OrdinalIgnoreCase)
            .Select(static group => new ScheduledReportUnreadLog {
                Computer = group.First().Computer, LogName = string.Join(", ", group.Select(static log => log.Name)), Reason = group.First().Error!
            }).ToArray();

        private void Summarize() {
            _result.Events = _parts[0].Result.Report?.Rows.Count ?? 0;
            _result.ComputersRead = CountComputers().Read;
            _result.NotRead = Unread();
            _result.Notes = _parts.SelectMany(static part => part.AllGaps).Concat(_notes).Distinct(StringComparer.Ordinal).ToArray();
            if (_allLogs.Count > 0 && ReadLogs.Length == 0) {
                _errors.Insert(0, "No event log could be read. " + string.Join(" ", _result.NotRead));
            }
            _result.Error = _errors.Count == 0 ? null : string.Join(" ", _errors);
        }
    }

    /// <summary>What one delivery gets.</summary>
    private sealed class Part {
        internal Part(string delivery, IReadOnlyList<string> recipients) {
            Delivery = delivery;
            Recipients = recipients;
        }

        internal string Delivery { get; }
        internal IReadOnlyList<string> Recipients { get; }

        /// <summary>Whether this is one address that waits for an email that the others already have.</summary>
        internal bool IsBehind => Delivery is not (ScheduledReportPositions.Folder or ScheduledReportPositions.Mail);
        internal Dictionary<ScheduledReportLog, ScheduledReportStart> Starts { get; } = new();
        internal List<string> Gaps { get; } = new();
        internal IEnumerable<string> AllGaps => Gaps.Concat(Result.LateGaps);
        internal PartResult Result { get; private set; } = new();

        internal bool IsSameAs(Part other) => Starts.Count == other.Starts.Count &&
            Starts.All(item => other.Starts.TryGetValue(item.Key, out ScheduledReportStart? start) && start.IsSameAs(item.Value));

        internal void Use(Part other) => Result = other.Result;
    }

    /// <summary>A report that two deliveries can share.</summary>
    private sealed class PartResult {
        internal EventReport? Report { get; set; }
        internal List<string> LateGaps { get; } = new();
    }

    private sealed class SavedReport {
        internal SavedReport(EventReport report, IReadOnlyDictionary<ScheduledReportFormat, string> files) {
            Report = report;
            Files = files;
        }

        internal EventReport Report { get; }
        internal IReadOnlyDictionary<ScheduledReportFormat, string> Files { get; }
    }
}
