using System.ComponentModel;
using System.Security.AccessControl;
using System.Security.Principal;
using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Tests;

public class TestMissingLogOfSeveral {
    private const string Missing = "EventViewerX-No-Such-Log";
    // Any numbered event that this computer's Application log holds.
    private static readonly Lazy<int> s_presentId = new(static () =>
        EventLogEngine.ReadChannel(new EventLogChannelQuery("Application") { MaxEvents = 5000, ReadMode = EventReadMode.Metadata }).First(static item => item.Id > 0).Id);

    [Fact]
    public async Task TheOtherLogIsReadAndTheMissingOneIsNamed() {
        if (!OperatingSystem.IsWindows()) return;
        var info = new EventDefinitionQueryExecutionInfo();
        int read = await ReadAsync(new[] { "Application", Missing }, info);

        Assert.True(read > 0);
        EventLogQueryTargetFailure failure = Assert.Single(info.TargetFailures);
        Assert.Equal(Missing, failure.LogName);
        Assert.Equal(EventLogRemoteQueryFailureKind.LogNotFound, failure.Kind);

        EventReportRequest request = EventReportRequest.ForDefinition(CreateDefinition("Application", Missing));
        request.MachineNames = new string?[] { "localhost" };
        request.MaxEvents = 1;
        EventReport report = await EventReportEngine.QueryAsync(request);
        Assert.Equal(new[] { Missing }, report.Coverage.Where(static log => !log.Succeeded).Select(static log => log.LogName));
    }

    [Fact]
    public async Task AQueryOfOnlyAMissingLogFails() {
        if (!OperatingSystem.IsWindows()) return;
        Exception exception = await Assert.ThrowsAnyAsync<Exception>(
            () => ReadAsync(new[] { Missing }, new EventDefinitionQueryExecutionInfo()));
        Assert.Contains(Missing, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASavedFileThatCannotBeOpenedEndsTheReport() {
        if (!OperatingSystem.IsWindows()) return;
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".evtx");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"), path);
        var file = new FileInfo(path);
        FileSecurity access = file.GetAccessControl();
        var refused = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ReadData, AccessControlType.Deny);
        try {
            access.AddAccessRule(refused);
            file.SetAccessControl(access);
            EventReportRequest request = EventReportRequest.ForDefinition(CreateDefinition("Application", "System"));
            request.Paths = new[] { path };
            await Assert.ThrowsAnyAsync<Exception>(() => EventReportEngine.QueryAsync(request));
        } finally {
            access.RemoveAccessRule(refused);
            file.SetAccessControl(access);
            file.Delete();
        }
    }

    [Fact]
    public void AGroupPolicyReportNamesThisComputerWhenItsLogWasNotRead() {
        var failure = new EventLogQueryTargetFailure("localhost", "Security", EventLogRemoteQueryFailureKind.AccessDenied, "Access is denied.");
        EventReportCoverage[] coverage = GroupPolicyAuditReportEngine.BuildCoverage(
            new GroupPolicyAuditQuery { MachineNames = new string?[] { null, "dc01.contoso.com" } }, new[] { failure });
        Assert.Equal(new[] { false, true }, coverage.Select(static item => item.Succeeded));
    }

    [Theory]
    [InlineData(15007, true, true)]
    [InlineData(5, true, true)]
    [InlineData(5, false, false)]
    [InlineData(1722, true, false)]
    [InlineData(15001, true, false)]
    public void OnlyAMissingOrRefusedLocalLogIsSkipped(int error, bool readsOthers, bool skipped) {
        var failure = new EventLogQueryFailure("System", null, new Win32Exception(error));
        var info = new EventTypeQueryExecutionInfo();
        Exception? thrown = Record.Exception(() => EventTypeEngine.HandleFailure(failure, info, readsOthers));
        Assert.Equal(skipped, thrown == null);
        Assert.Equal(skipped ? 1 : 0, info.TargetFailures.Count);
    }

    [Fact]
    public void AComputerThatCannotBeReachedNamesEveryLog() {
        var failure = new EventLogQueryFailure(
            "System and 1 more", "server.example.test", new Win32Exception(1722), new[] { "System", "Application" });
        var info = new EventTypeQueryExecutionInfo();
        EventTypeEngine.HandleFailure(failure, info);
        Assert.Equal(new[] { "Application", "System" }, info.TargetFailures.Select(static item => item.LogName));
    }

    private static async Task<int> ReadAsync(string[] logs, EventDefinitionQueryExecutionInfo info) {
        int count = 0;
        await foreach (CustomEventRecord _ in EventDefinitionEngine.ReadAsync(
                           new EventDefinitionQuery(CreateDefinition(logs)) { MaxEvents = 1 }, info)) {
            count++;
        }
        return count;
    }

    private static EventDefinition CreateDefinition(params string[] logs) => new() {
        Name = "SeveralLogs",
        Sources = logs.Select(static log => new EventDefinitionSource { LogName = log, EventIds = new[] { s_presentId.Value } }).ToArray()
    };
}
