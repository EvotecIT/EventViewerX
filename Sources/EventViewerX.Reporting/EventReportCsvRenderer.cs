using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using OfficeIMO.Csv;

namespace EventViewerX.Reporting;

/// <summary>Writes homogeneous typed CSV files and deterministic multi-schema ZIP bundles.</summary>
public static partial class EventReportCsvRenderer {
    /// <summary>Fails when a report with that many sections can't be saved there. Returns whether the file is a bundle.</summary>
    internal static bool ValidatePath(string path, int sections = 1) {
        if (string.IsNullOrWhiteSpace(path)) {
            throw new ArgumentException("Output path cannot be empty.", nameof(path));
        }
        string extension = Path.GetExtension(path);
        bool bundle = string.Equals(extension, ".zip", StringComparison.OrdinalIgnoreCase);
        if (!bundle && !string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase)) {
            throw new ArgumentException("CsvPath must end in .csv for one schema or .zip for a report bundle.", nameof(path));
        }
        if (sections > 1 && !bundle) {
            throw new ArgumentException(
                "Reports with multiple typed schemas require a .zip CsvPath. Each definition is written to its own CSV file.",
                nameof(path));
        }
        return bundle;
    }

    /// <summary>
    /// Saves one homogeneous section as CSV, or saves multiple typed sections as a ZIP bundle.
    /// A multi-section report requires a .zip destination so unrelated schemas never share one table.
    /// A single CSV also writes path + ".metadata.json" with coverage, completion evidence, and the CSV SHA-256.
    /// </summary>
    public static string Save(
        EventReport report,
        string path,
        EventReportCsvOptions? options = null) {

        if (report == null) {
            throw new ArgumentNullException(nameof(report));
        }
        bool bundle = ValidatePath(path, report.Sections.Count);
        options ??= new EventReportCsvOptions();
        string fullPath = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory)) {
            Directory.CreateDirectory(directory!);
        }
        return bundle
            ? SaveBundle(report, fullPath, options)
            : SaveSingle(report, fullPath, options);
    }

    private static string SaveSingle(
        EventReport report,
        string fullPath,
        EventReportCsvOptions options) {

        string temporaryPath = CreateTemporaryPath(fullPath);
        string metadataPath = fullPath + ".metadata.json";
        string temporaryMetadataPath = CreateTemporaryPath(metadataPath);
        try {
            using (CsvRowWriter writer = CsvDocument.CreateWriter(
                       temporaryPath,
                       options.CreateWriterOptions())) {
                // Without results there are no columns either. The metadata file still says what was checked.
                if (report.Sections.Count > 0) { WriteSection(writer, report.Sections[0]); }
            }
            WriteSingleMetadata(report, temporaryPath, fullPath, temporaryMetadataPath);
            FilePublication.PromotePair(temporaryPath, fullPath, temporaryMetadataPath, metadataPath);
            return fullPath;
        } finally {
            TryDelete(temporaryPath);
            TryDelete(temporaryMetadataPath);
        }
    }

    private static string SaveBundle(
        EventReport report,
        string fullPath,
        EventReportCsvOptions options) {

        string temporaryPath = CreateTemporaryPath(fullPath);
        try {
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (options.IncludeProvenance &&
                report.Sections.Any(static section => section.Kind != EventReportSectionKind.Generic)) {
                usedNames.Add("event-provenance.csv");
            }
            if (options.IncludeCoverage) {
                usedNames.Add("coverage.csv");
            }
            var sectionFiles = new List<(EventReportSection Section, string FileName)>();
            foreach (EventReportSection section in report.Sections) {
                string fileName = CreateUniqueFileName(section.Name, usedNames);
                sectionFiles.Add((section, fileName));
            }
            using (FileStream stream = new(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.ReadWrite,
                       FileShare.None))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false)) {
                foreach ((EventReportSection section, string fileName) in sectionFiles) {
                    WriteEntry(archive, fileName, writer => WriteSection(writer, section), options);
                }
                if (options.IncludeProvenance &&
                    report.Sections.Any(static section => section.Kind != EventReportSectionKind.Generic)) {
                    WriteDictionaries(
                        archive,
                        "event-provenance.csv",
                        EventReportTableProjection.ProjectProvenance(report.Rows),
                        new[] {
                            "Time Created", "Type", "Event ID", "Level", "Source Computer",
                            "Source Log", "Provider", "Record ID", "Message", "Raw Values", "Container Log",
                            "Collector Computer"
                        },
                        options);
                }
                if (options.IncludeCoverage) {
                    List<Dictionary<string, object?>> coverage = report.Coverage
                        .Select(static item => new Dictionary<string, object?> {
                            ["Succeeded"] = item.Succeeded,
                            ["Status"] = item.Status,
                            ["Machine Name"] = item.MachineName,
                            ["Log Name"] = item.LogName,
                            ["Detail"] = item.Detail
                        })
                        .ToList();
                    WriteDictionaries(
                        archive,
                        "coverage.csv",
                        coverage,
                        new[] { "Succeeded", "Status", "Machine Name", "Log Name", "Detail" },
                        options);
                }
                ZipArchiveEntry manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                using Stream manifestStream = manifestEntry.Open();
                using var manifestWriter = new StreamWriter(
                    manifestStream,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                manifestWriter.Write(JsonSerializer.Serialize(new EventCsvManifest {
                    Title = report.Title,
                    GeneratedAt = report.GeneratedAt,
                    QueryDurationMilliseconds = report.QueryDuration.TotalMilliseconds,
                    EventCount = report.Rows.Count,
                    EventsScanned = report.EventsScanned,
                    ScanLimitReached = report.ScanLimitReached,
                    CompletenessDiagnostic = report.CompletenessDiagnostic,
                    Summary = EventReportSummary.Create(report),
                    Sections = sectionFiles.Select(static item => new EventCsvSectionManifest {
                        Name = item.Section.Name,
                        DisplayName = item.Section.DisplayName,
                        Kind = item.Section.Kind.ToString(),
                        RowCount = item.Section.Rows.Count,
                        FileName = item.FileName
                    })
                }, EventReportingJsonContext.Default.EventCsvManifest));
            }
            FilePublication.Promote(temporaryPath, fullPath, overwrite: true);
            return fullPath;
        } finally {
            TryDelete(temporaryPath);
        }
    }

    private static void WriteSection(CsvRowWriter writer, EventReportSection section) {
        IReadOnlyDictionary<string, string> displayNames =
            EventReportTableProjection.CreateUniqueDisplayNames(section.Columns);
        EventReportColumn[] rawColumns = section.Columns.Where(column => section.Rows.Any(row =>
            row.NormalizedValues.TryGetValue(column.Name, out EventNormalizedValue? value) &&
            value.Outcome != EventNormalizationOutcome.Unchanged)).ToArray();
        var usedHeaders = new HashSet<string>(displayNames.Values, StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, string> rawHeaders = rawColumns.ToDictionary(
            static column => column.Name,
            column => CreateUniqueHeader(displayNames[column.Name] + " Raw", usedHeaders),
            StringComparer.OrdinalIgnoreCase);
        // Your own definition has only the fields it names. Without the time nobody knows when something happened.
        bool addsTime = section.Kind == EventReportSectionKind.Custom && !section.Columns.Any(static column =>
            column.Aliases.Append(column.Name).Contains(nameof(EventReportRow.TimeCreated), StringComparer.OrdinalIgnoreCase));
        string[] time = addsTime ? new[] { CreateUniqueHeader("Time Created", usedHeaders) } : Array.Empty<string>();
        string[] headers = time.Concat(section.Columns.Select(column => displayNames[column.Name]))
            .Concat(rawColumns.Select(column => rawHeaders[column.Name]))
            .ToArray();
        // One row at a time, so the file does not need a second copy of the report in memory.
        writer.WriteRows(headers, section.Rows.Select(row => {
            Dictionary<string, object?> projected = EventReportTableProjection.ProjectRow(section, row);
            return (addsTime ? new object?[] { row.TimeCreated } : Array.Empty<object?>())
                .Concat(section.Columns.Select(column => projected[column.Name]))
                .Concat(rawColumns.Select(column => row.Values.TryGetValue(column.Name, out object? raw) ? raw : null))
                .ToArray();
        }));
    }

    private static string CreateUniqueHeader(string requested, ISet<string> usedHeaders) {
        string candidate = requested;
        int suffix = 2;
        while (!usedHeaders.Add(candidate)) {
            candidate = requested + " (" + suffix.ToString(CultureInfo.InvariantCulture) + ")";
            suffix++;
        }
        return candidate;
    }

    private static void WriteDictionaries(
        ZipArchive archive,
        string fileName,
        IReadOnlyList<Dictionary<string, object?>> rows,
        IReadOnlyList<string> columns,
        EventReportCsvOptions options) {

        WriteEntry(archive, fileName, writer => writer.WriteRows(
            columns,
            rows.Select(row => columns
                .Select(column => row.TryGetValue(column, out object? value) ? value : null)
                .ToArray())), options);
    }

    private static void WriteEntry(
        ZipArchive archive,
        string fileName,
        Action<CsvRowWriter> write,
        EventReportCsvOptions options) {

        ZipArchiveEntry entry = archive.CreateEntry(fileName, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        using var textWriter = new StreamWriter(
            stream,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            64 * 1024,
            leaveOpen: false);
        CsvWriterOptions writerOptions = options.CreateWriterOptions();
        writerOptions.LeaveOpen = true;
        using CsvRowWriter csvWriter = CsvDocument.CreateWriter(textWriter, writerOptions);
        write(csvWriter);
    }

    private static string CreateUniqueFileName(string name, ISet<string> usedNames) {
        string clean = new string((string.IsNullOrWhiteSpace(name) ? "events" : name.Trim())
            .Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '-' : character)
            .ToArray()).Trim(' ', '.', '-');
        if (clean.Length == 0) {
            clean = "events";
        }
        string candidate = clean + ".csv";
        int suffix = 2;
        while (!usedNames.Add(candidate)) {
            candidate = clean + "-" + suffix.ToString(CultureInfo.InvariantCulture) + ".csv";
            suffix++;
        }
        return candidate;
    }

    private static string CreateTemporaryPath(string destination) =>
        Path.Combine(
            Path.GetDirectoryName(destination) ?? Directory.GetCurrentDirectory(),
            "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");

    private static void TryDelete(string path) {
        try {
            if (File.Exists(path)) {
                File.Delete(path);
            }
        } catch (IOException) {
        } catch (UnauthorizedAccessException) {
        }
    }
}
