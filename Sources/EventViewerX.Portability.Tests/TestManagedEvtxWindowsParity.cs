using System.Diagnostics.Eventing.Reader;
using System.Runtime.Versioning;
using System.Xml.Linq;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestManagedEvtxWindowsParity {
    [WindowsTheory]
    [InlineData("Active Directory Web Services.evtx")]
    [InlineData("NamedFilterExamples.evtx")]
    [InlineData("ForwardedEvents-Literal-Sanitized.evtx")]
    public void RetainedFilesMatchTheWindowsEventingApi(string fileName) {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

        XElement[] expected = ReadWindows(path);
        XElement[] actual = TemporaryEvtx.Read(File.ReadAllBytes(path))
            .Select(static record => XElement.Parse(record.RawXml)).ToArray();

        Assert.NotEmpty(expected);
        Assert.Equal(expected.Length, actual.Length);
        for (int index = 0; index < expected.Length; index++) {
            Assert.Equal(Describe(expected[index]), Describe(actual[index]));
        }
    }

    [SupportedOSPlatform("windows")]
    private static XElement[] ReadWindows(string path) {
        var records = new List<XElement>();
        using var reader = new EventLogReader(new EventLogQuery(path, PathType.FilePath));
        while (reader.ReadEvent() is { } record) {
            using (record) {
                records.Add(XElement.Parse(record.ToXml()));
            }
        }
        return records.ToArray();
    }

    // Windows writes carriage returns unescaped, so XML parsing turns its CRLF into LF.
    private static IEnumerable<string> Describe(XElement root) =>
        root.DescendantsAndSelf().Select(static element =>
            $"{element.Name} [{string.Join("|", element.Attributes().Select(static item => $"{item.Name}={item.Value}").Order(StringComparer.Ordinal))}] " +
            string.Concat(element.Nodes().OfType<XText>().Select(static text => text.Value)).Replace("\r\n", "\n"));

    private sealed class WindowsTheoryAttribute : TheoryAttribute {
        public WindowsTheoryAttribute() {
            if (!OperatingSystem.IsWindows()) { Skip = "Compares with the Windows Event Log API."; }
        }
    }
}
