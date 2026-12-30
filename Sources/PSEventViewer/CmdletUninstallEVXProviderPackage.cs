using EventViewerX.Providers;

namespace PSEventViewer;

/// <summary>Removes a custom event provider that EventViewerX installed.</summary>
/// <para>Its files are kept, so that old events stay readable and the provider can be installed again. Use RemoveFiles when that history is no longer needed.</para>
/// <example>
///   <summary>Remove a provider but keep its old events readable</summary>
///   <code>Uninstall-EVXProviderPackage -ProviderName Contoso-Orders</code>
///   <para>The provider can no longer write events. Saved ones keep their messages.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md">New-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md">Install-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md">Test-EVXProviderDefinition</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md">Get-EVXProvider</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md">Custom provider guide</seealso>
[Cmdlet(
    VerbsLifecycle.Uninstall,
    "EVXProviderPackage",
    SupportsShouldProcess = true,
    ConfirmImpact = ConfirmImpact.High)]
[OutputType(typeof(EventProviderPackageUninstallResult))]
public sealed class CmdletUninstallEVXProviderPackage : PSCmdlet {
    /// <summary>
    /// <para>Name of an EventViewerX-managed provider.</para>
    /// </summary>
    [Parameter(
        Mandatory = true,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true,
        Position = 0)]
    [Alias("Name")]
    [ValidateNotNullOrEmpty]
    [ArgumentCompleter(typeof(ProviderNameCompleter))]
    public string ProviderName { get; set; } = string.Empty;

    /// <summary>
    /// <para>Delete retained packages and schemas after unregistering. Old EVTX messages may no longer render on this machine.</para>
    /// </summary>
    [Parameter]
    public SwitchParameter RemoveFiles { get; set; }

    /// <summary>Unregisters the provider and optionally removes retained files.</summary>
    protected override void ProcessRecord() {
        if (!ShouldProcess(
                ProviderName,
                RemoveFiles.IsPresent
                    ? "Unregister provider and remove retained schema files"
                    : "Unregister provider and retain schema files")) {
            return;
        }
        try {
            WriteObject(
                EventProviderPackageManager.Uninstall(
                    ProviderName,
                    RemoveFiles.IsPresent));
        } catch (Exception exception) {
            WriteError(new ErrorRecord(
                exception,
                "EVXProviderPackageUninstallFailed",
                exception is UnauthorizedAccessException
                    ? ErrorCategory.PermissionDenied
                    : ErrorCategory.InvalidOperation,
                ProviderName));
        }
    }
}
