using System.Globalization;

namespace PSEventViewer;

/// <summary>Saves the message texts of event providers to a file.</summary>
/// <para>A saved log has the values of an event, and not its text. The text comes from the program that wrote the event, so on another computer it can be missing or be from another version. This command reads the texts where they are, from one or more computers, into one file. Get-EVXEvent, Show-EVXEvent, Export-EVXEvent and evx take that file and show the messages on any computer, on Linux and macOS too.</para>
/// <para>The command adds to an existing file. Newer texts of the same computer replace the earlier ones, and computers with the same texts share them. Texts of another computer come through the event log service. Those of older providers, such as MsiInstaller, and codes such as %%2313 are read from its program files, which needs access to its administrative shares with the account that runs PowerShell.</para>
/// <example>
///   <summary>Save the texts of a domain controller</summary>
///   <code>Export-EVXProviderMessage -Name 'Microsoft-Windows-Security-Auditing', 'Microsoft-Windows-ActiveDirectory*' -MachineName DC01 -Path .\Contoso.evxmessages</code>
///   <para>Creates the file, or adds the providers to it.</para>
/// </example>
/// <example>
///   <summary>Read a saved log with these texts</summary>
///   <code>Get-EVXEvent -Path .\Security.evtx -MessageFile .\Contoso.evxmessages</code>
///   <para>Shows the texts of the domain controller for events that have none on this computer.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXProviderMessage.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXProviderMessage.md">Compare-EVXProviderMessage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md">Get-EVXProvider</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Update-EVXLogArchive.md">Update-EVXLogArchive</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsData.Export, "EVXProviderMessage", SupportsShouldProcess = true)]
[OutputType(typeof(EventProviderMessages))]
public sealed class CmdletExportEVXProviderMessage : AsyncPSCmdlet {
    private readonly List<string> _names = new();

    /// <summary>Provider names or wildcard patterns.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("ProviderName")]
    [ArgumentCompleter(typeof(ProviderNameCompleter))]
    public string[] Name { get; set; } = Array.Empty<string>();

    /// <summary>The file to create or to add to. The usual extension is .evxmessages.</summary>
    [Parameter(Mandatory = true, Position = 1)]
    [FileSystemPath]
    public string Path { get; set; } = string.Empty;

    /// <summary>Computers that have the providers. Omit for this computer.</summary>
    [Parameter]
    [Alias("ComputerName", "Cn", "ServerName")]
    [Selection(LeaveOutTo = "use this computer")]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>Credentials for the event log service of the computers.</summary>
    [Credential]
    [Parameter]
    public PSCredential? Credential { get; set; }

    /// <summary>Authentication package for the remote session.</summary>
    [Parameter]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>Language of the texts, which has to be installed there. By default, Windows chooses it.</summary>
    [Parameter]
    public CultureInfo? Culture { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        _names.AddRange(Name.Where(static name => !string.IsNullOrWhiteSpace(name)));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task EndProcessingAsync() {
        if (_names.Count == 0 || !ShouldProcess(Path, "Save the message texts of providers")) { return Task.CompletedTask; }
        EventMessageFile file = File.Exists(Path) ? EventMessageFile.Open(Path) : new EventMessageFile();
        var saved = new List<EventProviderMessages>();
        foreach (string computer in MachineName.Length == 0 ? new[] { string.Empty } : MachineName) {
            try {
                foreach (EventProviderMessages messages in EventMessageCapture.Read(_names, new EventLogCatalogQuery {
                             MachineName = computer.Length == 0 ? null : computer, Credential = Credential?.GetNetworkCredential(), Authentication = Authentication, Culture = Culture
                         }, CancelToken)) {
                    foreach (string problem in messages.Diagnostics) { WriteWarning($"{messages.ProviderName} on {messages.Computers[0]}: {problem}"); }
                    if (messages.Events.Count == 0) { continue; }
                    file.Add(messages);
                    saved.Add(messages);
                }
            } catch (Exception exception) when (exception is EventLogSessionException or EventLogException or UnauthorizedAccessException or TimeoutException) {
                WriteError(new ErrorRecord(exception, "EVXProviderMessageReadFailed", ErrorCategory.ReadError, computer));
            }
        }
        if (saved.Count == 0) {
            WriteWarning("No provider had message texts, so nothing was saved.");
            return Task.CompletedTask;
        }
        file.Save(Path);
        WriteObject(saved, enumerateCollection: true);
        return Task.CompletedTask;
    }
}
