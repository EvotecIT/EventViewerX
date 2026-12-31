using Microsoft.Win32;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>
/// The Event Log service and other programs read these registry entries, so their names, kinds and units have to stay.
/// A key of the current user stands in for the one of the service, which only administrators can change.
/// </summary>
public sealed class TestClassicEventLogRegistration : IDisposable {
    private readonly string _path = @"Software\EventViewerX.Tests\" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _root;

    public TestClassicEventLogRegistration() => _root = Registry.CurrentUser.CreateSubKey(_path, writable: true);

    public void Dispose() {
        _root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path);
        using RegistryKey? parent = Registry.CurrentUser.OpenSubKey(@"Software\EventViewerX.Tests");
        if (parent is { SubKeyCount: 0, ValueCount: 0 }) {
            Registry.CurrentUser.DeleteSubKey(@"Software\EventViewerX.Tests", throwOnMissingSubKey: false);
        }
    }

    private static string[] Values(RegistryKey key) => key.GetValueNames()
        .OrderBy(static name => name, StringComparer.Ordinal)
        .Select(name => $"{name}:{key.GetValueKind(name)}={key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)}")
        .ToArray();

    [Fact]
    public void ASourceIsNotTakenForALog() {
        using RegistryKey application = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\EventLog\Application")!;
        string source = application.GetSubKeyNames().First();

        Assert.True(ClassicEventLogManager.LogExists("Application"));
        // Deleting a log clears it first, and here that would be the Application log.
        Assert.False(ClassicEventLogManager.LogExists($@"Application\{source}"));
    }

    [Fact]
    public void ANewLogGetsItsDefaultsAndASourceOfItsOwnName() {
        ClassicEventLogRegistration.WriteLogAndSource(
            _root,
            new ClassicEventSourceConfiguration {
                LogName = "Contoso",
                SourceName = "Contoso-App",
                MessageResourceFile = @"%ProgramFiles%\Contoso\messages.dll",
                CategoryResourceFile = @"C:\Contoso\categories.dll",
                CategoryCount = 3
            },
            static _ => null);

        using RegistryKey log = _root.OpenSubKey("Contoso")!;
        Assert.Equal(new[] { "AutoBackupLogFiles:DWord=0", "MaxSize:DWord=524288" }, Values(log));
        Assert.Equal(new[] { "Contoso", "Contoso-App" }, log.GetSubKeyNames().OrderBy(static name => name, StringComparer.Ordinal));
        foreach (string name in log.GetSubKeyNames()) {
            using RegistryKey source = log.OpenSubKey(name)!;
            Assert.Equal(
                new[] {
                    "CategoryCount:DWord=3",
                    @"CategoryMessageFile:ExpandString=C:\Contoso\categories.dll",
                    @"EventMessageFile:ExpandString=%ProgramFiles%\Contoso\messages.dll"
                },
                Values(source));
        }
    }

    [Fact]
    public void AnExistingLogGetsTheSourceOfItsOwnNameThatItLacks() {
        _root.CreateSubKey("Contoso").Dispose();

        ClassicEventLogRegistration.WriteLogAndSource(
            _root,
            new ClassicEventSourceConfiguration { LogName = "Contoso", SourceName = "contoso" },
            static _ => null);

        using RegistryKey log = _root.OpenSubKey("Contoso")!;
        Assert.Equal(new[] { "contoso" }, log.GetSubKeyNames());
    }

    [Fact]
    public void AnExistingLogKeepsItsSettings() {
        using (RegistryKey log = _root.CreateSubKey("Contoso")) {
            log.SetValue("MaxSize", 1048576, RegistryValueKind.DWord);
            log.SetValue("AutoBackupLogFiles", 1, RegistryValueKind.DWord);
        }

        ClassicEventLogRegistration.WriteLogAndSource(
            _root,
            new ClassicEventSourceConfiguration { LogName = "Contoso", SourceName = "Contoso-App" },
            static _ => null);

        using RegistryKey changed = _root.OpenSubKey("Contoso")!;
        Assert.Equal(new[] { "AutoBackupLogFiles:DWord=1", "MaxSize:DWord=1048576" }, Values(changed));
        Assert.Equal(new[] { "Contoso-App" }, changed.GetSubKeyNames());
        using RegistryKey source = changed.OpenSubKey("Contoso-App")!;
        Assert.EndsWith(@"\v4.0.30319\EventLogMessages.dll", (string)source.GetValue("EventMessageFile")!);
    }

    [Theory]
    [InlineData(OverflowAction.OverwriteAsNeeded, 0, 0, 0)]
    [InlineData(OverflowAction.DoNotOverwrite, 0, -1, -1)]
    [InlineData(OverflowAction.OverwriteOlder, 14, 1209600, 14)]
    public void RetentionIsStoredInSeconds(OverflowAction action, int days, int stored, int readDays) {
        ClassicEventLogRegistration.SetOverflowAction(_root, action, days);

        Assert.Equal(stored, _root.GetValue("Retention"));
        ClassicEventLogRegistration.Settings settings = ClassicEventLogRegistration.ReadSettings(_root, "Contoso");
        Assert.Equal(action, settings.OverflowAction);
        Assert.Equal(readDays, settings.MinimumRetentionDays);
    }

    // Windows stores the size as an unsigned number.
    [Fact]
    public void SizesAboveTwoGigabytesArePositive() {
        _root.SetValue("MaxSize", unchecked((int)4294901760), RegistryValueKind.DWord);

        Assert.Equal(4194240, ClassicEventLogRegistration.ReadSettings(_root, "Contoso").MaximumKilobytes);
    }
}
