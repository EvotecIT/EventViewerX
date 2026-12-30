using EventViewerX.Providers;
using System.Security.Cryptography.X509Certificates;

namespace PSEventViewer;

/// <summary>Builds a package with your own event provider from a JSON definition.</summary>
/// <para>Checks the definition, compiles the events and their messages in every language, and writes one .evxprovider file that Install-EVXProviderPackage installs on any computer. The package can be signed, and compared with an earlier version so that existing events stay readable.</para>
/// <para>No Windows SDK, compiler or generated code is needed.</para>
/// <example>
///   <summary>Build a provider package from a JSON definition</summary>
///   <code>New-EVXProviderPackage -DefinitionPath .\CustomProvider.definition.json -OutputPath .\Contoso.evxprovider</code>
///   <para>Creates one file that can be installed on any computer.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md">Install-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md">Uninstall-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md">Test-EVXProviderDefinition</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md">Get-EVXProvider</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md">Custom provider guide</seealso>
[Cmdlet(
    VerbsCommon.New,
    "EVXProviderPackage",
    SupportsShouldProcess = true)]
[OutputType(typeof(EventProviderPackageBuildResult))]
public sealed class CmdletNewEVXProviderPackage : PSCmdlet {
    /// <summary>
    /// <para>The definition as a hashtable or object.</para>
    /// </summary>
    [Parameter(
        Mandatory = true,
        ValueFromPipeline = true,
        Position = 0,
        ParameterSetName = "Definition")]
    [ValidateNotNull]
    public object Definition { get; set; } = null!;

    /// <summary>
    /// <para>UTF-8 provider definition JSON file.</para>
    /// </summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ParameterSetName = "DefinitionPath")]
    [ValidateNotNullOrEmpty]
    public string DefinitionPath { get; set; } = string.Empty;

    /// <summary>
    /// <para>Destination .evxprovider package path.</para>
    /// </summary>
    [Parameter(Mandatory = true, Position = 1)]
    [ValidateNotNullOrEmpty]
    public string OutputPath { get; set; } = string.Empty;

    /// <summary>
    /// <para>Earlier .evxprovider package or definition JSON used to prevent breaking schema changes.</para>
    /// </summary>
    [Parameter]
    public string BaselinePath { get; set; } = string.Empty;

    /// <summary>
    /// <para>RSA certificate with a private key used to sign package identity and file hashes.</para>
    /// </summary>
    [Parameter]
    public X509Certificate2? SigningCertificate { get; set; }

    /// <summary>
    /// <para>Thumbprint resolved from CurrentUser\My or LocalMachine\My for package signing.</para>
    /// </summary>
    [Parameter]
    public string CertificateThumbprint { get; set; } = string.Empty;

    /// <summary>
    /// <para>Replace an existing output package.</para>
    /// </summary>
    [Parameter]
    public SwitchParameter Force { get; set; }

    /// <summary>Builds the verified portable package.</summary>
    protected override void ProcessRecord() {
        string outputPath =
            FileSystemPathAttribute.Resolve(SessionState, OutputPath);
        string definitionPath = ParameterSetName == "DefinitionPath"
            ? FileSystemPathAttribute.Resolve(SessionState, DefinitionPath)
            : string.Empty;
        string baselinePath = string.IsNullOrWhiteSpace(BaselinePath)
            ? string.Empty
            : FileSystemPathAttribute.Resolve(SessionState, BaselinePath);
        new OutputFileGuard()
            .Input("-DefinitionPath", definitionPath)
            .Input("-BaselinePath", baselinePath)
            .Output("-OutputPath", outputPath)
            .Validate();
        if (!ShouldProcess(
                outputPath,
                "Compile custom event provider package")) {
            return;
        }
        try {
            EventProviderDefinition definition =
                ParameterSetName == "DefinitionPath"
                    ? EventProviderDefinitionJson.Load(definitionPath)
                    : PowerShellEventProviderDefinitionAdapter.Convert(
                        Definition,
                        WriteWarning);
            X509Certificate2? certificate =
                PowerShellCertificateResolver.Resolve(
                    SigningCertificate,
                    CertificateThumbprint);
            WriteObject(
                EventProviderPackageBuilder.Build(
                    definition,
                    outputPath,
                    new EventProviderPackageBuildOptions {
                        BaselinePath = baselinePath,
                        Overwrite = Force.IsPresent,
                        SigningCertificate = certificate
                    }));
        } catch (Exception exception) {
            WriteError(new ErrorRecord(
                exception,
                "EVXProviderPackageBuildFailed",
                ErrorCategory.InvalidData,
                outputPath));
        }
    }
}
