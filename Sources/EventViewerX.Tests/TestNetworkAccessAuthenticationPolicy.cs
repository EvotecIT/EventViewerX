using System;
using System.Collections.Generic;
using System.Reflection;
using Xunit;
using EventViewerX;

namespace EventViewerX.Tests {
    public class TestNetworkAccessAuthenticationPolicy {
        private static Dictionary<string, string> Parse(string xml) {
            var obj = (EventObject)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(EventObject));
            var method = typeof(EventObject).GetMethod("ParseXML", BindingFlags.NonPublic | BindingFlags.Instance)!
                .MakeGenericMethod(typeof(Dictionary<string, string>));
            return (Dictionary<string, string>)method.Invoke(obj, new object[] { xml })!;
        }

        [Theory]
        [InlineData("PAP", AuthenticationType.PAP)]
        [InlineData("PEAP", AuthenticationType.PEAP)]
        [InlineData("MS-CHAPv1", AuthenticationType.MSCHAP)]
        [InlineData("MS-CHAPv2", AuthenticationType.MSCHAPv2)]
        public void ParsesKnownAuthenticationType(string name, AuthenticationType expected) {
            string xml = $"<Event><EventData><Data Name='AuthenticationType'>{name}</Data></EventData></Event>";
            var data = Parse(xml);
            var result = Rules.NPS.NetworkAccessAuthenticationPolicy.ParseAuthenticationType(data["AuthenticationType"]);
            Assert.Equal(expected, result);
        }

        [Fact]
        public void UnknownAuthenticationTypeDefaultsToUnknown() {
            const string xml = "<Event><EventData><Data Name='AuthenticationType'>UNKNOWN_VALUE</Data></EventData></Event>";
            var data = Parse(xml);
            var result = Rules.NPS.NetworkAccessAuthenticationPolicy.ParseAuthenticationType(data["AuthenticationType"]);
            Assert.Equal(AuthenticationType.Unknown, result);
        }
    }
}
