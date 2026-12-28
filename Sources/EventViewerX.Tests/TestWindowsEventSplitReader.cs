using System.Runtime.InteropServices;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>
/// The parts normally read a remote log. A saved file is read through the same Windows calls, so it can stand in for one.
/// </summary>
public sealed class TestWindowsEventSplitReader {
    private const int First = WindowsEventHandleEnumerator.BatchSize;
    private const int Chunk = WindowsEventSplitReader.ChunkSize;

    public static IEnumerable<object[]> Remaining() {
        foreach (bool newestFirst in new[] { true, false }) {
            // Shorter than the parts need, so one part reads everything.
            foreach (int count in new[] { 0, 1, Chunk, 2 * Chunk, 3 * Chunk }) {
                yield return new object[] { newestFirst, count };
            }
            // Ends within a chunk, exactly at its end, and right behind it.
            foreach (int count in new[] { 3 * Chunk + 1, 4 * Chunk - 1, 4 * Chunk, 4 * Chunk + 1, 5 * Chunk, 9 * Chunk + 7 }) {
                yield return new object[] { newestFirst, count };
            }
        }
    }

    [Theory]
    [MemberData(nameof(Remaining))]
    public void PartsReturnTheEventsAndOrderOfASingleRead(bool newestFirst, int remaining) {
        NativeEventQuery query = CreateQuery(newestFirst, maximumEvents: 0);
        List<string> all = ReadAll(query);
        Assert.True(all.Count > First + remaining, $"The log has only {all.Count} events.");

        Assert.Equal(all.Skip(all.Count - remaining), ReadInParts(query, all.Count - remaining));
    }

    [Theory]
    [InlineData(Chunk)]
    [InlineData(Chunk + 1)]
    [InlineData(3 * Chunk)]
    [InlineData(5 * Chunk + 3)]
    public void PartsStopAtTheLimit(int wanted) {
        List<string> all = ReadAll(CreateQuery(newestFirst: true, maximumEvents: 0));

        List<string> events = ReadInParts(CreateQuery(newestFirst: true, maximumEvents: First + wanted), First);

        // One chunk needs no parts, so nothing is read in parts there.
        Assert.Equal(wanted == Chunk ? Array.Empty<string>() : all.Skip(First).Take(wanted), events);
    }

    [Fact]
    public void CancellationEndsAReadThatStillHasEvents() {
        using var cancellation = new CancellationTokenSource();
        NativeEventQuery query = CreateQuery(newestFirst: true, maximumEvents: 0);
        using WindowsEventNativeMethods.EventHandle handle = Open(query);
        var handles = new IntPtr[First];
        Assert.Equal(First, WindowsEventHandleEnumerator.ReadNext(handle, query, handles, First, cancellation.Token));
        using WindowsEventSplitReader reader =
            WindowsEventSplitReader.TryStart(query, handles[First - 1], First, cancellation.Token)!;
        Close(handles, First);
        Assert.True(reader.TryTake(handles, out int count));
        Close(handles, count);

        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => reader.TryTake(handles, out _));
    }

    [Theory]
    [InlineData("<QueryList><Query Id='0' Path='Security'><Select Path='Security'>*</Select></Query></QueryList>", true)]
    [InlineData("<QueryList><Query Id='0' Path='Security'><Select Path='Security'>*[System[EventID=1]]</Select></Query></QueryList>", false)]
    [InlineData("<QueryList><Query Id='0' Path='Security'><Select Path='Security'>*</Select><Suppress Path='Security'>*[System[EventID=1]]</Suppress></Query></QueryList>", false)]
    [InlineData("<QueryList><Query Id='0' Path='Security'><Select Path='Security'>*</Select><Select Path='System'>*</Select></Query></QueryList>", false)]
    [InlineData("<QueryList><Query Id='0'><Select Path='Security'>*</Select></Query><Query Id='1'><Select Path='System'>*</Select></Query></QueryList>", false)]
    public void OnlyAQueryListForOneWholeLogIsReadInParts(string queryList, bool expected) {
        Assert.Equal(expected, WindowsEventSplitReader.SelectsOneWholeLog(queryList));
    }

    private static List<string> ReadInParts(NativeEventQuery query, int skip) {
        using WindowsEventNativeMethods.EventHandle handle = Open(query);
        using var renderer = new WindowsEventXmlRenderer();
        var handles = new IntPtr[First];
        var events = new List<string>();
        int count = 0;
        for (int read = 0; read < skip; read += count) {
            Close(handles, count);
            count = WindowsEventHandleEnumerator.ReadNext(
                handle, query, handles, Math.Min(First, skip - read), CancellationToken.None);
        }
        using WindowsEventSplitReader? reader =
            WindowsEventSplitReader.TryStart(query, handles[count - 1], skip, CancellationToken.None);
        Close(handles, count);
        if (reader != null && !reader.TryTake(handles, out count)) {
            // Only a log that ends here may refuse, so the query of the caller has nothing left either.
            Assert.Equal(0, WindowsEventHandleEnumerator.ReadNext(handle, query, handles, First, CancellationToken.None));
            return events;
        }
        while (reader != null && count > 0) {
            for (int index = 0; index < count; index++) {
                events.Add(renderer.Render(handles[index]));
            }
            Close(handles, count);
            Assert.True(reader.TryTake(handles, out count));
        }
        return events;
    }

    private static List<string> ReadAll(NativeEventQuery query) {
        using WindowsEventNativeMethods.EventHandle handle = Open(query);
        using var renderer = new WindowsEventXmlRenderer();
        var handles = new IntPtr[First];
        var events = new List<string>();
        int count;
        while ((count = WindowsEventHandleEnumerator.ReadNext(handle, query, handles, First, CancellationToken.None)) > 0) {
            for (int index = 0; index < count; index++) {
                events.Add(renderer.Render(handles[index]));
            }
            Close(handles, count);
        }
        return events;
    }

    private static NativeEventQuery CreateQuery(bool newestFirst, long maximumEvents) => new(
        IntPtr.Zero,
        Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "Active Directory Web Services.evtx")),
        "*",
        WindowsEventNativeMethods.QueryFlags.FilePath |
        (newestFirst ? WindowsEventNativeMethods.QueryFlags.ReverseDirection : 0),
        "test log",
        maximumEvents: maximumEvents,
        maximumConcurrency: 4);

    private static WindowsEventNativeMethods.EventHandle Open(NativeEventQuery query) {
        WindowsEventNativeMethods.EventHandle handle =
            WindowsEventNativeMethods.EvtQuery(query.Session, query.Path, query.XPath, query.Flags);
        Assert.False(handle.IsInvalid, $"Error {Marshal.GetLastWin32Error()}");
        return handle;
    }

    private static void Close(IntPtr[] handles, int count) {
        for (int index = 0; index < count; index++) {
            WindowsEventNativeMethods.EvtClose(handles[index]);
        }
    }
}
