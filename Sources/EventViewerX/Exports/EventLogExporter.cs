using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using EventViewerX.Exports;
using EventViewerX.Native;

namespace EventViewerX;

/// <summary>
/// Writes Windows events directly to durable streaming formats without a PowerShell object pipeline.
/// </summary>
public static class EventLogExporter {
    /// <summary>
    /// Exports an offline event query to a file and atomically promotes the completed output.
    /// </summary>
    /// <param name="query">File query and projection options.</param>
    /// <param name="outputPath">Destination file.</param>
    /// <param name="format">Streaming output format.</param>
    /// <param name="overwrite">Whether an existing destination may be replaced after a successful export.</param>
    /// <param name="cancellationToken">Token used to cancel enumeration and leave the existing destination unchanged.</param>
    /// <param name="computeSha256">Whether to return the SHA-256 of the output.</param>
    /// <param name="archiveResources">Whether to archive companion provider resources in LocaleMetaData for portable message rendering. Keep that directory alongside the EVTX.</param>
    /// <returns>Count, size, and SHA-256 for the completed output.</returns>
    public static EventExportResult ExportFile(
        EventLogFileQuery query,
        string outputPath,
        EventExportFormat format,
        bool overwrite = false,
        CancellationToken cancellationToken = default,
        bool computeSha256 = true,
        bool archiveResources = false) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }

        string destination = ResolveDestination(outputPath);
        string source = FileSystemPathIdentity.GetFullPath(
            query.Path.Trim().Trim('"', '\''));
        if (FileSystemPathIdentity.IsSameFile(source, destination)) {
            throw new IOException("The export destination cannot overwrite the source event log.");
        }
        if (format == EventExportFormat.Evtx) {
            return ExportEvtxCore(
                destination,
                overwrite,
                computeSha256,
                cancellationToken,
                temporaryPath => WindowsEventArchive.ExportFile(
                    query,
                    temporaryPath,
                    archiveResources,
                    cancellationToken));
        }

        return ExportCore(
            destination,
            format,
            overwrite,
            computeSha256,
            cancellationToken,
            stream => WriteFile(query, format, stream, cancellationToken));
    }

    /// <summary>
    /// Exports a local or remote channel query to a file and atomically promotes the completed output.
    /// </summary>
    /// <param name="query">Channel query and projection options.</param>
    /// <param name="outputPath">Destination file.</param>
    /// <param name="format">Streaming output format.</param>
    /// <param name="overwrite">Whether an existing destination may be replaced after a successful export.</param>
    /// <param name="cancellationToken">Token used to cancel enumeration and leave the existing destination unchanged.</param>
    /// <param name="computeSha256">Whether to return the SHA-256 of the output.</param>
    /// <param name="archiveResources">Whether to archive companion provider resources in LocaleMetaData for portable message rendering. Keep that directory alongside the EVTX.</param>
    /// <returns>Count, size, and SHA-256 for the completed output.</returns>
    public static EventExportResult ExportChannel(
        EventLogChannelQuery query,
        string outputPath,
        EventExportFormat format,
        bool overwrite = false,
        CancellationToken cancellationToken = default,
        bool computeSha256 = true,
        bool archiveResources = false) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }

        string destination = ResolveDestination(outputPath);
        if (format == EventExportFormat.Evtx) {
            ValidateLocalNativeExportTarget(query.MachineName);
            if (query.HasManagedSelection) { throw CreateManagedFilterException(query.LogName); }
            return ExportEvtxCore(
                destination,
                overwrite,
                computeSha256,
                cancellationToken,
                temporaryPath => WindowsEventArchive.ExportChannel(
                    query,
                    temporaryPath,
                    archiveResources,
                    cancellationToken));
        }

        return ExportCore(
            destination,
            format,
            overwrite,
            computeSha256,
            cancellationToken,
            stream => WriteChannel(query, format, stream, cancellationToken));
    }

    /// <summary>
    /// Exports a structured multi-channel or multi-file QueryList atomically.
    /// </summary>
    public static EventExportResult ExportStructured(
        EventLogStructuredQuery query,
        string outputPath,
        EventExportFormat format,
        bool overwrite = false,
        CancellationToken cancellationToken = default,
        bool computeSha256 = true,
        bool archiveResources = false) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        string destination = ResolveDestination(outputPath);
        ValidateDestinationDoesNotOverwriteSources(
            destination,
            query.ResolveSources());
        if (format == EventExportFormat.Evtx) {
            ValidateLocalNativeExportTarget(query.MachineName);
            if (query.HasManagedSelection) {
                throw CreateManagedFilterException(EventLogStructuredQuerySource.Describe(query.ResolveSources()));
            }
            if (query.TolerateQueryErrors) {
                EventLogStructuredQuery preflight = EventLogQuerySnapshot.Copy(query);
                preflight.ReadMode = EventReadMode.Metadata;
                preflight.MaxEvents = 1;
                using IEnumerator<EventObject> events =
                    EventLogEngine.ReadStructured(
                        preflight,
                        cancellationToken)
                    .GetEnumerator();
                _ = events.MoveNext();
            }
            return ExportEvtxCore(
                destination,
                overwrite,
                computeSha256,
                cancellationToken,
                temporaryPath =>
                    WindowsEventArchive.ExportStructured(
                        query,
                        temporaryPath,
                        archiveResources,
                        cancellationToken));
        }
        return ExportCore(
            destination,
            format,
            overwrite,
            computeSha256,
            cancellationToken,
            stream => WriteStructured(
                query,
                format,
                stream,
                cancellationToken));
    }

    /// <summary>
    /// Exports a deterministic multi-source batch directly to CSV, JSON Lines, or XML.
    /// The merge retains only one detached event per source in memory.
    /// </summary>
    /// <remarks>
    /// Native EVTX is intentionally not supported because Windows can export a structured
    /// multi-channel query but cannot merge independent files or sessions into one EVTX.
    /// Use <see cref="ExportStructured"/> for a native multi-channel QueryList export.
    /// </remarks>
    public static EventExportResult ExportBatch(
        EventLogBatchQuery query,
        string outputPath,
        EventExportFormat format,
        bool overwrite = false,
        CancellationToken cancellationToken = default,
        bool computeSha256 = true) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        if (format == EventExportFormat.Evtx) {
            throw new NotSupportedException(
                "A merged batch cannot be represented as one native EVTX. Use a structured multi-channel export or export each source separately.");
        }
        if (query.ChannelQueries.Count + query.FileQueries.Count + query.StructuredQueries.Count == 0) {
            throw new InvalidOperationException("None of the requested logs could be read, so nothing was exported.");
        }
        string destination = ResolveDestination(outputPath);
        ValidateDestinationDoesNotOverwriteSources(
            destination,
            query.FileQueries
                .Select(static file =>
                    new EventLogStructuredQuerySource(
                        EventLogQuerySourceKind.File,
                        FileSystemPathIdentity.GetFullPath(
                            file.Path.Trim().Trim('"', '\''))))
                .Concat(query.StructuredQueries.SelectMany(
                    static structured =>
                        structured.ResolveSources())));
        return ExportCore(
            destination,
            format,
            overwrite,
            computeSha256,
            cancellationToken,
            stream => {
                var failed = new List<string>();
                Action<EventLogQueryFailure> Observe(Action<EventLogQueryFailure>? next) => failure => {
                    lock (failed) {
                        failed.AddRange(failure.Sources.Select(source => LogKey(failure.MachineName, source)));
                    }
                    next?.Invoke(failure);
                };
                // A tolerant query reports its failures to its own handler only.
                EventLogBatchQuery observed = query.CopyWithStructured(query.StructuredQueries.Select(structured => {
                    if (!structured.TolerateQueryErrors || structured.FailureHandler == null) {
                        return structured;
                    }
                    EventLogStructuredQuery copy = EventLogQuerySnapshot.Copy(structured);
                    copy.FailureHandler = Observe(structured.FailureHandler);
                    return copy;
                }).ToArray());
                observed.FailureHandler = Observe(query.FailureHandler);
                long count = WriteBatch(observed, format, stream, cancellationToken);
                // An empty file would replace an earlier export although nothing was read.
                return count > 0 || IsAnyLogRead(query, failed)
                    ? count
                    : throw new InvalidOperationException("None of the requested logs could be read, so nothing was exported.");
            });
    }

    private static string LogKey(string? machineName, string source) => machineName?.Trim() + "\0" + source;

    /// <summary>
    /// Checks whether at least one query read a log. One structured query can read several, and each of them can fail alone.
    /// Several queries can read the same log, and then it was read unless all of them failed.
    /// </summary>
    private static bool IsAnyLogRead(EventLogBatchQuery query, IReadOnlyCollection<string> failed) => query.ChannelQueries.Select(static channel => LogKey(channel.MachineName, channel.LogName))
        .Concat(query.FileQueries.Select(static file => LogKey(null, file.Path)))
        .Concat(query.StructuredQueries.SelectMany(static structured => structured.ResolveSources().Select(log => LogKey(structured.MachineName, log.Source))))
        .GroupBy(static key => key, StringComparer.OrdinalIgnoreCase)
        .Any(log => log.Count() > failed.Count(key => key.Equals(log.Key, StringComparison.OrdinalIgnoreCase)));

    internal static EventExportResult ExportEvtxCore(
        string destination,
        bool overwrite,
        bool computeSha256,
        CancellationToken cancellationToken,
        Action<string> export) {

        string? directory = Path.GetDirectoryName(destination);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) {
            throw new DirectoryNotFoundException(
                $"Output directory '{directory}' does not exist.");
        }
        if (File.Exists(destination) && !overwrite) {
            throw new IOException(
                $"Output file '{destination}' already exists.");
        }

        var bundle = new WindowsEventArchiveBundle(destination);
        string temporaryPath = bundle.EventLogPath;
        bool cleanupDeferred = false;
        try {
            cancellationToken.ThrowIfCancellationRequested();
            try {
                _ = BoundedNativeOperation.Execute(
                    () => {
                        try {
                            export(temporaryPath);
                            return true;
                        } catch {
                            bundle.Cleanup();
                            throw;
                        }
                    },
                    int.MaxValue,
                    $"Native EVTX export to '{destination}' did not complete.",
                    cancellationToken,
                    _ => bundle.Cleanup(),
                    operationAccepted: () => cleanupDeferred = true);
                cleanupDeferred = false;
            } catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested) {
                throw;
            } catch {
                cleanupDeferred = false;
                throw;
            }
            cancellationToken.ThrowIfCancellationRequested();
            long count = WindowsEventArchive.GetFileRecordCount(temporaryPath);
            long bytes = new FileInfo(temporaryPath).Length;
            string? sha256 = computeSha256
                ? ComputeSha256(temporaryPath, cancellationToken)
                : null;
            cancellationToken.ThrowIfCancellationRequested();
            bundle.Publish(includeEventLog: true, overwrite, cancellationToken);
            return new EventExportResult(
                destination,
                EventExportFormat.Evtx,
                count,
                bytes,
                sha256);
        } finally {
            if (!cleanupDeferred) {
                bundle.Cleanup();
            }
        }
    }

    internal static void DeleteTemporaryFile(
        string temporaryPath,
        Action<string>? delete = null) {

        try {
            if (File.Exists(temporaryPath)) {
                (delete ?? File.Delete)(temporaryPath);
            }
        } catch (IOException) {
            // A canceled native export retains ownership until its worker
            // completes and invokes this cleanup again.
        } catch (UnauthorizedAccessException) {
            // Preserve the caller's authoritative export failure.
        }
    }

    internal static EventExportResult ExportCore(
        string destination,
        EventExportFormat format,
        bool overwrite,
        bool computeSha256,
        CancellationToken cancellationToken,
        Func<Stream, long> write) {

        string? directory = Path.GetDirectoryName(destination);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) {
            throw new DirectoryNotFoundException($"Output directory '{directory}' does not exist.");
        }
        if (File.Exists(destination) && !overwrite) {
            throw new IOException($"Output file '{destination}' already exists.");
        }

        string temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        const int bufferSize = 1024 * 1024;
        long count;
        string? sha256 = null;
        try {
            cancellationToken.ThrowIfCancellationRequested();
            // The hash covers whole buffers as they are written, so the file is not read again.
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       computeSha256 ? 1 : bufferSize,
                       FileOptions.SequentialScan)) {
                if (computeSha256) {
                    using var hashing = new HashingStream(stream);
                    using var buffered = new BufferedStream(hashing, bufferSize);
                    count = write(buffered);
                    buffered.Flush();
                    sha256 = hashing.GetHash();
                } else {
                    count = write(stream);
                }
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var temporaryInfo = new FileInfo(temporaryPath);
            long bytes = temporaryInfo.Length;
            PromoteTemporaryFile(temporaryPath, destination, overwrite);
            return new EventExportResult(destination, format, count, bytes, sha256);
        } finally {
            DeleteTemporaryFile(temporaryPath);
        }
    }

    internal static void PromoteTemporaryFile(
        string temporaryPath,
        string destination,
        bool overwrite) {
        FilePublication.Promote(temporaryPath, destination, overwrite);
    }

    private static long WriteFile(
        EventLogFileQuery query,
        EventExportFormat format,
        Stream stream,
        CancellationToken cancellationToken) {

        if (format == EventExportFormat.Xml) {
            using var writer = new EventXmlWriter(stream);
            long count = query.SavedEventReader == null
                ? EventLogEngine.CopyFileXml(query, writer.EventStream, cancellationToken)
                : EventLogEngine.CopySavedFileXml(query, writer.EventStream, cancellationToken) ??
                  WriteXmlEvents(
                      EventLogEngine.ReadFile(AsXml(EventLogQuerySnapshot.Copy(query)), cancellationToken),
                      writer,
                      cancellationToken);
            writer.Complete();
            return count;
        }

        return WriteProjectedEvents(
            EventLogEngine.ReadFile(query, cancellationToken),
            format,
            stream,
            cancellationToken);
    }

    private static long WriteChannel(
        EventLogChannelQuery query,
        EventExportFormat format,
        Stream stream,
        CancellationToken cancellationToken) {

        if (format != EventExportFormat.Xml) {
            return WriteProjectedEvents(
                EventLogEngine.ReadChannel(query, cancellationToken),
                format,
                stream,
                cancellationToken);
        }

        EventLogChannelQuery xmlQuery = AsXml(EventLogQuerySnapshot.Copy(query));
        using var writer = new EventXmlWriter(stream);
        long count = WriteXmlEvents(
            EventLogEngine.ReadChannel(xmlQuery, cancellationToken), writer, cancellationToken);
        writer.Complete();
        return count;
    }

    private static long WriteStructured(
        EventLogStructuredQuery query,
        EventExportFormat format,
        Stream stream,
        CancellationToken cancellationToken) {

        if (format != EventExportFormat.Xml) {
            return WriteProjectedEvents(
                EventLogEngine.ReadStructured(
                    query,
                    cancellationToken),
                format,
                stream,
                cancellationToken);
        }

        EventLogStructuredQuery xmlQuery = AsXml(EventLogQuerySnapshot.Copy(query));
        using var writer = new EventXmlWriter(stream);
        long count = WriteXmlEvents(
            EventLogEngine.ReadStructured(xmlQuery, cancellationToken), writer, cancellationToken);
        writer.Complete();
        return count;
    }

    private static long WriteBatch(
        EventLogBatchQuery query,
        EventExportFormat format,
        Stream stream,
        CancellationToken cancellationToken) {

        EventLogBatchQuery effectiveQuery = format == EventExportFormat.Xml
            ? CopyAsXml(query)
            : query;
        IEnumerable<EventObject> events =
            EventLogBatchEngine.Read(effectiveQuery, cancellationToken);
        if (format != EventExportFormat.Xml) {
            return WriteProjectedEvents(
                events,
                format,
                stream,
                cancellationToken);
        }

        using var writer = new EventXmlWriter(stream);
        long count = WriteXmlEvents(events, writer, cancellationToken);
        writer.Complete();
        return count;
    }

    private static long WriteXmlEvents(
        IEnumerable<EventObject> events,
        EventXmlWriter writer,
        CancellationToken cancellationToken) {

        long count = 0;
        foreach (EventObject eventObject in events) {
            cancellationToken.ThrowIfCancellationRequested();
            writer.WriteXml(eventObject.XMLData);
            count++;
        }
        return count;
    }

    private static long WriteProjectedEvents(
        IEnumerable<EventObject> events,
        EventExportFormat format,
        Stream stream,
        CancellationToken cancellationToken) {

        long count = 0;
        using IEventExportWriter writer = CreateWriter(format, stream);
        foreach (EventObject eventObject in events) {
            cancellationToken.ThrowIfCancellationRequested();
            writer.Write(eventObject);
            count++;
        }
        writer.Complete();
        return count;
    }

    private static EventLogChannelQuery AsXml(EventLogChannelQuery copy) {
        copy.ReadMode = EventReadMode.RawXml;
        return copy;
    }

    private static EventLogFileQuery AsXml(EventLogFileQuery copy) {
        copy.ReadMode = EventReadMode.RawXml;
        return copy;
    }

    private static EventLogStructuredQuery AsXml(EventLogStructuredQuery copy) {
        copy.ReadMode = EventReadMode.RawXml;
        return copy;
    }

    internal static EventLogBatchQuery CopyAsXml(EventLogBatchQuery source) {
        var batches = new List<EventLogBatchQuery>(3);
        if (source.ChannelQueries.Count > 0) {
            batches.Add(EventLogBatchQuery.ForChannels(
                source.ChannelQueries.Select(static query => AsXml(EventLogQuerySnapshot.Copy(query)))));
        }
        if (source.FileQueries.Count > 0) {
            batches.Add(EventLogBatchQuery.ForFiles(
                source.FileQueries.Select(static query => AsXml(EventLogQuerySnapshot.Copy(query)))));
        }
        if (source.StructuredQueries.Count > 0) {
            batches.Add(EventLogBatchQuery.ForStructured(
                source.StructuredQueries.Select(static query => AsXml(EventLogQuerySnapshot.Copy(query)))));
        }
        if (batches.Count == 0) {
            throw new InvalidOperationException("No computer could be reached, so nothing was exported.");
        }
        EventLogBatchQuery copy = batches.Count == 1
            ? batches[0]
            : EventLogBatchQuery.Combine(batches);
        copy.MaxEvents = source.MaxEvents;
        copy.MaxConcurrency = source.MaxConcurrency;
        copy.ContinueOnError = source.ContinueOnError;
        copy.FailureHandler = source.FailureHandler;
        return copy;
    }

    private static IEventExportWriter CreateWriter(
        EventExportFormat format,
        Stream stream) {

        return format switch {
            EventExportFormat.Csv => new EventCsvWriter(stream),
            EventExportFormat.JsonLines => new EventJsonLinesWriter(stream),
            _ => throw new ArgumentOutOfRangeException(
                nameof(format),
                format,
                "Unsupported event export format.")
        };
    }

    private static string ResolveDestination(string outputPath) {
        if (string.IsNullOrWhiteSpace(outputPath)) {
            throw new ArgumentException("Output path cannot be null or empty.", nameof(outputPath));
        }
        return FileSystemPathIdentity.GetFullPath(
            outputPath.Trim().Trim('"', '\''));
    }

    private static void ValidateLocalNativeExportTarget(
        string? machineName) {

        if (EventLogTarget.IsLocalMachine(machineName)) {
            return;
        }

        throw new NotSupportedException(
            "Windows creates native EVTX exports on the computer that owns the remote event-log session, so a local atomic destination cannot be guaranteed. Run the EVTX export on the source computer, or export the remote query to XML, JSON Lines, or CSV.");
    }

    private static NotSupportedException CreateManagedFilterException(string source) => new(
        $"Windows writes EVTX files itself and can't apply the filter of this query to '{source}'. " +
        "Export to XML, JSON Lines, or CSV instead, or export the whole log and filter the saved file.");

    private static void ValidateDestinationDoesNotOverwriteSources(
        string destination,
        IEnumerable<EventLogStructuredQuerySource> sources) {

        foreach (EventLogStructuredQuerySource source in sources) {
            if (source.Kind != EventLogQuerySourceKind.File) {
                continue;
            }
            string sourcePath = FileSystemPathIdentity.GetFullPath(
                source.Source);
            if (FileSystemPathIdentity.IsSameFile(sourcePath, destination)) {
                throw new IOException(
                    "The export destination cannot overwrite a source event log.");
            }
        }
    }

    internal static string ComputeSha256(
        string path,
        CancellationToken cancellationToken) {

        using SHA256 sha256 = SHA256.Create();
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            1024 * 1024,
            FileOptions.SequentialScan);
        var buffer = new byte[1024 * 1024];
        while (true) {
            cancellationToken.ThrowIfCancellationRequested();
            int read = stream.Read(buffer, 0, buffer.Length);
            if (read == 0) {
                break;
            }
            sha256.TransformBlock(
                buffer,
                0,
                read,
                null,
                0);
        }
        cancellationToken.ThrowIfCancellationRequested();
        sha256.TransformFinalBlock(
            Array.Empty<byte>(),
            0,
            0);
        return BitConverter.ToString(sha256.Hash!)
            .Replace("-", string.Empty);
    }
}
