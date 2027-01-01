using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public class TestWindowsErrorText {
    [Fact]
    public void DeniedAccessSaysWhatIsNeededInASentenceOfItsOwn() {
        // .NET Framework leaves out the period after the text of Windows.
        string text = WindowsEventQueryDiagnostics.DescribeError(5);

        Assert.Matches(@"[^. ]\. An elevated session or membership in the Event Log Readers group is needed\.$", text);
        Assert.DoesNotContain("elevated", WindowsEventQueryDiagnostics.DescribeError(1722));
    }

    [Fact]
    public void DeniedLogOfAnEventTypeSaysWhatIsNeeded() {
        var failures = new List<string>();

        try {
            _ = EventLogBatchEngine.Read(EventQueryPlanner.CreateBatch(new EventQueryDefinition {
                LogNames = new[] { "Security", "Application" },
                Options = new EventLogQueryOptions { ContinueOnError = true, MaxEvents = 1, FailureHandler = failure => failures.Add(failure.Exception.Message) }
            })).ToArray();
        } catch (Exception exception) { failures.Add(exception.Message); }

        // An administrator can read the Security log.
        if (failures.Count == 0) { return; }
        Assert.Contains(failures, static message => message.Contains("Event Log Readers", StringComparison.Ordinal));
    }
}
