using EventViewerX.Providers;

namespace EventViewerX.Presentation;

internal static partial class ResultViews {
    private static void AddProviders() {
        Add(static () => new ResultView<EventProviderMetadataSnapshot>("Event provider")
            .Text("Provider", x => x.Name, wide: true)
            .Number("Events", static x => NotZero(x.Events.Count))
            .Number("Tasks", static x => NotZero(x.Tasks.Count))
            .Number("Keywords", static x => NotZero(x.Keywords.Count))
            .Text("Logs", static x => x.LogLinks.Select(static link => link.LogName), wide: true)
            .Detail("Id", static x => x.Id)
            .Detail("Message file", static x => x.MessageFilePath)
            .Detail("Resource file", static x => x.ResourceFilePath)
            .Detail("Help", static x => x.HelpLink)
            .Section("Events", static x => x.Events)
            .Because(static x => x.Diagnostics, "Not read"));
        Add(static () => new ResultView<EventProviderEventMetadataSnapshot>("Provider event")
            .Text("Id", static x => EventViewText.Number(x.Id))
            .Text("Version", static x => EventViewText.Number(x.Version))
            .Text("Level", static x => x.Level switch { 1 => "Critical", 2 => "Error", 3 => "Warning", 4 or 0 => "Information", 5 => "Verbose", null => string.Empty, _ => EventViewText.Number(x.Level.Value) })
            .Text("Log", static x => EventViewText.Provider(x.LogName))
            .Text("Message", x => x.Description, wide: true));
        Add(static () => new ResultView<EventProviderCatalogResult>("Event provider")
            .Text("Provider", x => x.ProviderName, wide: true)
            .Verdict("Result", static x => ResultState.Of(x.Success, "Read", "Failed"))
            .Text("Logs", static x => x.Provider?.LogLinks.Select(static link => link.LogName), wide: true)
            .Text("Error", static x => x.Exception?.Message, wide: true));
        Add(static () => new ResultView<EventProviderValidationResult>("Provider definition").AsList()
            .Verdict("Result", static x => ResultState.Of(x.IsValid, "Valid", "Not valid"))
            .Counting(static x => new ResultProblem[] { new(ResultTone.Bad, x.Errors.Count, "error"), new(ResultTone.Warning, x.Warnings.Count, "warning") })
            .Section("Issues", static x => x.Issues.OrderByDescending(static issue => issue.Severity)));
        Add(static () => new ResultView<EventProviderValidationIssue>("Issue")
            .State("Severity", static x => x.Severity == EventProviderValidationSeverity.Error ? ResultState.Bad("Error") : ResultState.Warning("Warning"))
            .Text("Where", x => x.Path)
            .Text("Message", x => x.Message, wide: true)
            .Text("Code", x => x.Code));
        Add(static () => new ResultView<EventProviderPackage>("Provider package").AsList()
            .Text("Provider", static x => x.Manifest.ProviderName, wide: true)
            .Text("Version", static x => x.Manifest.PackageVersion)
            .Verdict("Signature", static x => Signed(x.IsSigned))
            .Text("Path", x => x.Path, wide: true)
            .Detail("Signer", static x => x.SignerCertificate?.Subject)
            .Detail("Provider id", static x => x.Manifest.ProviderId)
            .Detail("SHA-256", static x => x.PackageSha256));
        Add(static () => new ResultView<InstalledEventProviderPackage>("Installed provider")
            .Text("Provider", x => x.ProviderName, wide: true)
            .Verdict("State", static x => x.IsActive && x.IsRegistered ? ResultState.Good("Active") : x.IsRegistered ? ResultState.Warning("Not active") : ResultState.Bad("Not registered"))
            .Text("Version", x => x.PackageVersion)
            .State("Signature", static x => Signed(x.IsSigned))
            .Time("Installed", static x => x.InstalledAtUtc)
            .Text("Logs", x => x.Channels, wide: true)
            .Detail("Path", static x => x.InstallPath)
            .Detail("SHA-256", static x => x.PackageSha256));
        Add(static () => new ResultView<EventProviderPackageBuildResult>("Provider package").AsList()
            .Text("Provider", x => x.ProviderName, wide: true)
            .Text("Version", x => x.PackageVersion)
            .Verdict("Result", static x => x.Warnings.Count > 0 ? ResultState.Warning("Built with warnings") : ResultState.Good("Built"))
            .State("Signature", static x => Signed(x.IsSigned))
            .Text("Path", x => x.OutputPath, wide: true)
            .Detail("SHA-256", static x => x.PackageSha256)
            .Section("Warnings", static x => x.Warnings));
        Add(static () => new ResultView<EventProviderPackageInstallResult>("Provider package").AsList()
            .Text("Provider", x => x.ProviderName, wide: true)
            .Verdict("Result", static x => x.Status == EventProviderPackageInstallStatus.Unchanged ? ResultState.Quiet("No change needed") : ResultState.Good(x.Status.ToString()))
            .Text("Version", x => x.PackageVersion)
            .Text("Before", x => x.PreviousVersion)
            .State("Signature", static x => Signed(x.IsSigned))
            .Text("Logs", x => x.Channels, wide: true)
            .Detail("Path", static x => x.InstallPath));
        Add(static () => new ResultView<EventProviderPackageUninstallResult>("Provider package").AsList()
            .Text("Provider", x => x.ProviderName, wide: true)
            .Verdict("Result", static x => x.FileRemovalPendingReboot ? ResultState.Warning("Removed after restart") : ResultState.Good("Removed"))
            .Text("Version", x => x.PackageVersion)
            .Text("Files removed", static x => x.FilesRemoved));
        Add(static () => new ResultView<ManifestEventWriteResult>("Written event").AsList()
            .Verdict("Result", static x => !x.Success ? ResultState.Bad("Failed") : x.HasListener ? ResultState.Good("Written") : ResultState.Warning("No log listens"))
            .Text("Provider", static x => x.Definition.ProviderName, wide: true)
            .Text("Event", static x => EventViewText.Number(x.Definition.Id))
            .Text("Log", static x => x.Definition.LogName)
            .Text("Values", static x => x.PayloadCount)
            .Detail("Windows error", static x => x.Success ? null : new System.ComponentModel.Win32Exception((int)x.NativeStatus).Message));
    }

    private static ResultState Signed(bool signed) => signed ? ResultState.Good("Signed") : ResultState.Quiet("Not signed");
}
