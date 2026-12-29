using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using EventViewerX.Evtx;
using EventViewerX.Forwarding;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static async Task<int> ForwardAsync(CliArguments options, CancellationToken token) {
        EventForwardTarget target = ForwardTargetOptions.Create(options) ??
            throw new CliUsageException("evx forward needs --to splunk, sentinel or syslog.", "forward");
        string[] logs = options.GetMany("log");
        string[] paths = options.GetMany("path");
        bool follow = options.Has("follow");
        if (logs.Length == 0 == (paths.Length == 0)) {
            throw new ArgumentException("forward requires either --log or --path.");
        }
        if (paths.Length > 0 && (follow || options.Has("checkpoint-store") || options.Has("machine"))) {
            throw new ArgumentException("--follow, --checkpoint-store and --machine require --log.");
        }
        if (logs.Length > 0 && options.Has("portable-evtx")) {
            throw new ArgumentException("--portable-evtx requires --path.");
        }
        if (follow && (options.Has("end") || options.Has("max"))) {
            throw new ArgumentException("--follow cannot be combined with --end or --max.");
        }
        long maximum = options.GetLong("max");
        TimeSpan interval = options.GetDuration("interval") ?? TimeSpan.FromSeconds(5);
        if (interval <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException("interval", "The interval must be greater than zero.");
        }
        var filter = new EventFilter {
            EventIds = ParseInts(options.GetMany("event-id")),
            ProviderNames = NullWhenEmpty(options.GetMany("provider")),
            Levels = ParseLevels(options),
            StartTime = options.GetStart(),
            EndTime = options.GetTime("end")
        };
        if (filter.StartTime?.ToUniversalTime() > filter.EndTime?.ToUniversalTime()) {
            throw new ArgumentException("The start time must not be later than --end.");
        }
        bool includeXml = options.Has("include-xml");
        EventReadMode readMode = includeXml ? EventReadMode.Full : EventReadMode.StructuredDataAndMessage;
        var forwarderOptions = new EventForwarderOptions { IncludeXml = includeXml };
        var totals = new ForwardTotals(target.Description);
        bool complete = true;
        var forwarder = new EventForwarder(target, forwarderOptions);
        try {
            if (paths.Length > 0) {
                complete = await ForwardFilesAsync(forwarder, paths, options.Has("portable-evtx"), filter, readMode, maximum, token)
                    .ConfigureAwait(false);
            } else {
                EventStore? store = options.Get("checkpoint-store") is string storePath ? new EventStore(storePath) : null;
                LogForwarder[] sources = logs.Distinct(StringComparer.OrdinalIgnoreCase).Select(log => new LogForwarder(
                    log, options.Get("machine"), filter, readMode, store,
                    options.Get("checkpoint-consumer") ?? "evx-forward", options.Has("ignore-stale-bookmark"))).ToArray();
                bool onlyNew = follow && filter.StartTime == null;
                long sent = 0;
                do {
                    TimeSpan wait = interval;
                    try {
                        foreach (LogForwarder source in sources) {
                            await source.InitializeAsync(onlyNew, token).ConfigureAwait(false);
                        }
                        foreach (LogForwarder source in sources) {
                            long remaining = Remaining(maximum, sent);
                            if (maximum > 0 && remaining == 0) {
                                break;
                            }
                            sent += await source.ForwardAsync(forwarder, remaining, token).ConfigureAwait(false);
                        }
                    } catch (Exception exception) when (follow && IsPassing(exception)) {
                        // The position moves only after delivery, so the next pass sends the same events again.
                        await Console.Error.WriteLineAsync($"{DateTime.UtcNow:O} {exception.Message}").ConfigureAwait(false);
                        totals.Add(forwarder.GetStatistics());
                        forwarder.Dispose();
                        forwarder = new EventForwarder(target, forwarderOptions);
                        if (exception is EventForwardException { RetryAfter: TimeSpan requested } && requested > wait) {
                            wait = requested;
                        }
                    }
                    if (follow) {
                        await Task.Delay(wait, token).ConfigureAwait(false);
                    }
                } while (follow);
            }
        } catch (OperationCanceledException) when (follow && token.IsCancellationRequested) {
            // Ctrl+C is how following ends.
        } finally {
            totals.Add(forwarder.GetStatistics());
            forwarder.Dispose();
            Console.Error.WriteLine(totals);
            if (options.Get("summary-file") is string summary) {
                WriteJsonFileAtomically(summary, totals);
            }
        }
        return complete && totals.Rejected == 0 ? 0 : 2;
    }

    private static async Task<bool> ForwardFilesAsync(
        EventForwarder forwarder, string[] paths, bool portable, EventFilter filter,
        EventReadMode readMode, long maximum, CancellationToken token) {

        bool complete = true;
        long sent = 0;
        var failures = new List<Exception>();
        foreach (string path in paths) {
            long remaining = Remaining(maximum, sent);
            if (maximum > 0 && remaining == 0) {
                break;
            }
            EventLogBatchQuery query = DetectionSourceQuery.ForFile(
                path, portable ? new EvtxSavedEventReader() : null,
                diagnostic => {
                    WriteSavedEventDiagnostic(diagnostic);
                    complete &= !diagnostic.AffectsCompleteness;
                }, filter, remaining, readMode);
            // A damaged file must not cost the others. A target that fails ends the run.
            foreach (EventObject source in ReadUntilFailure(EventLogBatchEngine.Read(query, token), exception => {
                failures.Add(exception);
                complete = false;
                Console.Error.WriteLine($"'{path}' was not read completely: {exception.Message}");
            })) {
                if (!await TrySendAsync(forwarder, source, token).ConfigureAwait(false)) {
                    await WriteTooLargeAsync($"'{path}'", source.Id, source.RecordId).ConfigureAwait(false);
                }
                sent++;
            }
        }
        await forwarder.FlushAsync(token).ConfigureAwait(false);
        if (sent == 0 && failures.Count > 0 && failures.Count == paths.Length) {
            throw failures[0];
        }
        return complete;
    }

    private static IEnumerable<EventObject> ReadUntilFailure(IEnumerable<EventObject> events, Action<Exception> failed) {
        using IEnumerator<EventObject> reader = events.GetEnumerator();
        while (true) {
            try {
                if (!reader.MoveNext()) { yield break; }
            } catch (Exception exception) when (exception is not OperationCanceledException) {
                failed(exception);
                yield break;
            }
            yield return reader.Current;
        }
    }

    /// <summary>Sends an event and returns false when it is too large for the target.</summary>
    internal static async Task<bool> TrySendAsync(EventForwarder forwarder, EventObject source, CancellationToken token) {
        long rejected = forwarder.Rejected;
        await forwarder.SendAsync(source, token).ConfigureAwait(false);
        return forwarder.Rejected == rejected;
    }

    /// <param name="origin">Log or file that holds the event.</param>
    /// <param name="eventId">Event ID.</param>
    /// <param name="recordId">Record number in that log or file.</param>
    internal static Task WriteTooLargeAsync(string origin, int eventId, long? recordId) => Console.Error.WriteLineAsync(
        $"{origin}: event {eventId} with record number {recordId} is too large for the target and was not sent.");

    /// <summary>Sends the findings and returns whether all of them were small enough for the target.</summary>
    private static async Task<bool> ForwardFindingsAsync(
        EventForwardTarget target, IReadOnlyList<EventDetectionFinding> findings, CancellationToken token) {

        using var forwarder = new EventForwarder(target);
        var totals = new ForwardTotals(target.Description);
        try {
            foreach (EventDetectionFinding finding in findings) {
                long rejected = forwarder.Rejected;
                await forwarder.SendAsync(finding, token).ConfigureAwait(false);
                if (forwarder.Rejected > rejected) {
                    await Console.Error.WriteLineAsync(
                        $"The finding of rule '{finding.RuleId}' at {finding.StartTimeUtc:O} with evidence {finding.EvidenceIdentities.FirstOrDefault()} is too large for the target and was not sent.")
                        .ConfigureAwait(false);
                }
            }
            await forwarder.FlushAsync(token).ConfigureAwait(false);
        } finally {
            totals.Add(forwarder.GetStatistics());
            Console.Error.WriteLine(totals);
        }
        return totals.Rejected == 0;
    }

    /// <summary>Returns whether a later pass can succeed. A missing log or a refused sign-in needs a change first.</summary>
    internal static bool IsPassing(Exception exception) => exception switch {
        EventForwardException failure => failure.IsTransient,
        TimeoutException => true,
        // The network, the RPC endpoint mapper or the Event Log service is not available, or did not answer in time.
        System.ComponentModel.Win32Exception failure => failure.NativeErrorCode is
            53 or 64 or 121 or 1231 or 1460 or 1717 or 1722 or 1723 or 1726 or 1727 or 1753 or 1818,
        _ => false
    };

    private sealed class ForwardTotals {
        internal ForwardTotals(string target) => Target = target;

        public string Target { get; }
        public long Delivered { get; private set; }
        public long Batches { get; private set; }
        public long Bytes { get; private set; }
        public long Retries { get; private set; }
        public long Reduced { get; private set; }
        public long Rejected { get; private set; }

        internal void Add(EventForwardStatistics statistics) {
            Delivered += statistics.Delivered;
            Batches += statistics.Batches;
            Bytes += statistics.Bytes;
            Retries += statistics.Retries;
            Reduced += statistics.Reduced;
            Rejected += statistics.Rejected;
        }

        public override string ToString() =>
            $"Sent {Delivered} record(s) in {Batches} batch(es) to {Target}; {Retries} retried, " +
            $"{Reduced} without their message or XML because of their size, {Rejected} too large to send.";
    }
}
