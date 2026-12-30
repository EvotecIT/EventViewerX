namespace PSEventViewer;

/// <summary>Shows which event texts are new, gone or different between two message files.</summary>
/// <para>Compares files from Export-EVXProviderMessage, for example from before and after a Windows update, or two computers in one file. Only providers that are in both are compared.</para>
/// <example>
///   <summary>See what an update changed</summary>
///   <code>Compare-EVXProviderMessage -Previous .\before.evxmessages -Current .\after.evxmessages</code>
///   <para>Lists the added, removed and changed events with their texts.</para>
/// </example>
/// <example>
///   <summary>Compare two servers</summary>
///   <code>Compare-EVXProviderMessage .\Contoso.evxmessages .\Contoso.evxmessages -PreviousComputer DC01 -CurrentComputer DC02</code>
///   <para>Shows events that only one of them has.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXProviderMessage.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXProviderMessage.md">Export-EVXProviderMessage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsData.Compare, "EVXProviderMessage")]
[OutputType(typeof(EventMessageChange))]
public sealed class CmdletCompareEVXProviderMessage : AsyncPSCmdlet {
    /// <summary>The earlier file.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    [FileSystemPath]
    public string Previous { get; set; } = string.Empty;

    /// <summary>The later file.</summary>
    [Parameter(Mandatory = true, Position = 1)]
    [FileSystemPath]
    public string Current { get; set; } = string.Empty;

    /// <summary>Computer whose texts are used from the earlier file. By default, the newest ones.</summary>
    [Parameter]
    public string? PreviousComputer { get; set; }

    /// <summary>Computer whose texts are used from the later file. By default, the newest ones.</summary>
    [Parameter]
    public string? CurrentComputer { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        WriteObject(EventMessageChange.Compare(EventMessageFile.Open(Previous), EventMessageFile.Open(Current), PreviousComputer, CurrentComputer), enumerateCollection: true);
        return Task.CompletedTask;
    }
}
