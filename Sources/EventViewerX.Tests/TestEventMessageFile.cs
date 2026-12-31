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
    public void SharedTextsAreAsNewAsTheirLastComputer() {
        EventProviderMessages Saved(string computer, string text, int day) {
            EventProviderMessages messages = Messages(computer, text);
            messages.CapturedUtc = new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc);
            return messages;
        }
        var file = new EventMessageFile();
        file.Add(Saved("SRV1", "first", 1));
        file.Add(Saved("SRV2", "second", 2));
        file.Add(Saved("SRV3", "first", 3));

        Assert.Equal("first", file.Find("Contoso", null, "OTHER", "en-US", null, 7, 1, null)!.Events[0].Text);
    }

    [Fact]
    public void AReplacedTextCountsAtOnce() {
        EventProviderMessages messages = Messages("SRV1", "old");
        Assert.Equal("old", messages.Format(7, 1, null, Array.Empty<string>()));

        messages.Events[0] = new EventProviderMessage { Id = 7, Version = 1, Text = "new" };

        Assert.Equal("new", messages.Format(7, 1, null, Array.Empty<string>()));

        messages.Events.Add(new EventProviderMessage { Id = 8, Version = 1, Text = "eight" });
        Assert.Equal("new", messages.Format(7, 1, null, Array.Empty<string>()));
        messages.Events.Reverse();
        Assert.Equal("new", messages.Format(7, 1, null, Array.Empty<string>()));
    }

    [Fact]
    public void TextsThatShareANumberAreFoundAfterTheirOrderChanges() {
        var messages = new EventProviderMessages {
            ProviderName = "Contoso",
            Events = {
                new EventProviderMessage { Id = 7, Version = 0, Qualifiers = 0x4000, Text = "started" },
                new EventProviderMessage { Id = 7, Version = 0, Qualifiers = 0xC000, Text = "failed" }
            }
        };
        Assert.Equal("started", messages.Format(7, 0, 0x4000, Array.Empty<string>()));

        messages.Events.Reverse();

        Assert.Equal("started", messages.Format(7, 0, 0x4000, Array.Empty<string>()));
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
        EventProviderMessages messages = Messages("SRV1", "%1 %2 %3 %4 %5 %6 (%)");
        messages.Events[0].Formats = EventMessageCapture.Formats("<template><data outType='win:HexInt32'/><data outType='xs:int'/><data outType='win:HexInt32'/><data outType='win:HexInt32'/><data inType='win:Binary' outType='xs:hexBinary'/><data inType='win:FILETIME'/></template>");

        Assert.Equal("0xDF80 57216 0xFFFFFFFF 0x73C4 0x00A4 2026-01-31T08:00:00.123456700Z (%)",
            messages.Format(7, 1, null, new[] { "57216", "57216", "-1", "0x73c4", "00A4", "2026-01-31T08:00:00.1234567Z" }));
    }

    [Theory]
    [InlineData(false, "5000", "Absent")]
    [InlineData(false, "7", "7")]
    [InlineData(true, "0x3", "Read,Write")]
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
    public void ALanguageThatLacksTheEventDoesNotHideTheOneThatHasIt() {
        var file = new EventMessageFile();
        EventProviderMessages traditional = Messages("srv1", "seven");
        traditional.Culture = "zh-Hant";
        file.Add(traditional);
        file.Add(new EventProviderMessages { ProviderName = "Contoso", Culture = "zh-Hans", Computers = { "srv1" }, CapturedUtc = DateTime.MaxValue, Events = { new EventProviderMessage { Id = 8, Version = 0, Text = "eight" } } });

        Assert.Same(traditional, file.Find("Contoso", null, "srv1", "zh-Hant", null, 7, 1, null));
        Assert.Same(traditional, file.Find("Contoso", null, "srv1", "zh-Hans", null, 7, 1, null));
        Assert.Equal("zh-Hans", file.Find("Contoso", null, "srv1", "de-DE", "zh-Hans", 8, 0, null)!.Culture);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFailedReadKeepsTheEarlierTextsWhateverOtherComputersHave(bool otherFirst) {
        EventProviderMessages other = Messages("SRV2", "new");
        EventProviderMessages earlier = Messages("SRV1", "old");
        earlier.Events.Add(new EventProviderMessage { Id = 8, Version = 0, Text = "eight" });
        earlier.Events.Add(new EventProviderMessage { Id = 9, Version = 0, Text = "State: %1", ValueNames = new() { [1] = "State" } });
        earlier.ValueNames["State"] = new EventValueNames { Names = { [1] = "Running" } };
        var file = new EventMessageFile { Providers = otherFirst ? new() { other, earlier } : new() { earlier, other } };
        EventProviderMessages partial = Messages("SRV1", "new");
        partial.ValueNames["State"] = new EventValueNames();
        partial.Events.Add(new EventProviderMessage { Id = 9, Version = 0, Text = "State: %1" });
        partial.Diagnostics = new[] { "Its message table could not be read." };

        file.Add(partial);

        EventProviderMessages kept = Assert.Single(file.Providers, static item => item.Computers.Contains("SRV1"));
        Assert.Equal(new[] { "new", "State: %1", "eight" }, kept.Events.Select(static item => item.Text));
        Assert.Equal("State: Running", kept.Format(9, 0, null, new[] { "1" }));
        Assert.Equal(new[] { "SRV2" }, other.Computers);
    }

    [Fact]
    public void AFileThatCouldNotBeOpenedAgainIsNotWritten() {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + EventMessageFile.Extension);
        try {
            var file = new EventMessageFile();
            file.Add(Messages("SRV1", "old"));
            file.Save(path);
            file.Add(Messages("SRV2", new string('x', 20_000)));

            Assert.Throws<InvalidDataException>(() => file.Save(path, maximumSize: 10_000));
            Assert.Equal("old", Assert.Single(EventMessageFile.Open(path).Providers).Events[0].Text);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ATextWithoutVersionAndQualifiersIsFound() {
        var messages = new EventProviderMessages { ProviderName = "Contoso", Events = { new EventProviderMessage { Id = 7, Text = "seven" } } };

        Assert.Equal("seven", messages.Format(7, null, null, Array.Empty<string>()));
    }

    [Theory]
    [InlineData("Started 100%% by %1.", "Started 100% by %1.", EventMessageRenderStatus.MessageResourceUnavailable)]
    [InlineData("Started 100%%.", "Started 100%.", EventMessageRenderStatus.Rendered)]
    [InlineData("Started.%0 Not shown %1", "Started.", EventMessageRenderStatus.Rendered)]
    public void AnEventWithoutItsXmlSaysWhetherItsMessageIsComplete(string text, string expected, EventMessageRenderStatus status) {
        var file = new EventMessageFile();
        file.Add(Messages("SRV1", text));
        var record = new SavedEventRecord {
            EventId = 7, Version = 1, ProviderName = file.Providers[0].ProviderName, Channel = "System", Computer = "SRV1", TimeCreatedUtc = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)
        };

        EventObject shown = record.ToEventObject("fixture.evtx", EventReadMode.Message, file);

        Assert.Equal((expected, status), (shown.Message, shown.MessageRenderStatus));
        // A reader can return the same record for the next query.
        Assert.Equal(string.Empty, record.Message);
        Assert.Equal(string.Empty, record.ToEventObject("fixture.evtx", EventReadMode.Message).Message);
    }

    [Theory]
    [InlineData(false, 5000, 5000)]
    [InlineData(true, 5000, 120000)]
    [InlineData(true, 300000, 300000)]
    public void EventsOfAProviderGetTheLongerTimeLimit(bool includeEvents, int connection, int expected) =>
        Assert.Equal(expected, new EventLogCatalogQuery { IncludeEvents = includeEvents, ConnectionTimeoutMilliseconds = connection }.ProviderTimeoutMilliseconds);

    [Fact]
    public void AFailedReadKeepsTheEarlierTexts() {
        var file = new EventMessageFile();
        EventProviderMessages good = Messages("srv1", "old");
        good.Codes[2313] = "Wrong password";
        good.Events.Add(new EventProviderMessage { Id = 8, Version = 0, Text = "eight" });
        file.Add(good);
        file.Add(good);
        file.Add(new EventProviderMessages { ProviderName = "Contoso", Culture = good.Culture, Computers = { "srv1" }, Diagnostics = new[] { "Access is denied" } });

        Assert.Equal("srv1", Assert.Single(Assert.Single(file.Providers).Computers));
        EventProviderMessages partial = Messages("srv1", "new");
        partial.Codes.Clear();
        partial.Diagnostics = new[] { "Access is denied" };
        file.Add(partial);

        EventProviderMessages kept = Assert.Single(file.Providers);
        Assert.Equal(new[] { "new", "eight" }, kept.Events.Select(static item => item.Text));
        Assert.Equal("Wrong password", kept.Codes[2313]);
    }

    [Theory]
    [InlineData("{\"Format\":1,\"Providers\":[null]}")]
    [InlineData("{\"Format\":1,\"Providers\":[{\"ProviderName\":\"Contoso\",\"Computers\":null}]}")]
    [InlineData("{\"Format\":1,\"Providers\":[{\"ProviderName\":\"Contoso\",\"Events\":[{\"Id\":1,\"Text\":null}]}]}")]
    [InlineData("{\"Format\":1,\"Providers\":[{\"ProviderName\":\"Contoso\",\"Events\":[{\"Id\":1,\"Text\":\"%1\",\"ValueNames\":{\"1\":null}}]}]}")]
    [InlineData("{\"Format\":1,\"Providers\":[{\"ProviderName\":\"Contoso\",\"Tasks\":{\"1\":null}}]}")]
    public void AnIncompleteFileIsRefused(string json) {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + EventMessageFile.Extension);
        try {
            using (var packed = new System.IO.Compression.GZipStream(File.Create(path), System.IO.Compression.CompressionLevel.Fastest)) {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
                packed.Write(bytes, 0, bytes.Length);
            }
            Assert.Throws<InvalidDataException>(() => EventMessageFile.Open(path));
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ComparingListsNewGoneAndChangedTexts() {
        var before = new EventMessageFile();
        EventProviderMessages old = Messages("srv1", "old");
        old.Events.Add(new EventProviderMessage { Id = 8, Version = 0, Text = "gone" });
        before.Add(old);
        before.Add(new EventProviderMessages { ProviderName = "OnlyBefore", Computers = { "srv1" }, Events = { new EventProviderMessage { Id = 1, Text = "x" } } });
        var after = new EventMessageFile();
        EventProviderMessages now = Messages("srv1", "new");
        now.Events.Add(new EventProviderMessage { Id = 9, Version = 0, Text = "added" });
        after.Add(now);

        Assert.Equal(new[] { "7 Changed old new", "8 Removed gone ", "9 Added  added" }, EventMessageChange.Compare(before, after).Select(static item => $"{item.Id} {item.Change} {item.Before} {item.After}"));
        Assert.Empty(EventMessageChange.Compare(after, after));
        Assert.Empty(EventMessageChange.Compare(before, after, currentComputer: "srv2"));
    }

    [Fact]
    public void TextsOfTheSameComputerAndLanguageComeFirst() {
        var file = new EventMessageFile();
        foreach ((string computer, string culture, string text) in new[] { ("srv1", "en-US", "one"), ("srv2", "en-US", "two"), ("srv1", "de-DE", "drei") }) {
            EventProviderMessages messages = Messages(computer, text);
            messages.Culture = culture;
            messages.CapturedUtc = new DateTime(2026, 1, 1 + file.Providers.Count, 0, 0, 0, DateTimeKind.Utc);
            file.Add(messages);
        }

        Assert.Equal("one", Text("SRV1.contoso.com", "en-GB"));
        Assert.Equal("two", Text("srv9.contoso.com", "en-US"));
        Assert.Equal("drei", Text("srv1", "de-AT"));
        Assert.Null(file.Find("Fabrikam", null, "srv1", "en-US", null, 7, 1, null));

        string Text(string computer, string language) => file.Find("Contoso", null, computer, language, null, 7, 1, null)!.Events[0].Text;
    }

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
        Assert.True(compared > 0);
        Assert.Empty(different);
    }

    private static string Plain(string text) => string.Concat(text.Where(static character => !char.IsWhiteSpace(character) && character is not '\u200e' and not '\u200f'));

    private static EventProviderMessages Messages(string computer, string text) => new() {
        ProviderName = "Contoso", Computers = { computer }, Events = { new EventProviderMessage { Id = 7, Version = 1, Text = text } }
    };

    [Fact]
    public void EventsWithTheSameIdentifierAndVersionKeepTheirOwnTexts() {
        EventProviderEventMetadataSnapshot Event(long id, string text) => new(id, 0, "Application", null, null, null, null, Array.Empty<long>(), string.Empty, text);
        var messages = new EventProviderMessages { ProviderName = "Contoso" };
        messages.Events.AddRange(EventMessageCapture.Texts(new[] { Event(0x40000007, "started"), Event(0xC0000007, "failed"), Event(0x40000008, "other") }));

        Assert.Equal("started", messages.Format(7, 0, 0x4000, Array.Empty<string>()));
        Assert.Equal("failed", messages.Format(7, 0, 0xC000, Array.Empty<string>()));
        Assert.NotNull(messages.Format(7, 0, null, Array.Empty<string>()));
        Assert.Equal("other", messages.Format(8, 0, null, Array.Empty<string>()));
    }

    [Fact]
    public void AnEventThatReplacesAnotherOneIsFound() {
        EventProviderMessages messages = Messages("SRV1", "seven");
        Assert.Null(messages.Format(8, 1, null, Array.Empty<string>()));

        messages.Events[0] = new EventProviderMessage { Id = 8, Version = 1, Text = "eight" };

        Assert.Equal("eight", messages.Format(8, 1, null, Array.Empty<string>()));
        Assert.Null(messages.Format(7, 1, null, Array.Empty<string>()));
    }
}
