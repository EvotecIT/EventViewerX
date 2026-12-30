using EventViewerX.Providers;

namespace PSEventViewer;

/// <summary>Checks the definition of a custom event provider.</summary>
/// <para>Finds mistakes in names, channels, events, fields, translations and Windows limits. Nothing is built or installed. Whether a new version fits an installed one is checked when its package is installed.</para>
/// <example>
///   <summary>Check a definition before building it</summary>
///   <code>(Test-EVXProviderDefinition -Path .\CustomProvider.definition.json).Issues</code>
///   <para>Lists every error and warning with its place in the file.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md">New-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md">Install-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md">Uninstall-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md">Get-EVXProvider</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md">Custom provider guide</seealso>
[Cmdlet(VerbsDiagnostic.Test, "EVXProviderDefinition")]
[OutputType(typeof(EventProviderValidationResult))]
public sealed class CmdletTestEVXProviderDefinition : PSCmdlet {
    /// <summary>
    /// <para>Definition object or friendly PowerShell hashtable.</para>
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
        ParameterSetName = "Path")]
    [ValidateNotNullOrEmpty]
    public string Path { get; set; } = string.Empty;

    /// <summary>Validates and emits the complete issue collection.</summary>
    protected override void ProcessRecord() {
        try {
            EventProviderDefinition definition =
                ParameterSetName == "Path"
                    ? EventProviderDefinitionJson.Load(
                        FileSystemPathAttribute.Resolve(SessionState, Path))
                    : PowerShellEventProviderDefinitionAdapter.Convert(
                        Definition,
                        WriteWarning);
            WriteObject(
                EventProviderDefinitionValidator.Validate(
                    definition));
        } catch (EventProviderValidationException exception) {
            WriteObject(exception.Result);
        } catch (Exception exception) when (ParameterSetName == "Path" && (exception is System.Text.Json.JsonException or FormatException)) {
            WriteObject(new EventProviderValidationResult(new[] {
                new EventProviderValidationIssue {
                    Severity = EventProviderValidationSeverity.Error,
                    Code = "DefinitionUnreadable",
                    Path = "$",
                    Message = exception.Message
                }
            }));
        } catch (Exception exception) {
            WriteError(new ErrorRecord(
                exception,
                "EVXProviderDefinitionTestFailed",
                ErrorCategory.InvalidData,
                ParameterSetName == "Path"
                    ? Path
                    : Definition));
        }
    }
}
