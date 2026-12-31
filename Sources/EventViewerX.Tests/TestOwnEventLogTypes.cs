using System.Globalization;
using EventViewerX.Native;
using Xunit;
using Windows = System.Diagnostics.Eventing.Reader;

namespace EventViewerX.Tests;

/// <summary>Scripts and programs written for the .NET event log types have to get the same answers from ours.</summary>
public class TestOwnEventLogTypes {
    [Theory]
    [InlineData(typeof(EventLogIsolation), typeof(Windows.EventLogIsolation))]
    [InlineData(typeof(EventLogMode), typeof(Windows.EventLogMode))]
    [InlineData(typeof(EventLogType), typeof(Windows.EventLogType))]
    [InlineData(typeof(EventLogEntryType), typeof(System.Diagnostics.EventLogEntryType))]
    [InlineData(typeof(OverflowAction), typeof(System.Diagnostics.OverflowAction))]
    public void EnumsKeepTheNamesAndValuesOfDotNet(Type own, Type dotNet) {
        static string[] Members(Type type) => Enum.GetNames(type)
            .Select(name => $"{name}={Convert.ToInt32(Enum.Parse(type, name))}")
            .OrderBy(static member => member, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(Members(dotNet), Members(own));
    }

    [Theory]
    [InlineData(2, typeof(EventLogNotFoundException))]
    [InlineData(5, typeof(UnauthorizedAccessException))]
    [InlineData(13, typeof(EventLogInvalidDataException))]
    [InlineData(1223, typeof(OperationCanceledException))]
    [InlineData(15001, typeof(EventLogException))]
    [InlineData(15007, typeof(EventLogNotFoundException))]
    [InlineData(15037, typeof(EventLogProviderDisabledException))]
    public void WindowsErrorsBecomeTheMatchingException(int error, Type expected) {
        Exception exception = EventLogException.FromError(error);

        Assert.IsType(expected, exception);
        if (exception is EventLogException) {
            Assert.Equal(error, exception.HResult & 0xffff);
            Assert.Equal(new System.ComponentModel.Win32Exception(error).Message, exception.Message);
        }
    }

    [Theory]
    [InlineData(EventLogMode.Circular)]
    [InlineData(EventLogMode.AutoBackup)]
    [InlineData(EventLogMode.Retain)]
    public void SettingsAreHeldUntilTheyAreSaved(EventLogMode mode) {
        using var before = new Windows.EventLogConfiguration("Application");
        (Windows.EventLogMode Mode, long Size, string Path, string Security) saved =
            (before.LogMode, before.MaximumSizeInBytes, before.LogFilePath, before.SecurityDescriptor);
        using (var changed = new EventLogConfiguration("Application", EventLogSession.Local)) {
            changed.LogMode = mode;
            changed.MaximumSizeInBytes = 123 * 65536;
            changed.LogFilePath = @"%SystemRoot%\Temp\unsaved.evtx";

            Assert.Equal(mode, changed.LogMode);
            Assert.Equal(123 * 65536, changed.MaximumSizeInBytes);
            Assert.Equal(@"%SystemRoot%\Temp\unsaved.evtx", changed.LogFilePath);
        }

        using var own = new EventLogConfiguration("Application", EventLogSession.Local);
        Assert.Equal((int)saved.Mode, (int)own.LogMode);
        Assert.Equal(saved.Size, own.MaximumSizeInBytes);
        Assert.Equal(saved.Path, own.LogFilePath);
        Assert.Equal(saved.Security, own.SecurityDescriptor);
        Assert.Throws<ArgumentOutOfRangeException>(() => own.LogMode = (EventLogMode)99);
    }

    // Together they have imported logs, tasks with GUIDs, opcodes that belong to a task, and own and standard keywords.
    [Theory]
    [InlineData("Microsoft-Windows-Security-Auditing")]
    [InlineData("Microsoft-Windows-PowerShell")]
    [InlineData("Microsoft-Windows-Kernel-General")]
    public void AProviderDeclaresTheSameAsInDotNet(string name) {
        using var own = new Native.ProviderMetadata(name, EventLogSession.Local);
        using var dotNet = new Windows.ProviderMetadata(name);
        static string Text(string? value) => value?.TrimEnd('\0') ?? "-";

        Assert.Equal(dotNet.Id, own.Id);
        Assert.Equal(Text(dotNet.DisplayName), Text(own.DisplayName));
        Assert.Equal(dotNet.LogLinks.Select(static item => $"{item.LogName}|{Text(item.DisplayName)}|{item.IsImported}"),
            own.LogLinks.Select(static item => $"{item.LogName}|{Text(item.DisplayName)}|{item.IsImported}"));
        Assert.Equal(dotNet.Levels.Select(static item => $"{item.Name}|{Text(item.DisplayName)}|{item.Value}"),
            own.Levels.Select(static item => $"{item.Name}|{Text(item.DisplayName)}|{item.Value}"));
        Assert.Equal(dotNet.Tasks.Select(static item => $"{item.Name}|{Text(item.DisplayName)}|{item.Value}|{item.EventGuid}"),
            own.Tasks.Select(static item => $"{item.Name}|{Text(item.DisplayName)}|{item.Value}|{item.EventGuid}"));
        Assert.Equal(dotNet.Opcodes.Select(static item => $"{item.Name}|{Text(item.DisplayName)}|{item.Value}"),
            own.Opcodes.Select(static item => $"{item.Name}|{Text(item.DisplayName)}|{item.Value}"));
        Assert.Equal(dotNet.Keywords.Select(static item => $"{item.Name}|{Text(item.DisplayName)}|{item.Value}"),
            own.Keywords.Select(static item => $"{item.Name}|{Text(item.DisplayName)}|{item.Value}"));
        Assert.Equal(
            dotNet.Events.Select(static item =>
                $"{item.Id}|{item.Version}|{item.LogLink?.LogName}|{item.Level?.Value}|{item.Opcode?.Value}|{item.Task?.Value}|{string.Join(",", item.Keywords.Select(static keyword => keyword.Value))}|{item.Template}|{Text(item.Description)}"),
            own.Events.Select(static item =>
                $"{item.Id}|{item.Version}|{item.LogName}|{item.Level}|{item.Opcode}|{item.Task}|{string.Join(",", item.Keywords)}|{item.Template}|{Text(item.Description)}"));
    }

    // Windows reports an error instead of a text when a provider doesn't have the language.
    [Fact]
    public void ALanguageThatAProviderDoesNotHaveStillGivesItsTexts() {
        using var any = new Native.ProviderMetadata("Microsoft-Windows-Security-Auditing", EventLogSession.Local);
        using var missing = new Native.ProviderMetadata(
            "Microsoft-Windows-Security-Auditing",
            EventLogSession.Local,
            CultureInfo.GetCultureInfo("cy-GB"));

        Assert.NotEmpty(missing.Tasks);
        Assert.Equal(any.Tasks.Select(static task => task.DisplayName), missing.Tasks.Select(static task => task.DisplayName));
        Assert.Equal(any.Events.Count, missing.Events.Count);
    }

    [Fact]
    public void AProgramCanCreateAnEventFromItsXml() {
        EventObject created = new SavedEventRecord {
            Channel = "Security",
            ProviderName = "Microsoft-Windows-Security-Auditing",
            EventId = 4625,
            TimeCreatedUtc = new DateTime(2026, 8, 18, 10, 0, 0, DateTimeKind.Utc),
            RawXml = "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System/><EventData><Data Name='TargetUserName'>alex</Data></EventData></Event>"
        }.ToEventObject("DC01", EventReadMode.StructuredData);

        Assert.Equal(4625, created.Id);
        Assert.Equal("Security", created.LogName);
        Assert.Equal("DC01", created.QueriedMachine);
        Assert.Equal("alex", created.Data["TargetUserName"]);
    }
}
