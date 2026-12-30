using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public class TestWindowsMessageTable {
    [Fact]
    public void ReadsTheTextsThatWindowsShows() {
        IReadOnlyDictionary<uint, string> texts = WindowsMessageTable.Read(@"%SystemRoot%\System32\kernel32.dll");

        // Access is denied, in the language of this computer.
        Assert.Equal(new Win32Exception(5).Message.TrimEnd(), texts[5].TrimEnd());
    }

    [Theory]
    [InlineData(@"%SystemRoot%\System32\msimsg.dll")]
    [InlineData(@"%SystemRoot%\System32\netevent.dll")]
    [InlineData(@"%SystemRoot%\System32\msobjs.dll")]
    public void ReadsProvidersThatWindowsListsNoEventsFor(string path) =>
        Assert.Contains(WindowsMessageTable.Read(path).Values, static text => text.Trim().Length > 0);

    [Fact]
    public void AMissingFileHasNoTexts() => Assert.Empty(WindowsMessageTable.Read(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dll")));

    [Fact]
    public void ADamagedBlockKeepsTheOthers() {
        byte[] table = Table((10, 11, new[] { "one", "two" }), (20, 20, new[] { "three" }));
        int second = BitConverter.ToInt32(table, 12) + BitConverter.ToUInt16(table, BitConverter.ToInt32(table, 12));
        table[second] = 0; table[second + 1] = 0;

        Assert.Equal(new[] { "one", "three" }, WindowsMessageTable.Parse(table).OrderBy(static pair => pair.Key).Select(static pair => pair.Value));
        for (int length = 0; length < table.Length; length++) { WindowsMessageTable.Parse(table.AsSpan(0, length)); }
    }

    private static byte[] Table(params (uint First, uint Last, string[] Texts)[] blocks) {
        var body = new List<byte>();
        var header = new List<byte>(BitConverter.GetBytes(blocks.Length));
        foreach ((uint first, uint last, string[] texts) in blocks) {
            header.AddRange(BitConverter.GetBytes(first).Concat(BitConverter.GetBytes(last)).Concat(BitConverter.GetBytes(4 + blocks.Length * 12 + body.Count)));
            foreach (string text in texts) {
                byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
                body.AddRange(BitConverter.GetBytes((ushort)(bytes.Length + 4)).Concat(BitConverter.GetBytes((ushort)1)).Concat(bytes));
            }
        }
        return header.Concat(body).ToArray();
    }
}
