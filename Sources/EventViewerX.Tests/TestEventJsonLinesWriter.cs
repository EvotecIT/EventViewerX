using System.Text;
using EventViewerX.Exports;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestEventJsonLinesWriter {
    [Fact]
    public void LeavesFlushingToTheEndOfTheExport() {
        using var stream = new FlushCountingStream();
        using var writer = new EventJsonLinesWriter(stream);
        string path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "Active Directory Web Services.evtx"));

        foreach (EventObject item in EventLogEngine.ReadFile(new EventLogFileQuery(path) { MaxEvents = 20 })) {
            writer.Write(item);
        }

        // A flush empties the buffer of the file, so one for every event would write every event to disk on its own.
        Assert.Equal(0, stream.Flushes);
        writer.Complete();
        Assert.Equal(1, stream.Flushes);
        Assert.Equal(20, Encoding.UTF8.GetString(stream.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void ExportsKeepAUserSidThatOnlyExistsAsText() {
        const string sid = "S-1-5-21-1000-2000-3000-1105";
        // Only Windows can turn the text into a SID object, so other systems have no other value.
        var source = new EventObject(new NativeEventMetadata(
            "Contoso", providerId: null, 7, qualifiers: null, level: 4, task: null, opcode: null, keywords: null,
            new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), recordId: 1, activityId: null, relatedActivityId: null,
            processId: null, threadId: null, "System", machineName: "srv1.contoso.com", userId: null, version: null, userIdText: sid),
            queriedMachine: "srv1.contoso.com", containerLog: "System");
        Assert.Null(source.UserId);
        using var json = new MemoryStream();
        using var csv = new MemoryStream();
        using (var writer = new EventJsonLinesWriter(json)) { writer.Write(source); writer.Complete(); }
        using (var writer = new EventCsvWriter(csv)) { writer.Write(source); writer.Complete(); }

        Assert.Contains(sid, Encoding.UTF8.GetString(json.ToArray()), StringComparison.Ordinal);
        Assert.Contains(sid, Encoding.UTF8.GetString(csv.ToArray()), StringComparison.Ordinal);
    }

    private sealed class FlushCountingStream : MemoryStream {
        internal int Flushes { get; private set; }

        public override void Flush() => Flushes++;
    }
}
