using System.Text;
using OfficeIMO;
using OfficeIMO.Yaml;

namespace EventViewerX.Sigma;

/// <summary>Loads Sigma YAML and reads its nodes with the comparison and identity rules Sigma compilation depends on.</summary>
internal static class SigmaYaml {
    // Sigma rules nest only a few levels. Compilation walks nodes recursively, so deeper input is refused.
    private const int MaxDepth = 64;

    /// <summary>Parses a YAML stream. Dispose the document only after its nodes were read.</summary>
    /// <exception cref="InvalidDataException">The YAML is malformed, repeats a key, or exceeds a parser limit.</exception>
    internal static YamlDocument Parse(string yaml) {
        try {
            return YamlDocument.Parse(yaml, new YamlLoadOptions {
                // Sigma compilation types plain scalars itself. The failsafe schema keeps keys textual, so 1 and "1"
                // are the same key and << is an ordinary key, whatever version a %YAML directive declares.
                Schema = YamlSchema.Failsafe,
                DuplicateKeys = YamlDuplicateKeyPolicy.Error,
                MaxDepth = MaxDepth
            });
        } catch (Exception exception) when (exception is YamlException or OfficeLimitExceededException) {
            throw new InvalidDataException(exception.Message, exception);
        }
    }

    /// <summary>Returns the anchored node for an alias and every other node unchanged.</summary>
    internal static YamlNode Resolve(YamlNode node) => node is YamlAlias alias ? alias.Target : node;

    /// <summary>Finds the first entry whose scalar key matches without regard to case.</summary>
    internal static bool TryGet(YamlMapping mapping, string key, out YamlNode? value) {
        foreach (YamlMappingEntry entry in mapping) {
            if (Resolve(entry.Key) is YamlScalar scalar &&
                string.Equals(scalar.AsString(), key, StringComparison.OrdinalIgnoreCase)) {
                value = Resolve(entry.Value);
                return true;
            }
        }
        value = null;
        return false;
    }

    /// <summary>
    /// Renders decoded content without styles, tags, comments, or anchors. Source hashes and generated rule IDs are
    /// derived from this text, so its format must not change.
    /// </summary>
    internal static string CanonicalText(YamlNode node) {
        var text = new StringBuilder();
        AppendCanonicalText(text, node);
        return text.ToString();
    }

    private static void AppendCanonicalText(StringBuilder text, YamlNode node) {
        switch (Resolve(node)) {
            case YamlMapping mapping:
                text.Append("{ ");
                for (int index = 0; index < mapping.Count; index++) {
                    text.Append(index == 0 ? "{ " : ", { ");
                    AppendCanonicalText(text, mapping[index].Key);
                    text.Append(", ");
                    AppendCanonicalText(text, mapping[index].Value);
                    text.Append(" }");
                }
                text.Append(" }");
                break;
            case YamlSequence sequence:
                text.Append("[ ");
                int start = text.Length;
                foreach (YamlNode item in sequence) {
                    // Leading empty items add no separator. Published source hashes rely on it.
                    if (text.Length > start) {
                        text.Append(", ");
                    }
                    AppendCanonicalText(text, item);
                }
                text.Append(" ]");
                break;
            case YamlScalar scalar:
                text.Append(scalar.AsString());
                break;
        }
    }
}
