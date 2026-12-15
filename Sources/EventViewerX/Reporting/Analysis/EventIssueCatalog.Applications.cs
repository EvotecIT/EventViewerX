using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

internal static partial class EventIssueCatalog {
    private const string ApplicationArea = "Applications";

    private static readonly string[] CrashModule = { "ModuleName", "FaultingModuleName", "NoNameA3" };
    private static readonly string[] CrashCode = { "ExceptionCode", "NoNameA6" };
    private static readonly string[] ApplicationVersion = { "ApplicationVersion", "AppVersion", "NoNameA1" };

    private static IEnumerable<EventIssueDefinition> ApplicationRules() {
        yield return Problem("application-crash", ApplicationArea, "Application Error", new[] { 1000 }, DescribeCrash)
            .Related(".NET Runtime", 1026).Within(TimeSpan.FromMinutes(1))
            .GroupBy("ApplicationName", "AppName", "NoNameA0", "Data")
            .NameBy(CrashedApplication);

        yield return Problem("application-hang", ApplicationArea, "Application Hang", new[] { 1002 }, (events, text) => {
            string application = events.Subject ?? "An application";
            text.Title = $"{application} stopped responding {events.Times}{events.OnComputers}";
            text.Severity = events.Count >= 10 || events.Computers.Count >= 5 ? EventDetectionSeverity.Medium : EventDetectionSeverity.Low;
            text.Impact = "People using it had to wait or close it, and may have lost unsaved work.";
            text.Fact("Version", events.Summary(ApplicationVersion));
            text.Fact("Path", events.Summary(new[] { "ApplicationPath", "ExeFileName", "NoNameA5" }, maximum: 2));
            text.Step("Ask what people were doing at the time. A slow network share, printer or add-in is a common reason an application waits.");
            text.Step("Update the application, then try it with add-ins turned off.");
        }).GroupBy("ApplicationName", "AppName", "NoNameA0").NameBy(FileName);
    }

    private static void DescribeCrash(EventIssueContext events, EventIssueText text) {
        string application = events.Subject ?? "An application";
        text.Title = $"{application} crashed {events.Times}{events.OnComputers}";
        text.Severity = events.Count >= 10 || events.Computers.Count >= 5 ? EventDetectionSeverity.High
            : events.Count >= 3 ? EventDetectionSeverity.Medium
            : EventDetectionSeverity.Low;
        text.Impact = "It closes without warning, so people can lose unsaved work or a background task stops running.";

        string? module = events.Common(CrashModule) is { } path ? FileName(path) : null;
        string? meaning = ExceptionMeaning(events.Common(CrashCode));
        string? managed = events.Rows.Concat(events.RelatedRows).Select(ManagedException).FirstOrDefault(static name => name != null);
        // msedge.dll belongs to msedge.exe, so it is the application itself and not an add-in.
        bool own = module != null && string.Equals(Path.GetFileNameWithoutExtension(module), Path.GetFileNameWithoutExtension(application), StringComparison.OrdinalIgnoreCase);
        bool windows = module != null && IsWindowsRuntimeModule(module);
        string because = meaning == null ? "." : ": " + meaning + ".";
        if (managed != null) {
            text.LikelyCause = $"The application didn't handle a .NET error ({managed}). That is a fault in the application or its configuration.";
        } else if (own) {
            text.LikelyCause = "The fault is in the application itself" + because;
        } else if (windows) {
            text.LikelyCause = (meaning == null ? "Windows ended the application" : Capitalize(meaning)) +
                $". {module} is only where Windows noticed it, so it doesn't name the component at fault.";
        } else if (module != null) {
            text.LikelyCause = $"The fault is in {module}, a component loaded into the application{because}";
        }

        text.Fact("Faulting module", events.Summary(CrashModule, FileName));
        text.Fact("Exception", events.Summary(CrashCode, static value => ExceptionMeaning(value) is { } known ? value + ", " + known : value));
        text.Fact("Application version", events.Summary(ApplicationVersion));
        text.Fact("Path", events.Summary(new[] { "ApplicationPath", "AppPath", "NoNameA10" }, maximum: 2));
        if (events.RelatedRows.Count > 0) {
            text.Fact("Matching .NET errors", Number(events.RelatedRows.Count));
        }

        bool component = module != null && !own && !windows && managed == null;
        if (managed != null) {
            text.Step("Open the matching .NET error in the events. It names the call that failed, which shows what the application was trying to reach or do.");
        } else if (component) {
            text.Step($"Find the product that owns {module}, then update it or turn it off to see whether the crashes stop.");
        }
        text.Step(events.Values(ApplicationVersion).Count > 1
            ? "Bring every computer to the same, current version; the crashes cover more than one."
            : $"Check for an update to {application}.");
        if (managed == null && !component) {
            text.Step("Start it without add-ins or extensions to see whether the crashes stop.");
        }
        text.Step("If it keeps crashing, collect a crash dump and send it to the vendor with the module and exception.");
    }

    // .NET Runtime 1026 carries one text block that starts with the application's name.
    private static string CrashedApplication(string value) => TextAfter(value, "Application:", '\r', '\n') is { } name
        ? FileName(name)
        : FileName(value);

    private static string? ManagedException(EventReportRow row) => TextAfter(Field(row, "NoNameA0", "Data"), "Exception Info:", '\r', '\n', ':');

    private static string? TextAfter(string? value, string label, params char[] terminators) {
        int start = value?.IndexOf(label, StringComparison.OrdinalIgnoreCase) ?? -1;
        if (start < 0) {
            return null;
        }
        string rest = value!.Substring(start + label.Length).TrimStart();
        int end = rest.IndexOfAny(terminators);
        string text = (end < 0 ? rest : rest.Substring(0, end)).Trim();
        return text.Length == 0 ? null : text;
    }

    private static bool IsWindowsRuntimeModule(string module) => module.ToLowerInvariant() is
        "ntdll.dll" or "kernelbase.dll" or "kernel32.dll" or "ucrtbase.dll" or "msvcrt.dll" or "clr.dll" or "coreclr.dll" or "unknown";

    private static string? ExceptionMeaning(string? code) => NormalizeHex(code) switch {
        "c0000005" => "it used memory it had no access to",
        "c0000374" => "its memory was corrupted",
        "c0000409" => "it stopped itself after detecting an unrecoverable error",
        "c00000fd" => "it ran out of stack space",
        "c0000017" => "it ran out of memory",
        "c0000094" => "it divided by zero",
        "c000001d" => "it ran an instruction the processor doesn't support",
        "c0000006" => "it couldn't read a file it had loaded, usually because a disk or network share went away",
        "e0434352" => "it didn't handle a .NET error",
        "e06d7363" => "it didn't handle an internal C++ error",
        "80000003" => "it hit a deliberate stop in its own code",
        _ => null
    };
}
