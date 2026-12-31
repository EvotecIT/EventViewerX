using System.Globalization;
using System.Text.RegularExpressions;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Names, saves and deletes the files of one scheduled report.</summary>
internal sealed class ScheduledReportFiles {
    private const string TimeFormat = "yyyy-MM-dd HHmmss";
    private readonly string _workFolder;
    private readonly string _baseName;
    private int _folders;

    internal ScheduledReportFiles(string workFolder, string reportName, DateTime localTime, bool isTest) {
        _workFolder = workFolder;
        _baseName = reportName + " " + localTime.ToString(TimeFormat, CultureInfo.InvariantCulture) + (isTest ? " test" : string.Empty);
    }

    /// <summary>Creates the files in the protected folder. The email and the folder can need different events, so each call has its own files.</summary>
    internal IReadOnlyDictionary<ScheduledReportFormat, string> Render(EventReport report, IEnumerable<ScheduledReportFormat> formats) {
        string folder = Path.Combine(_workFolder, (++_folders).ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        var files = new Dictionary<ScheduledReportFormat, string>();
        foreach (ScheduledReportFormat format in formats.Distinct()) {
            string path = Path.Combine(folder, _baseName + Extension(format));
            files[format] = format == ScheduledReportFormat.Html ? EventReportHtmlRenderer.Save(report, path) : EventReportExcelRenderer.Save(report, path);
        }
        return files;
    }

    /// <summary>Copies a finished file to the folder. Nobody can open half a report, because it gets its name last.</summary>
    internal static string Publish(string file, string folder) {
        Directory.CreateDirectory(folder);
        string destination = Path.Combine(folder, Path.GetFileName(file)), temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try {
            File.Copy(file, temporary, overwrite: false);
            File.Move(temporary, destination);
        } catch {
            try { File.Delete(temporary); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return destination;
    }

    /// <summary>Web address of a saved file.</summary>
    internal static Uri GetUrl(string folderUrl, string file) => new(folderUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(Path.GetFileName(file)));

    /// <summary>Deletes old files that this report created. Other files, folders and links stay, whatever they are called. Returns why files couldn't be deleted.</summary>
    internal static IReadOnlyList<string> DeleteOld(string folder, string reportName, int keepDays, DateTime localNow) {
        var problems = new List<string>();
        if (keepDays <= 0) { return problems; }
        var pattern = new Regex(@"\A" + Regex.Escape(reportName) + @" (?<time>\d{4}-\d{2}-\d{2} \d{6})(?: test)?\.(?:html|xlsx)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        foreach (FileInfo file in new DirectoryInfo(folder).GetFiles()) {
            Match match = pattern.Match(file.Name);
            if (match.Success && (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                DateTime.TryParseExact(match.Groups["time"].Value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime created) &&
                created < localNow.AddDays(-keepDays)) {
                try {
                    file.Delete();
                } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                    // One file that is open must not keep the others.
                    problems.Add(exception.Message);
                }
            }
        }
        return problems;
    }

    private static string Extension(ScheduledReportFormat format) => format == ScheduledReportFormat.Html ? ".html" : ".xlsx";
}
