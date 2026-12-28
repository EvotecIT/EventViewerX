using System.Text;
using EventViewerX.Exports;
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

    private sealed class FlushCountingStream : MemoryStream {
        internal int Flushes { get; private set; }

        public override void Flush() => Flushes++;
    }
}
