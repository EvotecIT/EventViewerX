using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Xunit;

namespace EventViewerX.Tests {
    public class TestParseXml {
        [Fact]
        public void DataDictionaryIsCaseInsensitive() {
            const string xml = "<Event><EventData><Data Name='Key'>Value</Data></EventData></Event>";
            Dictionary<string, string> result = Parse(xml);
            Assert.Equal("Value", result["Key"]);
            Assert.Equal("Value", result["key"]);
        }

        [Fact]
        public void UserDataReadsFirstPayloadContainerAndNestedText() {
            const string xml = """
                <Event xmlns="urn:event">
                  <UserData>
                    <Audit xmlns="urn:audit">
                      <Field>one<Part>two</Part>three</Field>
                      <Other>Value</Other>
                    </Audit>
                    <Ignored xmlns="urn:ignored">
                      <Field>ignored</Field>
                    </Ignored>
                  </UserData>
                </Event>
                """;

            Dictionary<string, string> result = Parse(xml);

            Assert.Equal("onetwothree", result["Field"]);
            Assert.Equal("Value", result["Other"]);
        }

        [Fact]
        public void ColonSeparatedFieldsDoNotOverwriteNamedData() {
            const string xml = """
                <Event>
                  <EventData>
                    <Data Name="Key">Original</Data>
                    <Data>Key: Embedded
                Extra: Value</Data>
                    <Data />
                  </EventData>
                </Event>
                """;

            Dictionary<string, string> result = Parse(xml);

            Assert.Equal("Original", result["Key"]);
            Assert.Equal("Value", result["Extra"]);
            Assert.Contains("Key: Embedded", result["NoNameA0"]);
            Assert.Contains("Extra: Value", result["NoNameA0"]);
            Assert.DoesNotContain("NoNameA1", result.Keys);
        }

        [Theory]
        [InlineData(@"C:\Windows\System32")]
        [InlineData("http://contoso.example:8080/")]
        [InlineData("2026-12-11T15:30:00")]
        public void AColonInsideAValueMakesNoField(string value) =>
            Assert.Equal(new[] { "Name" }, Parse($"<Event><EventData><Data Name=\"Name\">{value}</Data></EventData></Event>").Keys);

        [Fact]
        public void RepeatedColonSeparatedFieldsKeepTheLastValue() {
            const string xml = """
                <Event>
                  <EventData>
                    <Data>Key: first
                Key: second</Data>
                  </EventData>
                </Event>
                """;

            Dictionary<string, string> result = Parse(xml);

            Assert.Equal("second", result["Key"]);
        }

        // A line break before EventData selects the general XML reader. Both readers must return the same values.
        [Theory]
        [InlineData("<Data Name='A'>x</Data><Data Name=\"B\" /><Data>first</Data><Data /><Data>third</Data>", 4)]
        [InlineData("<Data Name='A'>&lt;a&gt; &amp;amp; &quot;&apos;&#xD;&#xA;&#9;</Data><Data Name='B&amp;C'>x</Data>", 2)]
        [InlineData("<Data Name='A'>&#x41;</Data>", 1)]
        [InlineData("<Data Name='A'>one\r\ntwo\rthree</Data>", 1)]
        [InlineData("<Data Name='A\tB'>x</Data>", 1)]
        [InlineData("<Data Name='A'>one<b>two</b><!-- no --><![CDATA[<three>]]></Data>", 1)]
        [InlineData("<Data Name='A'>x</Data><Data Name='B'>bad]]>text</Data>", 1)]
        [InlineData("<Data Name='A'>x</Data><Data Name='B'>bad\u0001text</Data>", 1)]
        [InlineData("<Data Name='A'>x</Data><Data Name='B'>open", 1)]
        [InlineData("<Data Name='A'>first</Data><Data Name='a'>last</Data><Data>K: v</Data>", 3)]
        [InlineData("<param1>x</param1><param1>y</param1><Binary>0102</Binary><Data Type='Binary' Name='B'>FF</Data>", 3)]
        [InlineData("<x:Data xmlns:x='urn:x' Name='A'>x</x:Data><Data Other='y' Name = 'B'>y</Data >", 2)]
        public void SimpleEventDataReadsLikeOtherXml(string content, int count) {
            const string start = "<Event xmlns='urn:event'><System><EventID>1</EventID></System>";
            string payload = "<EventData>" + content + "</EventData></Event>";

            Dictionary<string, string> result = Parse(start + payload);

            Assert.Equal(Parse(start + "\n" + payload), result);
            Assert.Equal(count, result.Count);
        }

        internal static Dictionary<string, string> Parse(string xml) {
            var obj = (EventObject)FormatterServices.GetUninitializedObject(typeof(EventObject));
            MethodInfo method = typeof(EventObject).GetMethod(
                "ParseXML",
                BindingFlags.NonPublic | BindingFlags.Instance)!
                .MakeGenericMethod(typeof(Dictionary<string, string>));
            return (Dictionary<string, string>)method.Invoke(obj, new object[] { xml })!;
        }
    }
}
