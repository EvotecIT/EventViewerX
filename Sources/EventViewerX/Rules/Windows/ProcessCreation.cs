using System.Globalization;

namespace EventViewerX.Rules.Windows;

/// <summary>
/// A process was created
/// 4688: A new process has been created.
/// </summary>
public class ProcessCreation : EventRuleBase {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4688 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.ProcessCreation;

    /// <summary>Accepts process creation events (4688) in the Security log.</summary>
    public override bool CanHandle(EventObject eventObject) {
        return RuleHelpers.IsProvider(eventObject, "Microsoft-Windows-Security-Auditing");
    }

    /// <summary>Machine where the process was created.</summary>
    public string Computer;
    /// <summary>Full path of the new process.</summary>
    public string NewProcessName;
    /// <summary>Decimal ID of the new process.</summary>
    public long? CreatedProcessId;
    /// <summary>Command line. Empty unless Windows is configured to include it.</summary>
    public string CommandLine;
    /// <summary>Full path of the parent process. Empty before Windows 10 and Windows Server 2016.</summary>
    public string ParentProcessName;
    /// <summary>Decimal ID of the parent process.</summary>
    public long? CreatorProcessId;
    /// <summary>Integrity label SID of the new process. Empty before Windows 10 and Windows Server 2016.</summary>
    public string MandatoryLabel;
    /// <summary>Account that created the process.</summary>
    public string Who;
    /// <summary>Event timestamp.</summary>
    public DateTime When;

    /// <summary>Initialises a process creation wrapper from an event record.</summary>
    public ProcessCreation(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;
        TypeName = "ProcessCreation";
        Computer = SourceEvent.ComputerName;
        NewProcessName = SourceEvent.GetValueFromDataDictionary("NewProcessName");
        CreatedProcessId = ParseProcessId(SourceEvent.GetValueFromDataDictionary("NewProcessId"));
        CommandLine = SourceEvent.GetValueFromDataDictionary("CommandLine");
        ParentProcessName = SourceEvent.GetValueFromDataDictionary("ParentProcessName");
        CreatorProcessId = ParseProcessId(SourceEvent.GetDataValueOrEmpty(KnownEventField.ProcessId));
        MandatoryLabel = SourceEvent.GetValueFromDataDictionary("MandatoryLabel");
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        When = SourceEvent.TimeCreated;
    }

    private static long? ParseProcessId(string? value) {
        if (string.IsNullOrWhiteSpace(value)) {
            return null;
        }
        bool parsed = value!.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? long.TryParse(value.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out long id)
            : long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id);
        return parsed ? id : null;
    }
}
