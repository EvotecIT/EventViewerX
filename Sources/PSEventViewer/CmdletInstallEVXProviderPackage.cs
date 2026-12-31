using EventViewerX.Providers;

namespace PSEventViewer;

/// <summary>Installs or updates a custom event provider from a package file.</summary>
/// <para>Checks the hashes and the signature of the package before anything is changed, then registers the provider with Windows and checks that it works. When that fails, the previous version is put back.</para>
/// <para>The computer needs no Windows SDK, compiler or build tools.</para>
/// <example>
///   <summary>See what a package would install</summary>
///   <code>Install-EVXProviderPackage -Path .\Contoso.evxprovider -WhatIf</code>
///   <para>Shows the provider, its version and who signed the package.</para>
/// </example>
/// <example>
///   <summary>Install a package that a known certificate signed</summary>
///   <code>Install-EVXProviderPackage -Path .\Contoso.evxprovider -TrustMode RequireTrustedSignature -TrustedSignerThumbprint $thumbprint</code>
///   <para>Refuses packages without a valid signature of that certificate.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md">New-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md">Uninstall-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md">Test-EVXProviderDefinition</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md">Get-EVXProvider</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md">Custom provider guide</seealso>
[Cmdlet(
    VerbsLifecycle.Install,
    "EVXProviderPackage",
    SupportsShouldProcess = true,
    ConfirmImpact = ConfirmImpact.High)]
[OutputType(typeof(EventProviderPackageInstallResult))]
public sealed class CmdletInstallEVXProviderPackage : PSCmdlet {
    /// <summary>
    /// <para>Portable .evxprovider package path.</para>
    /// </summary>
    [Parameter(
        Mandatory = true,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true,
        Position = 0)]
    [Alias("FullName", "OutputPath", "PackagePath")]
    [ValidateNotNullOrEmpty]
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// <para>Package trust policy. The default, AllowUnsigned, accepts packages without a signature. RequireTrustedSignature requires an exact configured signer thumbprint when pins are supplied; otherwise it requires a Windows-trusted certificate with the Code Signing EKU.</para>
    /// </summary>
    [Parameter]
    public EventProviderPackageTrustMode TrustMode { get; set; } =
        EventProviderPackageTrustMode.AllowUnsigned;

    /// <summary>
    /// <para>Optional exact signer-thumbprint allowlist for RequireTrustedSignature. When supplied, certificates that do not match a pin are rejected even when Windows trusts their chain.</para>
    /// </summary>
    [Parameter]
    public string[] TrustedSignerThumbprint { get; set; } =
        Array.Empty<string>();

    /// <summary>
    /// <para>Allow a compatible lower package version to replace the active version.</para>
    /// </summary>
    [Parameter]
    public SwitchParameter AllowDowngrade { get; set; }

    /// <summary>
    /// <para>Replaces an installed package that has the same version but other content. A new version number is the better way.</para>
    /// </summary>
    [Parameter]
    public SwitchParameter AllowSameVersionReplacement { get; set; }

    /// <summary>Installs the package transactionally.</summary>
    protected override void ProcessRecord() {
        string path =
            FileSystemPathAttribute.Resolve(SessionState, Path);
        string action;
        FileStream? unchanged = null;
        try {
            // Nobody can replace the file between the question and the installation.
            unchanged = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using EventProviderPackage package = EventProviderPackageReader.Open(path);
            string signer = package.SignerCertificate == null ? "not signed" : $"signed by {package.SignerCertificate.Subject}, {package.SignerCertificate.Thumbprint}";
            action = $"Install event provider {package.Manifest.ProviderName} {package.Manifest.PackageVersion} ({signer})";
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            unchanged?.Dispose();
            WriteError(new ErrorRecord(exception, "EVXProviderPackageReadFailed",
                exception is FileNotFoundException or DirectoryNotFoundException ? ErrorCategory.ObjectNotFound : ErrorCategory.InvalidData, path));
            return;
        }
        using FileStream hold = unchanged;
        if (!ShouldProcess(path, action)) {
            return;
        }
        try {
            WriteObject(
                EventProviderPackageManager.Install(
                    path,
                    new EventProviderPackageInstallOptions {
                        TrustMode = TrustMode,
                        TrustedSignerThumbprints =
                            TrustedSignerThumbprint,
                        AllowDowngrade =
                            AllowDowngrade.IsPresent,
                        AllowSameVersionReplacement =
                            AllowSameVersionReplacement.IsPresent
                    }));
        } catch (Exception exception) {
            WriteError(new ErrorRecord(
                exception,
                "EVXProviderPackageInstallFailed",
                exception is UnauthorizedAccessException
                    ? ErrorCategory.PermissionDenied
                    : ErrorCategory.InvalidOperation,
                path));
        }
    }
}
