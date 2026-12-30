namespace PSEventViewer;

/// <summary>Reads diagnostic log files, or explains an error code.</summary>
/// <para>Reads text logs such as those of Configuration Manager and Intune in parts, and returns a position from which the next call continues. With -Code it explains an error number; -Kind tells what sort of number it is, because the same value means different things in different places. Nothing on the computer is changed.</para>
/// <example>
///   <summary>Explain an error code</summary>
///   <code>Get-EVXDiagnostic -Code 0x80070005 -Kind HResult</code>
///   <para>Returns the name and the meaning of the code.</para>
/// </example>
/// <example>
///   <summary>Read a Configuration Manager or Intune log</summary>
///   <code>Get-EVXDiagnostic -Path .\IntuneManagementExtension.log</code>
///   <para>Returns one result with the entries in Records, each with time, component and severity. A large file comes in parts: when HasMore is true, pass the Checkpoint of the result to the next call. When the Offset and Generation of the returned Checkpoint are the same as those you passed, the last entry isn't complete yet: wait, or allow a larger batch.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDiagnostic.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Get, "EVXDiagnostic", DefaultParameterSetName = "Log")]
[OutputType(typeof(EventDiagnosticReadResult), typeof(EventDiagnosticCode))]
public sealed class CmdletGetEVXDiagnostic : AsyncPSCmdlet {
    /// <para>Log file to read, using UTF-8 or BOM-marked UTF-16.</para>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Log")]
    public string Path { get; set; } = string.Empty;
    /// <para>Previous batch restart position.</para>
    [Parameter(ParameterSetName = "Log")]
    public EventDiagnosticCheckpoint? Checkpoint { get; set; }
    /// <para>Limits for one batch, the time zone of the program that wrote the log, and whether the file is complete.</para>
    [Parameter(ParameterSetName = "Log")]
    public EventDiagnosticReadOptions? Options { get; set; }
    /// <para>Signed decimal, unsigned decimal, or 0x-prefixed hexadecimal number.</para>
    [Parameter(Mandatory = true, ParameterSetName = "Code")]
    public string Code { get; set; } = string.Empty;
    /// <para>Emitting API family. Unknown preserves the number without guessing an outcome.</para>
    [Parameter(ParameterSetName = "Code")]
    public EventDiagnosticCodeKind Kind { get; set; } = EventDiagnosticCodeKind.Unknown;
    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        WriteObject(ParameterSetName == "Code" ? (object)EventDiagnosticCode.Resolve(Code, Kind)
            : EventDiagnosticLogReader.Read(FileSystemPathAttribute.Resolve(SessionState, Path), Options, Checkpoint, CancelToken), false);
        return Task.CompletedTask;
    }
}