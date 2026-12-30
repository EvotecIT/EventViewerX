using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventMessageFile {
    [Theory]
    [InlineData("%1 signed in to %2.%n", "ann signed in to srv1.")]
    [InlineData("Reason:%t%3%rEnd", "Reason:\tUnknown user name. (%%99)\rEnd")]
    [InlineData("%%2313 at 100%% %1!s! %!%.", "Unknown user name. at 100% ann !.")]
    [InlineData("%1 %7 %12", "ann %7 %12")]
    [InlineData("%1%0 hidden", "ann")]
    [InlineData("ends with %", "ends with %")]
    public void WritesValuesIntoTheText(string text, string expected) =>
        Assert.Equal(expected, EventMessageFormatter.Format(text, new[] { "ann", "srv1", "%%2313 (%%99)" }, new Dictionary<uint, string> { [2313] = "Unknown user name.\r\n" }));

    [Fact]
    public void ComputersWithTheSameTextsShareThem() {
        var file = new EventMessageFile();
        file.Add(Messages("SRV1", "old"));
        file.Add(Messages("SRV2", "old"));
        Assert.Equal(new[] { "SRV1", "SRV2" }, Assert.Single(file.Providers).Computers);

        file.Add(Messages("srv1", "new"));
        Assert.Equal(new[] { "SRV2:old", "srv1:new" }, file.Providers.Select(static item => $"{item.Computers.Single()}:{item.Events[0].Text}"));

        file.Add(Messages("SRV2", "new"));
        Assert.Equal(new[] { "srv1", "SRV2" }, Assert.Single(file.Providers).Computers);
    }

    [Fact]
    public void ASavedFileHasTheSameTexts() {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + EventMessageFile.Extension);
        try {
            var file = new EventMessageFile();
            file.Add(Messages("SRV1", "Service %1 żółw"));
            file.Save(path);
            file.Save(path);

            EventProviderMessages opened = Assert.Single(EventMessageFile.Open(path).Providers);
            Assert.True(opened.HasSameTexts(file.Providers[0]));
            Assert.Equal("Service DNS żółw", opened.Format(7, 1, null, new[] { "DNS" }));
            Assert.Null(opened.Format(7, 2, null, new[] { "DNS" }));

            File.WriteAllText(path, "not a message file");
            Assert.Throws<InvalidDataException>(() => EventMessageFile.Open(path));
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ShowsNumbersAsTheTemplateSays() {
        EventProviderMessages messages = Messages("SRV1", "%1 %2 %3");
        messages.Events[0].HexValues = EventMessageCapture.HexValues("<template><data outType='win:HexInt32'/><data outType='xs:int'/><data outType='win:HexInt32'/></template>");

        Assert.Equal("0xDF80 57216 0xFFFFFFFF", messages.Format(7, 1, null, new[] { "57216", "57216", "-1" }));
    }

    [Theory]
    [InlineData(false, "5000", "Absent")]
    [InlineData(false, "7", "7")]
    [InlineData(true, "0x3", "Read|Write")]
    public void ShowsWordsForNumbers(bool flags, string value, string expected) {
        EventProviderMessages messages = Messages("SRV1", "%1");
        messages.Events[0].ValueNames = new() { [1] = "States" };
        messages.ValueNames["States"] = new EventValueNames { Flags = flags, Names = flags ? new() { [1] = "Read", [2] = "Write" } : new() { [5000] = "Absent" } };

        Assert.Equal(expected, messages.Format(7, 1, null, new[] { value }));
    }

    [Theory]
    [InlineData("%SystemRoot%\\System32\\a.dll", "\\\\srv1\\admin$\\System32\\a.dll")]
    [InlineData("D:\\App\\a.dll", "\\\\srv1\\D$\\App\\a.dll")]
    public void ReadsProgramFilesOfAnotherComputerThroughItsShares(string path, string expected) =>
        Assert.Equal(expected, EventMessageCapture.OnComputer(path, "srv1"));

    [Fact]
    public void WritesTheMessagesThatWindowsWrites() {
        EventObject[] events = EventLogEngine.ReadChannel(new EventLogChannelQuery("System") { MaxEvents = 50, XPath = "*[System[Provider[@Name='Service Control Manager']]]", ReadMode = EventReadMode.Full }).ToArray();
        Dictionary<string, EventProviderMessages> providers = EventMessageCapture.Read(events.Select(static item => item.ProviderName).Distinct().ToArray())
            .ToDictionary(static item => item.ProviderName, StringComparer.OrdinalIgnoreCase);
        var different = new List<string>();
        int compared = 0;
        foreach (EventObject item in events.Where(static item => item.MessageRenderStatus == EventMessageRenderStatus.Rendered)) {
            XElement? data = XDocument.Parse(item.XMLData).Root!.Elements().FirstOrDefault(static node => node.Name.LocalName == "EventData");
            string? text = providers[item.ProviderName].Format(item.Id, item.Version, ushort.TryParse(item.Qualifiers, out ushort qualifiers) ? qualifiers : null, (data?.Elements() ?? Array.Empty<XElement>()).Select(static node => node.Value).ToArray());
            if (data != null && text != null && Plain(text) == Plain(item.Message)) { compared++; } else { different.Add($"{item.Message} <> {text} <> {item.XMLData}"); }
        }
        Assert.True(compared > 0, different.FirstOrDefault());
    }

    private static string Plain(string text) => string.Concat(text.Where(static character => !char.IsWhiteSpace(character) && character is not '\u200e' and not '\u200f'));

    private static EventProviderMessages Messages(string computer, string text) => new() {
        ProviderName = "Contoso", Computers = { computer }, Events = { new EventProviderMessage { Id = 7, Version = 1, Text = text } }
    };
}
