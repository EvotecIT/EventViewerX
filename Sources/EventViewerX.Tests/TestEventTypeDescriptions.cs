using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>Set EVENTVIEWERX_UPDATE_DESCRIPTIONS=true and run this test to write the descriptions again.</summary>
public class TestEventTypeDescriptions {
    [Fact]
    public void TheDescriptionsAreThoseOfTheDocumentation() {
        string path = Path.GetFullPath(Path.Combine(SourceDirectory(), "..", "EventViewerX", "Resources", "EventTypeDescriptions.tsv"));
        string[] expected = Generate().ToArray();
        if (string.Equals(Environment.GetEnvironmentVariable("EVENTVIEWERX_UPDATE_DESCRIPTIONS"), "true", StringComparison.OrdinalIgnoreCase)) {
            File.WriteAllText(path, string.Join("\n", expected) + "\n");
        }

        Assert.Equal(expected, File.ReadAllLines(path));
    }

    [Fact]
    public void ATypeAndItsFieldsSayWhatTheyMean() {
        EventTypeDefinition definition = EventTypeCatalog.GetDefinition(EventType.ADUserLogonFailed);

        Assert.All(definition.Fields, static field => Assert.False(string.IsNullOrWhiteSpace(field.Description), field.Name));
        Assert.Equal("IP address of the source.", definition.Fields.Single(static field => field.Name == "IpAddress").Description);
        Assert.DoesNotContain("Typed projection", definition.Description, StringComparison.Ordinal);
        Assert.Empty(EventTypeCatalog.GetDefinitions().Where(static item => !item.IsComposite)
            .SelectMany(static item => item.Fields.Where(static field => field.Description.Contains("projected from", StringComparison.Ordinal)).Select(field => $"{item.Type}.{field.Name}")));
    }

    private static IEnumerable<string> Generate() {
        Dictionary<string, string> summaries = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "EventViewerX.xml")).Descendants("member")
            .Where(static member => member.Element("summary") != null)
            .ToDictionary(static member => member.Attribute("name")!.Value, static member => Text(member.Element("summary")!), StringComparer.Ordinal);
        var lines = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (EventTypeDefinition definition in EventTypeCatalog.GetDefinitions()) {
            Add("EventType." + definition.Type, "F:EventViewerX.EventType." + definition.Type, withoutIds: true);
            foreach (MemberInfo member in definition.RecordType?.GetMembers(BindingFlags.Instance | BindingFlags.Public) ?? []) {
                if (member is FieldInfo or PropertyInfo && member.DeclaringType != typeof(EventTypeRecord) && definition.Fields.Any(field => field.Name == member.Name)) {
                    string key = EventTypeDescriptions.KeyOf(member.DeclaringType!) + "." + member.Name;
                    Add(key, (member is FieldInfo ? "F" : "P") + ":EventViewerX." + key);
                }
            }
        }
        return lines.Select(static line => line.Key + "\t" + line.Value);

        void Add(string key, string member, bool withoutIds = false) {
            if (!summaries.TryGetValue(member, out string? text)) { return; }
            // The catalog has the event numbers as sources, so the text leaves them out.
            if (withoutIds) { text = Regex.Replace(text, @"\s*\([^()]*\d{2,}[^()]*\)\.?$", string.Empty); }
            if (text.Length > 0) { lines[key] = text.EndsWith('.') ? text : text + "."; }
        }
    }

    [Fact]
    public void ATypeThatAProgramRegisteredHasNoDescription() =>
        Assert.Equal(string.Empty, EventTypeDescriptions.Get(typeof(string), nameof(string.Length)));

    private static string Text(XElement summary) => Regex.Replace(string.Concat(summary.Nodes().Select(static node => node switch {
        XText text => text.Value,
        XElement element => element.Value.Length > 0 ? element.Value : (element.Attribute("cref") ?? element.Attribute("name") ?? element.Attribute("langword"))?.Value.Split('.', ':')[^1] ?? string.Empty,
        _ => string.Empty
    })), @"\s+", " ").Trim();

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
