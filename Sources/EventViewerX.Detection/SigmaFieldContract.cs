using System.Globalization;
using OfficeIMO.Yaml;

namespace EventViewerX.Sigma;

/// <summary>Applies the field list of one log-source mapping to one Sigma rule.</summary>
internal sealed class SigmaFieldContract {
    // Every Windows event has these, so they are never missing.
    private static readonly IReadOnlyDictionary<string, string> SystemFields =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            ["EventID"] = "EventId",
            ["Provider_Name"] = "ProviderName",
            ["ProviderName"] = "ProviderName",
            ["Channel"] = "SourceLog",
            ["Computer"] = "SourceComputer",
            ["ComputerName"] = "SourceComputer"
        };

    private static readonly HashSet<string> SystemEventFields =
        new(SystemFields.Values, StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, string> IntegrityLevels =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            ["Untrusted"] = "S-1-16-0",
            ["Low"] = "S-1-16-4096",
            ["Medium"] = "S-1-16-8192",
            ["High"] = "S-1-16-12288",
            ["System"] = "S-1-16-16384"
        };

    private readonly IReadOnlyDictionary<string, SigmaFieldMapping> fields;
    private readonly SigmaLogSourceMapping mapping;
    private readonly string source;
    private readonly bool explicitEventId;

    internal SigmaFieldContract(SigmaLogSourceProfile profile, SigmaLogSourceMapping mapping, bool explicitEventId) {
        this.mapping = mapping;
        this.explicitEventId = explicitEventId;
        fields = mapping.Fields.ToDictionary(static field => field.SigmaField, StringComparer.OrdinalIgnoreCase);
        source = $"{string.Join("/", mapping.Channels)} event {string.Join("/", mapping.EventIds)} " +
            $"(profile '{profile.ProfileId}' version '{profile.Version}')";
    }

    internal static bool IsSystemField(string eventField) => SystemEventFields.Contains(eventField);

    /// <summary>Rejects the rule when any selection reads something the event does not record.</summary>
    internal void RequireFields(IEnumerable<YamlNode> selections) {
        var names = new List<string>();
        bool keywords = false;
        foreach (YamlNode selection in selections) {
            CollectFields(selection, names, ref keywords);
        }
        if (keywords) {
            throw new SigmaConditionException(
                "EVXSIGMA025",
                $"Sigma keywords without a field search the rendered message, which {source} does not store in a language-independent form.");
        }
        string[] problems = names
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(Explain)
            .Where(static problem => problem != null)
            .Select(static problem => problem!)
            .ToArray();
        if (problems.Length != 0) {
            throw new SigmaConditionException(
                "EVXSIGMA025",
                $"The rule needs data that {source} does not provide: {string.Join("; ", problems)}.");
        }
    }

    internal string MapField(string sigmaField) {
        string name = sigmaField.Trim();
        if (Explain(name) is string problem) {
            throw new SigmaConditionException(
                "EVXSIGMA025",
                $"The rule needs data that {source} does not provide: {problem}.");
        }
        return SystemFields.TryGetValue(name, out string? system)
            ? system
            : EventObservationFields.ToEventDataField(fields[name].EventField);
    }

    /// <summary>Writes a rule value the way the event does. Several results are alternatives.</summary>
    internal string[] MapValue(string sigmaField, string? modifier, string value) {
        if (value.Length == 0 ||
            !fields.TryGetValue(sigmaField.Trim(), out SigmaFieldMapping? field) ||
            field.ValueFormat == SigmaFieldValueFormat.Text) {
            return new[] { value };
        }
        if (modifier == null) {
            if (field.ValueFormat == SigmaFieldValueFormat.IntegrityLevel) {
                if (IntegrityLevels.TryGetValue(value, out string? sid)) {
                    return new[] { sid };
                }
                const string labelPrefix = "S-1-16-";
                if (value.StartsWith(labelPrefix, StringComparison.OrdinalIgnoreCase) &&
                    uint.TryParse(value.Substring(labelPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out _)) {
                    return new[] { value };
                }
            } else if (TryParseProcessId(value, out ulong processId)) {
                return new[] {
                    "0x" + processId.ToString("x", CultureInfo.InvariantCulture),
                    processId.ToString(CultureInfo.InvariantCulture)
                };
            }
        }
        string expected = field.ValueFormat == SigmaFieldValueFormat.IntegrityLevel
            ? "an exact integrity level name or S-1-16 label"
            : "an exact decimal or 0x hexadecimal process ID";
        throw new SigmaConditionException(
            "EVXSIGMA026",
            $"Sigma field '{sigmaField}{(modifier == null ? string.Empty : "|" + modifier)}' with value '{value}' cannot be compared with " +
            $"'{field.EventField}' in {source}; use {expected}.");
    }

    private string? Explain(string name) {
        // Security event 4688 has its own ProcessId, the creator, while Sigma means the created process.
        if (explicitEventId && string.Equals(name, "ProcessId", StringComparison.OrdinalIgnoreCase) &&
            fields.TryGetValue(name, out SigmaFieldMapping? processId) &&
            string.Equals(processId.EventField, "NewProcessId", StringComparison.OrdinalIgnoreCase)) {
            return "'ProcessId' is ambiguous in a rule that names the event ID, because the event uses that name for the creator process; use 'NewProcessId'";
        }
        if (SystemFields.ContainsKey(name) || fields.ContainsKey(name)) {
            return null;
        }
        return mapping.UnavailableFields.TryGetValue(name, out string? reason)
            ? $"'{name}' ({reason})"
            : $"'{name}' (not a field of this event)";
    }

    private static bool TryParseProcessId(string value, out ulong processId) =>
        value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(value.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out processId)
            : ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out processId);

    private static void CollectFields(YamlNode node, ICollection<string> names, ref bool keywords) {
        switch (SigmaYaml.Resolve(node)) {
            case YamlMapping selection:
                foreach (YamlMappingEntry entry in selection) {
                    if (SigmaYaml.Resolve(entry.Key) is YamlScalar key) {
                        string name = key.AsString().Split('|')[0].Trim();
                        if (name.Length == 0) {
                            keywords = true;
                        } else {
                            names.Add(name);
                        }
                    }
                }
                break;
            case YamlSequence sequence:
                foreach (YamlNode item in sequence) {
                    CollectFields(item, names, ref keywords);
                }
                break;
            default:
                keywords = true;
                break;
        }
    }
}
