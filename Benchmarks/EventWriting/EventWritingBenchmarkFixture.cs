using System.Diagnostics;
using EventViewerX;
using EventViewerX.Providers;

/// <summary>Typed form of the benchmark event.</summary>
public sealed class BenchmarkPayload {
    [EventProviderPayloadField(0)]
    public string Marker { get; init; } = string.Empty;

    [EventProviderPayloadField(1)]
    public uint Index { get; init; }
}

/// <summary>Elapsed time and rejected writes of one C# sample.</summary>
public sealed record EventWritingSample(double ElapsedMilliseconds, int Rejected);

/// <summary>C# write paths measured by the event writing benchmark.</summary>
public static class EventWritingBenchmarkFixture {
    public static EventWritingSample Run(
        string engine,
        int count,
        string marker,
        string logName,
        string providerName) {

        return engine switch {
            "ClassicOneOff" => Measure(count, index => {
                ClassicEventLogManager.Write(new ClassicEventWriteRequest {
                    SourceName = logName,
                    LogName = logName,
                    Message = Message(marker, index),
                    EventId = 1000
                });
                return true;
            }),
            "ClassicWriter" => MeasureClassicWriter(count, marker, logName),
            "DotNetEventLogOneOff" => Measure(count, index => {
                using var log = new EventLog(logName, ".", logName);
                log.WriteEntry(Message(marker, index), System.Diagnostics.EventLogEntryType.Information, 1000);
                return true;
            }),
            "DotNetEventLogReused" => MeasureDotNet(count, marker, logName),
            "ManifestOneOff" => Measure(count, index =>
                ManifestEventWriter.Write(new ManifestEventWriteRequest {
                    ProviderName = providerName,
                    Id = 1000,
                    Payload = new object?[] { marker, (uint)index }
                }).Success),
            "ManifestDefinition" => MeasureDefinition(count, marker, providerName),
            "ManifestDictionary" => MeasureResolved(count, providerName, (writer, index) =>
                writer.Write(new Dictionary<string, object?> {
                    ["Marker"] = marker,
                    ["Index"] = (uint)index
                }).Success),
            "ManifestTyped" => MeasureResolved(count, providerName, (writer, index) =>
                writer.Write(new BenchmarkPayload {
                    Marker = marker,
                    Index = (uint)index
                }).Success),
            _ => throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown engine.")
        };
    }

    private static string Message(string marker, int index) => $"{marker}|{index}";

    private static EventWritingSample MeasureClassicWriter(int count, string marker, string logName) {
        var stopwatch = Stopwatch.StartNew();
        using var writer = ClassicEventWriter.Open(logName, logName);
        for (int index = 0; index < count; index++) {
            writer.Write(Message(marker, index), 1000);
        }
        return new EventWritingSample(stopwatch.Elapsed.TotalMilliseconds, 0);
    }

    private static EventWritingSample MeasureDotNet(int count, string marker, string logName) {
        var stopwatch = Stopwatch.StartNew();
        using var log = new EventLog(logName, ".", logName);
        for (int index = 0; index < count; index++) {
            log.WriteEntry(Message(marker, index), System.Diagnostics.EventLogEntryType.Information, 1000);
        }
        return new EventWritingSample(stopwatch.Elapsed.TotalMilliseconds, 0);
    }

    private static EventWritingSample MeasureDefinition(int count, string marker, string providerName) {
        ManifestEventDefinition? definition = null;
        return Measure(count, index => {
            definition ??= ManifestEventWriter.ResolveDefinition(
                new ManifestEventWriteRequest { ProviderName = providerName, Id = 1000 });
            return ManifestEventWriter.Write(definition, new object?[] { marker, (uint)index }).Success;
        });
    }

    private static EventWritingSample MeasureResolved(
        int count,
        string providerName,
        Func<ResolvedManifestEventWriter, int, bool> write) {

        // Opening is part of the measured time, as for the classic writer.
        var stopwatch = Stopwatch.StartNew();
        using var writer = ResolvedManifestEventWriter.Open(providerName, 1000);
        int rejected = 0;
        for (int index = 0; index < count; index++) {
            if (!write(writer, index)) {
                rejected++;
            }
        }
        return new EventWritingSample(stopwatch.Elapsed.TotalMilliseconds, rejected);
    }

    private static EventWritingSample Measure(int count, Func<int, bool> write) {
        int rejected = 0;
        var stopwatch = Stopwatch.StartNew();
        for (int index = 0; index < count; index++) {
            if (!write(index)) {
                rejected++;
            }
        }
        return new EventWritingSample(stopwatch.Elapsed.TotalMilliseconds, rejected);
    }
}
