using System.Text;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestManagedEvtxRuleFilter {
    [Theory]
    [InlineData("Active Directory Web Services.evtx")]
    [InlineData("NamedFilterExamples.evtx")]
    [InlineData("NamedFilterExamples-Truncated.evtx")]
    [InlineData("ForwardedEvents-Literal-Sanitized.evtx")]
    public void RulesSeeTheFieldsOfTheCompleteEvent(string fixture) =>
        RuleFilterCheck.AssertSameEvents(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));

    [Theory]
    [InlineData(1, "User", "alice")]
    [InlineData(1, "User", "")]
    [InlineData(1, "User", "a <b> & \"c\" ]]>")]
    [InlineData(1, "User", " spaces \r\n around ")]
    [InlineData(1, "Channel", "replaced by the value of the event")]
    [InlineData(1, "SubjectUserName", " alice ")]
    [InlineData(1, "SourceNetworkAddress", "192.0.2.1")]
    [InlineData(1, " User ", "alice")]
    // The event also gets a field for each line with a colon, so a name that is missing is not certain.
    [InlineData(0, "User", "Group: one\r\nOwner: two")]
    // Values without a name get one from their position or their text.
    [InlineData(0, "", "alice")]
    [InlineData(0, null, "alice")]
    public void OnlyCertainLookupsReplaceTheCompleteEvent(int rejected, string? name, string value) {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data
            .Element("Data", text => text.Text("first"), [("Name", item => item.Text("Before"))])
            .Element("Data", text => text.Substitution(0), name == null ? null : [("Name", item => item.Text(name))]),
            (0x01, Encoding.Unicode.GetBytes(value)));

        Assert.Equal(rejected, Check(file));
    }

    [Fact]
    public void TheLastOfSeveralValuesWithOneNameIsUsed() {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data
            .Element("Data", text => text.Text("one"), [("Name", item => item.Text("User"))])
            .Element("Data", text => text.Text("two"), [("Name", item => item.Text("USER"))])
            .Element("Data", null, [("Name", item => item.Text("Empty"))]));
        file.AddTemplateEvent(static _ => { });

        Assert.Equal(2, Check(file));
    }

    private static int Check(SyntheticEvtx file) {
        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, file.ToArray());
        try {
            return RuleFilterCheck.AssertSameEvents(path);
        } finally {
            File.Delete(path);
        }
    }
}
