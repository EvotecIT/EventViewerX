using System.Text.RegularExpressions;

namespace EventViewerX.Rules.Windows;

/// <summary>
/// Packet-monitor driver service installation or control activity.
/// The historical type name is retained; SCM events do not prove a driver load.
/// </summary>
public class NetworkMonitorDriverLoaded : EventRuleBase {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 7035, 7045 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Service Control Manager" };
    /// <inheritdoc />
    public override EventType Type => EventType.NetworkMonitorDriverLoaded;

    // The service is named by its display name, and WinPcap and Network Monitor 3 have one without the name of the driver.
    private static readonly Regex DriverPattern = new(
        "(?<![A-Za-z0-9])(?:npcap|npf|netmon|nm3)(?![A-Za-z0-9])|^(?:NetGroup Packet Filter Driver|Microsoft Network Monitor 3 Driver)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Checks for netmon/Npcap service installation or control events.</summary>
    /// <param name="eventObject">Event to evaluate.</param>
    /// <returns><c>true</c> when the provider and IDs match supported driver events.</returns>
    public override bool CanHandle(EventObject eventObject) {
        if (eventObject.ProviderName.Equals("Service Control Manager", StringComparison.OrdinalIgnoreCase) &&
            (eventObject.Id == 7035 || eventObject.Id == 7045)) {
            string service = eventObject.GetDataValueOrEmpty("ServiceName");
            if (service.Length == 0) {
                service = eventObject.GetDataValueOrEmpty("param1");
            }
            string evidence = service.Length > 0 ? service : eventObject.Message;
            return DriverPattern.IsMatch(evidence);
        }

        return false;
    }

    /// <summary>Machine where the driver service activity occurred.</summary>
    public string Computer;
    /// <summary>Detected driver/service name (npcap/npf/netmon).</summary>
    public string DriverName;
    /// <summary>Whether the driver service was installed or received a control request.</summary>
    public string Action;
    /// <summary>What the service was asked to do, such as start or stop, in the language of the computer. Empty for an installation.</summary>
    public string Control;
    /// <summary>Event timestamp.</summary>
    public DateTime When;

    /// <summary>Initialises a network monitor driver detection wrapper from an event record.</summary>
    public NetworkMonitorDriverLoaded(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;
        TypeName = "NetworkMonitorDriverLoaded";
        Computer = SourceEvent.ComputerName;
        DriverName = Value("ServiceName", "param1");
        Action = SourceEvent.Id == 7045 ? "Driver service installed" : "Driver service control request";
        if (DriverName.Length == 0) {
            DriverName = DriverPattern.Match(SourceEvent.Message).Value;
        }
        Control = SourceEvent.Id == 7035 ? Value("param2") : string.Empty;
        When = SourceEvent.TimeCreated;
    }
}
