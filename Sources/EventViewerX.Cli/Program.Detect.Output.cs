using System.Text;
using EventViewerX.Presentation;

namespace EventViewerX.Cli;

internal static partial class Program {
    /// <summary>Says why the exit code is 2. Without findings, nothing else in the output does.</summary>
    private static void WriteGaps(EventDetectionCoverage coverage, string? alreadyWritten) {
        foreach (string gap in EventConsoleViews.Gaps(coverage).Where(gap => gap != alreadyWritten)) {
            Console.Error.WriteLine("Incomplete: " + gap);
        }
    }

    /// <summary>Writes each finding as one line of JSON and returns whether every rule was evaluated completely.</summary>
    private static bool WriteFindings(IEnumerable<EventDetectionFinding> findings, string? path) {
        bool isComplete = true;
        if (string.IsNullOrWhiteSpace(path) || findings is IReadOnlyCollection<EventDetectionFinding>) {
            using StreamWriter? direct = CreateJsonLinesWriter(path);
            TextWriter output = direct ?? Console.Out;
            foreach (EventDetectionFinding finding in findings) {
                isComplete &= finding.Status == EventDetectionFindingStatus.Matched;
                output.WriteLine(EventAnalysisJson.Serialize(finding));
            }
            return isComplete;
        }
        // The rules run while this writes, so an interrupted run must not touch the findings of an earlier one. The
        // file itself is written again instead of replaced, which keeps its permissions.
        using FileStream complete = CreatePrivateTemporaryFile();
        using (var buffer = new StreamWriter(complete, new UTF8Encoding(false), bufferSize: 65536, leaveOpen: true)) {
            foreach (EventDetectionFinding finding in findings) {
                isComplete &= finding.Status == EventDetectionFindingStatus.Matched;
                buffer.WriteLine(EventAnalysisJson.Serialize(finding));
            }
        }
        complete.Position = 0;
        using StreamWriter writer = CreateJsonLinesWriter(path)!;
        complete.CopyTo(writer.BaseStream);
        return isComplete;
    }

    /// <summary>Creates a file in the temporary folder of the user that only the user can read. Closing it deletes it.</summary>
    private static FileStream CreatePrivateTemporaryFile() {
        var options = new FileStreamOptions {
            Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Options = FileOptions.DeleteOnClose
        };
        if (!OperatingSystem.IsWindows()) {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }
        return new FileStream(Path.Combine(Path.GetTempPath(), $"evx-{Guid.NewGuid():N}.tmp"), options);
    }
}
