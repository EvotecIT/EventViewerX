namespace EventViewerX.Reporting;

/// <summary>How many events one computer contributed.</summary>
public sealed class EventReportComputerCount {
    internal EventReportComputerCount(string computer, int count) {
        Computer = computer;
        Count = count;
    }

    /// <summary>Computer that recorded the events.</summary>
    public string Computer { get; }
    /// <summary>Number of events.</summary>
    public int Count { get; }
}