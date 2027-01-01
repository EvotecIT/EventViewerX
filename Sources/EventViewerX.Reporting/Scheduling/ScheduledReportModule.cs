namespace EventViewerX.Reporting.Scheduling;

/// <summary>Finds the module that the scheduled task loads, and refuses one that a normal user could change.</summary>
internal static class ScheduledReportModule {
    private const string ModuleName = "PSEventViewer";
    private const string Manifest = ModuleName + ".psd1";

    /// <summary>
    /// Returns what the task imports. A version folder of an installed module is replaced by the folder above it, so that
    /// the report goes on after an update.
    /// </summary>
    internal static string GetImportPath(string moduleFolder) {
        string folder = Path.GetFullPath(moduleFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? parent = Path.GetDirectoryName(folder);
        return Version.TryParse(Path.GetFileName(folder), out _) && string.Equals(Path.GetFileName(parent), ModuleName, StringComparison.OrdinalIgnoreCase)
            ? parent!
            : Path.Combine(folder, Manifest);
    }

    internal static void RequireSafe(string moduleFolder) {
        string name = string.Equals(Path.GetFileName(Path.GetDirectoryName(moduleFolder)), ScheduledReportMailozaurr.ModuleName, StringComparison.OrdinalIgnoreCase)
            ? ScheduledReportMailozaurr.ModuleName : ModuleName;
        string path = GetImportPath(moduleFolder);
        string folder = path.EndsWith(Manifest, StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(path)! : path;
        if (AdministratorOnlyAccess.FindTreeWeakness(folder) is { } weakness) {
            throw new UnauthorizedAccessException(
                $"The report would run with high rights, but the module {name} isn't protected: {weakness} " +
                $"Run PowerShell as administrator, install it for the whole computer with 'Install-Module {name} -Scope AllUsers', start a new PowerShell window and register the report there.");
        }
    }
}
