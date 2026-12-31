using System.Diagnostics;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public class TestLimitLog {
    [Fact]
    public void LimitExistingLog() {
        if (!OperatingSystem.IsWindows()) return;
        if (!TestEnv.IsAdmin()) return;
        using IDisposable isolation =
            TestClassicEventLogIsolation.Acquire();
        string logName = "EVX" + Guid.NewGuid().ToString("N") + "LimitLog";
        if (ClassicEventLogManager.LogExists(logName)) {
            ClassicEventLogManager.RemoveLog(logName);
        }
        try {
            ClassicEventLogManager.EnsureLog(
                new ClassicEventLogConfiguration {
                    LogName = logName,
                    SourceName = logName,
                    MaximumKilobytes = 1024
                });
            ClassicEventLogEnsureResult limited =
                ClassicEventLogManager.EnsureLog(
                    new ClassicEventLogConfiguration {
                        LogName = logName,
                        SourceName = logName,
                        MaximumKilobytes = 2048,
                        OverflowAction =
                            OverflowAction.OverwriteOlder,
                        RetentionDays = 2
                    });
            Assert.True(limited.UpdatedConfiguration);
            using EventLog log = new(logName);
            Assert.Equal(2048, log.MaximumKilobytes);
            Assert.Equal(OverflowAction.OverwriteOlder, (OverflowAction)log.OverflowAction);
            Assert.Equal(2, log.MinimumRetentionDays);
        }
        finally {
            if (ClassicEventLogManager.LogExists(logName)) {
                ClassicEventLogManager.RemoveLog(logName);
            }
        }
    }

    [Fact]
    public void LimitLogOverwriteAsNeeded() {
        if (!OperatingSystem.IsWindows()) return;
        if (!TestEnv.IsAdmin()) return;
        using IDisposable isolation =
            TestClassicEventLogIsolation.Acquire();
        string logName = "EVX" + Guid.NewGuid().ToString("N") + "LimitLog";
        if (ClassicEventLogManager.LogExists(logName)) {
            ClassicEventLogManager.RemoveLog(logName);
        }
        try {
            ClassicEventLogManager.EnsureLog(
                new ClassicEventLogConfiguration {
                    LogName = logName,
                    SourceName = logName,
                    MaximumKilobytes = 1024
                });
            OverflowAction originalOverflowAction;
            int originalRetentionDays;
            using (EventLog initial = new(logName)) {
                originalOverflowAction =
                    (OverflowAction)initial.OverflowAction;
                originalRetentionDays =
                    initial.MinimumRetentionDays;
            }
            ClassicEventLogEnsureResult limited =
                ClassicEventLogManager.EnsureLog(
                    new ClassicEventLogConfiguration {
                        LogName = logName,
                        SourceName = logName,
                        MaximumKilobytes = 4096
                    });
            Assert.True(limited.UpdatedConfiguration);
            using EventLog log = new(logName);
            Assert.Equal(4096, log.MaximumKilobytes);
            Assert.Equal(
                originalOverflowAction,
                (OverflowAction)log.OverflowAction);
            Assert.Equal(
                originalRetentionDays,
                log.MinimumRetentionDays);
        }
        finally {
            if (ClassicEventLogManager.LogExists(logName)) {
                ClassicEventLogManager.RemoveLog(logName);
            }
        }
    }

    // The Event Log service, not the registry, decides when a log is full and what happens then.
    [WindowsAdministratorTheory]
    [InlineData(131072, OverflowAction.OverwriteAsNeeded, null, 131072, EventLogMode.Circular)]
    [InlineData(131072, OverflowAction.DoNotOverwrite, null, 131072, EventLogMode.Retain)]
    [InlineData(2048, OverflowAction.OverwriteOlder, 7, 2048, EventLogMode.Retain)]
    [InlineData(256, OverflowAction.OverwriteAsNeeded, null, 1028, EventLogMode.Circular)]
    public void TheServiceUsesTheRequestedSettingsOnNewAndExistingLogs(
        long maximumKilobytes,
        OverflowAction overflowAction,
        int? retentionDays,
        int serviceKilobytes,
        EventLogMode serviceMode) {

        using IDisposable isolation =
            TestClassicEventLogIsolation.Acquire();
        string newLog = "EVX" + Guid.NewGuid().ToString("N") + "LimitLog";
        string existingLog = "EVX" + Guid.NewGuid().ToString("N") + "LimitLog";
        try {
            ClassicEventLogManager.EnsureLog(
                new ClassicEventLogConfiguration {
                    LogName = existingLog,
                    MaximumKilobytes = 4096,
                    OverflowAction = serviceMode == EventLogMode.Circular
                        ? OverflowAction.DoNotOverwrite
                        : OverflowAction.OverwriteAsNeeded
                });
            foreach (string logName in new[] { newLog, existingLog }) {
                var configuration = new ClassicEventLogConfiguration {
                    LogName = logName,
                    MaximumKilobytes = maximumKilobytes,
                    OverflowAction = overflowAction,
                    RetentionDays = retentionDays
                };

                ClassicEventLogEnsureResult result =
                    ClassicEventLogManager.EnsureLog(configuration);

                using var service = new EventLogConfiguration(logName, EventLogSession.Local);
                Assert.Equal(serviceKilobytes * 1024L, service.MaximumSizeInBytes);
                Assert.Equal(serviceMode, service.LogMode);
                Assert.Equal(serviceKilobytes, result.After.MaximumKilobytes);
                Assert.Equal(
                    ClassicLogOverflowActions.Normalize(overflowAction),
                    result.After.OverflowActionName);
                using EventLog registry = new(logName);
                Assert.Equal(overflowAction, (OverflowAction)registry.OverflowAction);
                if (retentionDays.HasValue) {
                    Assert.Equal(retentionDays, registry.MinimumRetentionDays);
                    Assert.Equal(retentionDays, result.After.MinimumRetentionDays);
                }
                Assert.False(
                    ClassicEventLogManager.EnsureLog(configuration)
                        .UpdatedConfiguration);
            }
        } finally {
            ClassicEventLogManager.RemoveLog(newLog);
            ClassicEventLogManager.RemoveLog(existingLog);
        }
    }

    // Older versions changed only the registry, so the service still uses other values until it restarts.
    [WindowsAdministratorTheory]
    [InlineData(4096, 131072)]
    [InlineData(131072, 131072)]
    [InlineData(1100, 1100)]
    public void SettingsLeftOnlyInTheRegistryAreRepaired(
        long serviceKilobytes,
        long requestedKilobytes) {

        using IDisposable isolation =
            TestClassicEventLogIsolation.Acquire();
        string logName = "EVX" + Guid.NewGuid().ToString("N") + "LimitLog";
        try {
            ClassicEventLogManager.EnsureLog(
                new ClassicEventLogConfiguration {
                    LogName = logName,
                    MaximumKilobytes = serviceKilobytes
                });
            using EventLog registry = new(logName);
            registry.MaximumKilobytes = 2048;
            Assert.Equal(
                (int)serviceKilobytes,
                ClassicEventLogManager.GetState(logName, logName)
                    .MaximumKilobytes!.Value);

            ClassicEventLogEnsureResult result =
                ClassicEventLogManager.EnsureLog(
                    new ClassicEventLogConfiguration {
                        LogName = logName,
                        MaximumKilobytes = requestedKilobytes
                    });

            using var service = new EventLogConfiguration(logName, EventLogSession.Local);
            Assert.True(result.UpdatedConfiguration);
            Assert.Equal(requestedKilobytes * 1024, service.MaximumSizeInBytes);
            Assert.InRange(
                registry.MaximumKilobytes,
                requestedKilobytes,
                requestedKilobytes + 63);
        } finally {
            ClassicEventLogManager.RemoveLog(logName);
        }
    }

    [WindowsAdministratorTheory]
    [InlineData(null)]
    [InlineData(OverflowAction.DoNotOverwrite)]
    public void ChangingTheSizeKeepsRetentionAndAutomaticBackup(
        OverflowAction? overflowAction) {

        using IDisposable isolation =
            TestClassicEventLogIsolation.Acquire();
        string logName = "EVX" + Guid.NewGuid().ToString("N") + "LimitLog";
        try {
            ClassicEventLogManager.EnsureLog(
                new ClassicEventLogConfiguration {
                    LogName = logName,
                    MaximumKilobytes = 2048,
                    OverflowAction = overflowAction ??
                        OverflowAction.OverwriteOlder,
                    RetentionDays = overflowAction.HasValue ? null : 5
                });
            if (overflowAction.HasValue) {
                using var backup = new EventLogConfiguration(logName, EventLogSession.Local) {
                    LogMode = EventLogMode.AutoBackup
                };
                backup.SaveChanges();
            }

            ClassicEventLogManager.EnsureLog(
                new ClassicEventLogConfiguration {
                    LogName = logName,
                    MaximumKilobytes = 4096,
                    OverflowAction = overflowAction
                });

            using var service = new EventLogConfiguration(logName, EventLogSession.Local);
            using EventLog registry = new(logName);
            Assert.Equal(4096 * 1024, service.MaximumSizeInBytes);
            if (overflowAction.HasValue) {
                Assert.Equal(EventLogMode.AutoBackup, service.LogMode);
            } else {
                Assert.Equal(EventLogMode.Retain, service.LogMode);
                Assert.Equal(5, registry.MinimumRetentionDays);
            }
        } finally {
            ClassicEventLogManager.RemoveLog(logName);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4194241)]
    public void SizesOutsideTheClassicRangeAreRejectedBeforeAnythingIsCreated(
        long maximumKilobytes) {

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ClassicEventLogManager.EnsureLog(
                new ClassicEventLogConfiguration {
                    LogName = "Example",
                    MaximumKilobytes = maximumKilobytes
                }));
    }
}
