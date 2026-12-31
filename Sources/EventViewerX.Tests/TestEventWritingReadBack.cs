using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using EventViewerX.Providers;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>Writes to disposable logs and reads the events back. Requires elevation.</summary>
public sealed class TestEventWritingReadBack {
    [Fact]
    public void ReusedClassicWriterRecordsEveryFieldAndStopsWhenItsSourceIsRemoved() {
        if (!OperatingSystem.IsWindows() || !TestEnv.IsAdmin()) return;

        using IDisposable isolation = TestClassicEventLogIsolation.Acquire();
        string logName = "EVX" + Guid.NewGuid().ToString("N") + "Write";
        string sourceName = logName + "Source";
        try {
            ClassicEventLogManager.EnsureLog(new ClassicEventLogConfiguration {
                LogName = logName,
                SourceName = logName
            });
            ClassicEventLogManager.EnsureSource(new ClassicEventSourceConfiguration {
                LogName = logName,
                SourceName = sourceName
            });
            using ClassicEventWriter writer = ClassicEventWriter.Open(sourceName, logName, machineName: ".");
            writer.Write("plain", 1);
            writer.Write(
                "detailed",
                2,
                EventLogEntryType.Warning,
                category: 3,
                replacementStrings: new[] { "first", "second" },
                rawData: new byte[] { 1, 2 });

            ClassicEventLogManager.RemoveSource(sourceName);
            InvalidOperationException removed =
                Assert.Throws<InvalidOperationException>(() => writer.Write("late", 3));
            Assert.Contains("not registered", removed.Message);

            IReadOnlyList<EventObject> events = ReadAll(logName, 2);
            Assert.Equal(new[] { 1, 2 }, events.Select(static item => (int)item.Id));
            Assert.All(events, item => Assert.Equal(sourceName, item.ProviderName));
            using var log = new EventLog(logName);
            EventLogEntry detailed = ReadEntry(log, 1);
            Assert.Equal(new[] { "detailed", "first", "second" }, detailed.ReplacementStrings);
            Assert.Equal(new byte[] { 1, 2 }, detailed.Data);
            Assert.Equal((int)EventLogEntryType.Warning, (int)detailed.EntryType);
            Assert.Equal(3, detailed.CategoryNumber);
        } finally {
            if (ClassicEventLogManager.LogExists(logName)) {
                ClassicEventLogManager.RemoveLog(logName);
            }
        }
    }

    // Windows also refuses single reads while it reloads its logs.
    private static EventLogEntry ReadEntry(EventLog log, int index) {
        for (int attempt = 1; ; attempt++) {
            try {
                return log.Entries[index];
            } catch (Win32Exception exception) when (exception.NativeErrorCode == 5 && attempt < 20) {
                Thread.Sleep(100);
            }
        }
    }

    // Windows refuses single writes to any log while it reloads its logs, and EventLog can overlook a registered source.
    [Fact]
    public void ATemporaryWriteFailureIsRepeatedOnlyBriefly() {
        var denied = new Win32Exception(5);
        var failures = new Queue<Exception>(new Exception[] {
            new InvalidOperationException("Cannot open log.", denied),
            new ArgumentException("The source is not registered in log."),
            denied
        });
        int writes = 0;
        var waits = new List<int>();
        ClassicEventWriter.ExecuteWriteWithRetry(
            () => {
                if (failures.Count > 0) {
                    throw failures.Dequeue();
                }
                writes++;
            },
            waits.Add);
        Assert.Equal(1, writes);
        Assert.Equal(new[] { 10, 20 }, waits);

        int attempts = 0;
        Assert.Same(denied, Assert.Throws<Win32Exception>(() =>
            ClassicEventWriter.ExecuteWriteWithRetry(
                () => {
                    attempts++;
                    throw denied;
                },
                static _ => { })));
        Assert.Equal(4, attempts);

        foreach (Exception other in new Exception[] {
                     new Win32Exception(1717),
                     new InvalidOperationException("The source is not registered.")
                 }) {
            attempts = 0;
            Assert.Same(other, Assert.ThrowsAny<Exception>(() =>
                ClassicEventWriter.ExecuteWriteWithRetry(
                    () => {
                        attempts++;
                        throw other;
                    },
                    static _ => { })));
            Assert.Equal(1, attempts);
        }
    }

    [Fact]
    public void ALogThatDeniesWritingStillReportsAccessDenied() {
        if (!OperatingSystem.IsWindows() || !TestEnv.IsAdmin()) return;

        using IDisposable isolation = TestClassicEventLogIsolation.Acquire();
        string logName = "EVX" + Guid.NewGuid().ToString("N") + "Denied";
        try {
            ClassicEventLogManager.EnsureLog(new ClassicEventLogConfiguration {
                LogName = logName,
                SourceName = logName
            });
            using (var configuration = new EventLogConfiguration(logName)) {
                // Administrators and the system may read and clear, but not write.
                configuration.SecurityDescriptor = "O:BAG:SYD:(A;;0x5;;;BA)(A;;0x5;;;SY)";
                configuration.SaveChanges();
            }

            using ClassicEventWriter writer = ClassicEventWriter.Open(logName, logName);
            Exception failure = Assert.ThrowsAny<Exception>(() => writer.Write("denied", 1));

            var native = (failure as Win32Exception ?? failure.InnerException) as Win32Exception;
            Assert.Equal(5, native?.NativeErrorCode);
        } finally {
            if (ClassicEventLogManager.LogExists(logName)) {
                ClassicEventLogManager.RemoveLog(logName);
            }
        }
    }

    [Fact]
    public void ManifestWritesKeepActivityIdsAndRevealADisabledChannel() {
        if (!OperatingSystem.IsWindows() || !TestEnv.IsAdmin()) return;

        string providerName = "EVX" + Guid.NewGuid().ToString("N");
        string enabledLog = providerName + "/Operational";
        string disabledLog = providerName + "/Disabled";
        string packagePath = Path.Combine(Path.GetTempPath(), providerName + ".evxprovider");
        EventProviderChannelDefinition disabled =
            EventProviderChannelDefinition.Operational("Disabled", disabledLog);
        disabled.Enabled = false;
        EventProviderDefinition provider = EventProviderDefinition
            .Create(providerName, Guid.NewGuid(), "1.0.0")
            .AddChannel(EventProviderChannelDefinition.Operational("Operational", enabledLog))
            .AddChannel(disabled)
            .AddEvent(CreateEvent("Recorded", 1, "Operational"))
            .AddEvent(CreateEvent("Lost", 2, "Disabled"));
        bool installed = false;
        try {
            EventProviderPackageBuilder.Build(provider, packagePath);
            EventProviderPackageManager.Install(packagePath);
            installed = true;
            Guid activity = Guid.NewGuid();
            Guid related = Guid.NewGuid();
            var values = new Dictionary<string, object?> { ["Name"] = "dictionary" };

            using (ResolvedManifestEventWriter writer =
                   ResolvedManifestEventWriter.Open(providerName, "Recorded")) {
                AssertRecorded(writer.Write(values, activity, related));
                AssertRecorded(writer.Write(new Payload { Name = "typed" }, activity));
                AssertRecorded(ManifestEventWriter.Write(new ManifestEventWriteRequest {
                    ProviderName = providerName,
                    Id = 1,
                    Payload = new object?[] { "request" },
                    ActivityId = activity,
                    RelatedActivityId = related
                }));
            }
            using (ResolvedManifestEventWriter writer =
                   ResolvedManifestEventWriter.Open(providerName, "Lost")) {
                ManifestEventWriteResult lost = writer.Write(values);
                Assert.True(lost.Success);
                Assert.False(lost.HasListener);
            }

            IReadOnlyList<EventObject> events = ReadAll(enabledLog, 3);
            Assert.Equal(
                new[] { "dictionary", "typed", "request" },
                events.Select(static item => item.Data["Name"]));
            Assert.All(events, item => Assert.Equal(activity, item.ActivityId));
            Assert.Equal(
                new Guid?[] { related, null, related },
                events.Select(static item => item.RelatedActivityId));
        } finally {
            if (installed) {
                EventProviderPackageManager.Uninstall(providerName, removeFiles: true);
            }
            File.Delete(packagePath);
        }
    }

    private static void AssertRecorded(ManifestEventWriteResult result) {
        Assert.True(result.Success);
        Assert.True(result.HasListener);
    }

    private static EventProviderEventDefinition CreateEvent(string name, int id, string channel) {
        EventProviderEventDefinition definition =
            EventProviderEventDefinition.FromType<Payload>(name, id, channel);
        definition.Messages["en-US"] = "{Name}";
        return definition;
    }

    // Channel delivery is asynchronous.
    private static IReadOnlyList<EventObject> ReadAll(string logName, int expected) {
        EventObject[] events = Array.Empty<EventObject>();
        for (int attempt = 0; attempt < 50; attempt++) {
            events = EventLogEngine
                .ReadChannel(new EventLogChannelQuery(logName) {
                    ReadMode = EventReadMode.Full,
                    Oldest = true
                })
                .ToArray();
            if (events.Length >= expected) {
                break;
            }
            Thread.Sleep(100);
        }
        Assert.Equal(expected, events.Length);
        return events;
    }

    private sealed class Payload {
        [EventProviderPayloadField(0)]
        public string Name { get; init; } = string.Empty;
    }
}
