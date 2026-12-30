using System.Xml;
using System.Xml.Linq;
using EventViewerX.Native;

namespace EventViewerX;

/// <summary>Reads the message texts of the providers that a Windows computer has.</summary>
public static class EventMessageCapture {
    /// <summary>
    /// Reads the providers one after the other. What could not be read is in the diagnostics of each.
    /// </summary>
    /// <param name="names">Provider names or patterns.</param>
    /// <param name="query">The computer, the account and the language.</param>
    /// <param name="cancellationToken">Stops between two providers.</param>
#if NET8_0_OR_GREATER
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
    public static IEnumerable<EventProviderMessages> Read(IReadOnlyList<string> names, EventLogCatalogQuery? query = null, CancellationToken cancellationToken = default) {
        if (names == null) { throw new ArgumentNullException(nameof(names)); }
        query ??= new EventLogCatalogQuery();
        var settings = new EventLogCatalogQuery {
            MachineName = query.MachineName, Credential = query.Credential, Authentication = query.Authentication,
            ConnectionTimeoutMilliseconds = query.ConnectionTimeoutMilliseconds, Culture = query.Culture, IncludeEvents = true
        };
        var tables = new Dictionary<string, IReadOnlyDictionary<uint, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (EventProviderCatalogResult result in EventLogCatalog.GetProviders(settings, names, cancellationToken)) {
            cancellationToken.ThrowIfCancellationRequested();
            yield return Read(result, settings, tables);
        }
    }

    private static EventProviderMessages Read(EventProviderCatalogResult result, EventLogCatalogQuery query, Dictionary<string, IReadOnlyDictionary<uint, string>> tables) {
        var messages = new EventProviderMessages {
            ProviderName = result.ProviderName,
            Culture = query.Culture?.Name ?? string.Empty,
            CapturedUtc = DateTime.UtcNow
        };
        messages.Computers.Add(string.IsNullOrEmpty(query.MachineName) ? Environment.MachineName : query.MachineName!);
        if (result.Provider is not { } provider) {
            messages.Diagnostics = new[] { result.Exception?.Message ?? "The provider could not be read." };
            return messages;
        }
        var problems = new List<string>(provider.Diagnostics);
        messages.ProviderId = provider.Id;
        messages.Events.AddRange(provider.Events.Where(static item => !string.IsNullOrEmpty(item.Description)).Select(static item =>
            new EventProviderMessage { Id = (int)(item.Id & 0xFFFF), Version = item.Version, Text = item.Description.TrimEnd('\0'), HexValues = HexValues(item.Template) }));
        var known = new HashSet<int>(messages.Events.Select(static item => item.Id));
        // Windows lists no texts for older providers. Their numbers are the qualifiers followed by the identifier.
        if (known.Count == 0) {
            messages.Events.AddRange(Table(provider.MessageFilePath).OrderBy(static pair => pair.Key).Select(static pair =>
                new EventProviderMessage { Id = (int)(pair.Key & 0xFFFF), Qualifiers = (ushort)(pair.Key >> 16), Text = pair.Value }));
        }
        if (known.Count > 0) {
            ReadValueNames();
        }
        foreach (KeyValuePair<uint, string> pair in Table(provider.ParameterFilePath)) {
            messages.Codes[pair.Key] = pair.Value;
        }
        Names(provider.Levels, messages.Levels);
        Names(provider.Tasks, messages.Tasks);
        Names(provider.Opcodes, messages.Opcodes);
        Names(provider.Keywords, messages.Keywords);
        messages.Diagnostics = problems;
        return messages;

        void ReadValueNames() {
            if (string.IsNullOrEmpty(provider.ResourceFilePath)) { return; }
            byte[] manifest = WindowsMessageTable.ReadManifest(OnComputer(provider.ResourceFilePath, query.MachineName));
            Dictionary<(int Id, byte Version), Dictionary<int, WindowsEventValueMap>> maps = WindowsEventValueMaps.Parse(manifest, provider.Id);
            if (maps.Count == 0) { return; }
            IReadOnlyDictionary<uint, string> texts = Table(provider.MessageFilePath);
            foreach (EventProviderMessage item in messages.Events) {
                if (item.Version is not { } version || !maps.TryGetValue((item.Id, version), out Dictionary<int, WindowsEventValueMap>? positions)) { continue; }
                item.ValueNames = positions.ToDictionary(static pair => pair.Key, static pair => pair.Value.Name);
                foreach (WindowsEventValueMap map in positions.Values.Where(map => !messages.ValueNames.ContainsKey(map.Name))) {
                    var names = new EventValueNames { Flags = map.Flags };
                    foreach (KeyValuePair<uint, uint> pair in map.Texts) {
                        if (texts.TryGetValue(pair.Value, out string? text)) { names.Names[pair.Key] = text.TrimEnd(); }
                    }
                    messages.ValueNames.Add(map.Name, names);
                }
            }
        }

        IReadOnlyDictionary<uint, string> Table(string? paths) {
            var texts = new Dictionary<uint, string>();
            foreach (string path in (paths ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) {
                string file = OnComputer(path.Trim(), query.MachineName);
                if (!tables.TryGetValue(file, out IReadOnlyDictionary<uint, string>? table)) {
                    tables[file] = table = WindowsMessageTable.Read(file, WindowsMessageLanguage.Number(query.Culture));
                }
                if (table.Count == 0) {
                    problems.Add($"No texts could be read from '{file}'.");
                }
                foreach (KeyValuePair<uint, string> pair in table) {
                    if (!texts.ContainsKey(pair.Key)) { texts.Add(pair.Key, pair.Value); }
                }
            }
            return texts;
        }
    }

    /// <summary>The values that the template of an event declares as hexadecimal.</summary>
    internal static List<int>? HexValues(string template) {
        if (template == null || template.IndexOf("HexInt", StringComparison.OrdinalIgnoreCase) < 0) { return null; }
        try {
            List<int> positions = XDocument.Parse(template).Root!.Elements().Where(static item => item.Name.LocalName is "data" or "struct")
                .Select(static (item, index) => (Type: (string?)item.Attribute("outType") ?? string.Empty, Position: index + 1))
                .Where(static item => item.Type.IndexOf("HexInt", StringComparison.OrdinalIgnoreCase) >= 0).Select(static item => item.Position).ToList();
            return positions.Count == 0 ? null : positions;
        } catch (XmlException) {
            return null;
        }
    }

    private static void Names(IReadOnlyList<EventProviderValue> values, Dictionary<long, string> names) {
        foreach (EventProviderValue value in values) {
            if (!string.IsNullOrEmpty(value.DisplayName)) { names[value.Value] = value.DisplayName; }
        }
    }

    /// <summary>The path of a program file on another computer, through its administrative shares.</summary>
    internal static string OnComputer(string path, string? computer) {
        if (string.IsNullOrEmpty(computer) || path.StartsWith(@"\\", StringComparison.Ordinal)) {
            return path;
        }
        foreach (string windows in new[] { "%SystemRoot%", "%windir%", @"\SystemRoot" }) {
            if (path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) {
                return $@"\\{computer}\admin${path.Substring(windows.Length)}";
            }
        }
        return path.Length > 2 && path[1] == ':' ? $@"\\{computer}\{path[0]}${path.Substring(2)}" : path;
    }
}
