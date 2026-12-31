namespace EventViewerX.Reporting.Scheduling;

/// <summary>Creates a scheduled report once and brings it where it should go.</summary>
internal sealed class ScheduledReportRunner {
    private const string Folder = "Folder";
    private const string Mail = "Mail";
    private readonly ScheduledReportStore _store;
    private readonly IScheduledReportLogs _logs;
    private readonly Func<DateTime> _utcNow;

    internal ScheduledReportRunner(ScheduledReportStore store, IScheduledReportLogs logs, Func<DateTime>? utcNow = null) {
        _store = store;
        _logs = logs;
        _utcNow = utcNow ?? (static () => DateTime.UtcNow);
    }

    /// <summary>Runs a report. Problems are in the result. Only a missing or unsafe setup and a second run at the same time throw.</summary>
    /// <param name="name">Name of the report.</param>
    /// <param name="isTest">Reads the last day and leaves the positions alone.</param>
    /// <param name="isNew">Uses the setup that is waiting for its test.</param>
    /// <param name="cancellationToken">Ends the run early.</param>
    internal async Task<ScheduledReportRunResult> RunAsync(string name, bool isTest, bool isNew, CancellationToken cancellationToken) {
        ScheduledReportSetup setup = _store.Read(name, isNew);
        using IDisposable running = _store.Lock(name);
        // A changed setup can have replaced the first one before the lock was free.
        setup = _store.Read(name, isNew);
        var result = new ScheduledReportRunResult { Name = setup.Plan.Name, Test = isTest, StartedUtc = _utcNow() };
        _store.WriteResult(result, isNew);
        try {
            await new Run(this, setup, result).CreateAsync(cancellationToken).ConfigureAwait(false);
            result.Succeeded = result.Error == null;
        } catch (OperationCanceledException) {
            result.Error = "The report was stopped before it was finished. The next report has the same events.";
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

    /// <summary>The state of one run.</summary>
    private sealed class Run {
        private readonly ScheduledReportRunner _owner;
        private readonly ScheduledReportSetup _setup;
        private readonly ScheduledReportRunResult _result;
        private readonly ScheduledReportQuery _query;
        private readonly ScheduledReportFiles _files;
        private readonly ScheduledReportProgress _progress;
        private readonly ScheduledReportPositions _positions;
        private readonly DateTime _firstPeriodUtc;
        private readonly List<string> _notes = new();
        private readonly List<string> _errors = new();
        private IReadOnlyList<ScheduledReportLog> _allLogs = Array.Empty<ScheduledReportLog>();

        internal Run(ScheduledReportRunner owner, ScheduledReportSetup setup, ScheduledReportRunResult result) {
            _owner = owner;
            _setup = setup;
            _result = result;
            _query = new ScheduledReportQuery(setup.Plan, owner._logs);
            _files = new ScheduledReportFiles(owner._store.CreateWorkFolder(result.Name), result.Name, result.StartedUtc.ToLocalTime(), result.Test);
            _progress = owner._store.ReadProgress(result.Name);
            _positions = new ScheduledReportPositions(owner._store.GetPositionsPath(result.Name), _progress);
            _firstPeriodUtc = result.StartedUtc - (result.Test ? TimeSpan.FromDays(1) : setup.Plan.Trigger.FirstPeriod);
        }

        private ScheduledReportDeliveries Deliveries => _setup.Plan.Deliveries;

        internal async Task CreateAsync(CancellationToken cancellationToken) {
            _allLogs = _query.FindLogs(_notes, cancellationToken);
            Part? folder = Deliveries.Folder == null ? null : FindStarts(Folder, cancellationToken);
            Part? mail = Deliveries.Mail == null ? null : FindStarts(Mail, cancellationToken);
            // Usually both had the same reports before, so one report is enough.
            if (folder != null && mail != null && folder.IsSameAs(mail)) { mail.Use(folder); }

            SavedReport? saved = null;
            if (folder != null) {
                try {
                    saved = await SaveAsync(folder, cancellationToken).ConfigureAwait(false);
                } catch (Exception exception) when (exception is not OperationCanceledException) {
                    _errors.Add($"The report wasn't saved to '{Deliveries.Folder!.Path}'. {exception.Message}" +
                        (exception is UnauthorizedAccessException ? " Give the account that creates the report the right to modify that folder. Local System uses the account of this computer for a share." : string.Empty));
                }
            }
            if (mail != null) {
                try {
                    await SendAsync(mail, saved, folderFailed: folder != null && saved == null, cancellationToken).ConfigureAwait(false);
                } catch (Exception exception) when (exception is not OperationCanceledException) {
                    _errors.Add(exception is ScheduledReportException ? exception.Message : "The email wasn't sent. " + exception.Message);
                }
            }
            Summarize(folder, mail);
        }

        /// <summary>Finds where the events of a delivery start, and writes down what waits before anything can fail.</summary>
        private Part FindStarts(string delivery, CancellationToken cancellationToken) {
            var part = new Part(delivery);
            if (!_result.Test) {
                _positions.Wait(delivery, _allLogs, _firstPeriodUtc);
                _owner._store.WriteProgress(_result.Name, _progress);
            }
            foreach (ScheduledReportLog log in _allLogs.Where(static log => log.Error == null)) {
                LogPoint? FindSince(DateTime since) => _query.Ask(log, logs => logs.FindSince(log.Machine, log.Name, since, cancellationToken));
                LogPoint? FindAt(long position) => _query.Ask(log, logs => logs.Find(log.Machine, log.Name, position, cancellationToken));
                ScheduledReportStart start = _result.Test
                    ? ScheduledReportPositions.StartAt(log, _firstPeriodUtc, FindSince)
                    : _positions.GetStart(delivery, log, _firstPeriodUtc, FindAt, FindSince);
                part.Starts[log] = start;
                if (start.SinceUtc is { } since && since < _firstPeriodUtc && log.Oldest is { Position: > 1, TimeUtc: { } oldest } && oldest > since) {
                    // Earlier reports couldn't read this log, so it has no position that would show the gap.
                    part.Gaps.Add($"The log {log.Name} on {log.Computer} couldn't be read since {since.ToLocalTime():g}, and its oldest event is from {oldest.ToLocalTime():g}, so some events may be missing.");
                } else if (start.SinceUtc != null) {
                    WarnAboutShortLog(log);
                }
                if (start.HasGap && log.Error == null) {
                    part.Gaps.Add($"The log {log.Name} on {log.Computer} was cleared, or it overwrote events before this report could read them. Events are missing. If this happens again, make the log larger or create the report more often.");
                }
            }
            return part;
        }

        /// <summary>
        /// Says when a log overwrites its events before the next report could read them. Later reports find such a gap by
        /// their position, but the administrator should know it while setting up the report.
        /// </summary>
        private void WarnAboutShortLog(ScheduledReportLog log) {
            // The first event of a log has position 1. While it is there, nothing was overwritten yet.
            if (log.Oldest is not { Position: > 1, TimeUtc: { } oldest }) { return; }
            TimeSpan covered = _result.StartedUtc - oldest, pause = _setup.Plan.Trigger.LongestPause;
            if (covered >= pause) { return; }
            string note = $"The log {log.Name} on {log.Computer} goes back only {Describe(covered)}, but up to {Describe(pause)} pass between two reports, so events will be missing. " +
                "Make the log larger, or forward the events to a collector and use -Collector.";
            if (!_notes.Contains(note)) { _notes.Add(note); }
        }

        private static string Describe(TimeSpan time) => time.TotalHours <= 48
            ? EventReportWording.Plural(Math.Max(1, (int)time.TotalHours), "hour") : EventReportWording.Plural((int)time.TotalDays, "day");

        private async Task<SavedReport> SaveAsync(Part part, CancellationToken cancellationToken) {
            ScheduledReportFolderDelivery folder = Deliveries.Folder!;
            EventReport report = await GetReportAsync(part, cancellationToken).ConfigureAwait(false);
            if (ReadLogs.Length == 0) { throw new ScheduledReportException("No event log could be read."); }
            IReadOnlyDictionary<ScheduledReportFormat, string> files = _files.Render(report, folder.Formats.Concat(Deliveries.Mail?.Attach ?? Array.Empty<ScheduledReportFormat>()));
            // A file that was saved is listed, also when the next one fails.
            var saved = new List<string>();
            _result.SavedFiles = saved;
            foreach (ScheduledReportFormat format in folder.Formats) { saved.Add(ScheduledReportFiles.Publish(files[format], folder.Path)); }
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

        private async Task SendAsync(Part part, SavedReport? saved, bool folderFailed, CancellationToken cancellationToken) {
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
            if (folderFailed) { notes.Add(_errors[_errors.Count - 1]); }
            Uri? url = null;
            if (Deliveries.Folder?.Url is { } address && saved != null) {
                if (isSaved) {
                    url = ScheduledReportFiles.GetUrl(address, saved.Files[ScheduledReportFormat.Html]);
                } else {
                    notes.Add("This email also has events that an earlier email should have had. The saved reports cover other periods, so there is no single report to open.");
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
            string? password = _setup.ProtectedPassword == null ? null : MachineSecret.Unprotect(_setup.ProtectedPassword);
            IReadOnlyList<string> refused = await ScheduledReportMailer.SendAsync(mail, password, content, attachments, cancellationToken).ConfigureAwait(false);
            _result.MailedTo = mail.To.Where(address => !refused.Any(item => item.StartsWith(address + ":", StringComparison.OrdinalIgnoreCase))).ToArray();
            _result.Refused = refused;
            _notes.AddRange(refused.Select(static item => "The mail server refused " + item));
            Advance(part);
        }

        private async Task<EventReport> GetReportAsync(Part part, CancellationToken cancellationToken) {
            part.Result.Report ??= await _query.RunAsync(_allLogs, part.Starts, part.Gaps, part.Result.LateGaps, cancellationToken).ConfigureAwait(false);
            EventReport report = part.Result.Report;
            DateTime? covered = !_result.Test && _progress.CoveredUntilUtc.TryGetValue(part.Delivery, out DateTime until) ? until : null;
            report.PeriodStartUtc ??= covered ?? _firstPeriodUtc;
            report.PeriodEndUtc ??= _result.StartedUtc;
            return report;
        }

        /// <summary>Moves the positions, now that the report has arrived. A log that wasn't read keeps its position.</summary>
        private void Advance(Part part) {
            if (_result.Test) { return; }
            _positions.Advance(part.Delivery, part.Starts.Where(static item => item.Key.Error == null));
            if (ReadLogs.Length > 0) { _progress.CoveredUntilUtc[part.Delivery] = _result.StartedUtc; }
            _owner._store.WriteProgress(_result.Name, _progress);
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

        private void Summarize(Part? folder, Part? mail) {
            Part part = folder ?? mail!;
            _result.Events = part.Result.Report?.Rows.Count ?? 0;
            _result.ComputersRead = CountComputers().Read;
            _result.NotRead = Unread();
            _result.Notes = part.AllGaps.Concat(mail?.AllGaps ?? Array.Empty<string>()).Concat(_notes).Distinct(StringComparer.Ordinal).ToArray();
            if (_allLogs.Count > 0 && ReadLogs.Length == 0) {
                _errors.Clear();
                _errors.Add("No event log could be read. " + string.Join(" ", _result.NotRead));
            }
            _result.Error = _errors.Count == 0 ? null : string.Join(" ", _errors);
        }
    }

    /// <summary>What one delivery gets.</summary>
    private sealed class Part {
        internal Part(string delivery) => Delivery = delivery;

        internal string Delivery { get; }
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
