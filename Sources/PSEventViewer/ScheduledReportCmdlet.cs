using System.IO;
using System.Reflection;

namespace PSEventViewer;

/// <summary>Explains problems with scheduled reports the same way in every command.</summary>
public abstract class ScheduledReportCmdlet : AsyncPSCmdlet {
    private protected ScheduledReportManager Manager { get; } = new();

    /// <summary>Reports a problem with one report, so that the command can go on with the next one.</summary>
    private protected void WriteProblem(string name, Exception exception) {
        bool needsAdministrator = exception is UnauthorizedAccessException && !CollectorSubscriptionManager.IsAdministrator();
        ErrorCategory category = exception is FileNotFoundException ? ErrorCategory.ObjectNotFound
            : exception is UnauthorizedAccessException ? ErrorCategory.PermissionDenied : ErrorCategory.InvalidOperation;
        WriteError(new ErrorRecord(exception, "EVXReportFailed", category, name) {
            ErrorDetails = new ErrorDetails(needsAdministrator ? "Run PowerShell as administrator to use scheduled reports." : exception.Message)
        });
    }

    private protected static bool IsProblem(Exception exception) => exception is not (OperationCanceledException or PipelineStoppedException);

    /// <summary>Returns the folder with the module file, which the scheduled task loads.</summary>
    private protected string FindModuleFolder() {
        foreach (string? start in new[] { Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), MyInvocation.MyCommand.Module?.ModuleBase }) {
            for (DirectoryInfo? folder = string.IsNullOrEmpty(start) ? null : new DirectoryInfo(start!); folder != null; folder = folder.Parent) {
                if (File.Exists(Path.Combine(folder.FullName, "PSEventViewer.psd1"))) { return folder.FullName; }
            }
        }
        throw new FileNotFoundException("The file PSEventViewer.psd1 of this module wasn't found, and the scheduled task needs it. Install the module with 'Install-Module PSEventViewer -Scope AllUsers'.");
    }
}
