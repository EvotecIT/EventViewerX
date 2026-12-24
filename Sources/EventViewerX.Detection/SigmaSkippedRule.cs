namespace EventViewerX.Sigma;

/// <summary>A Sigma rule that does not run, and why.</summary>
public sealed class SigmaSkippedRule {
    internal SigmaSkippedRule(string? path, int documentIndex, string title, string id, string code, string reason) {
        Path = path;
        DocumentIndex = documentIndex;
        Title = title;
        Id = id;
        Code = code;
        Reason = reason;
    }

    /// <summary>File that holds the rule, or null when the YAML was passed as text.</summary>
    public string? Path { get; }
    /// <summary>Zero-based position of the YAML document among all loaded documents.</summary>
    public int DocumentIndex { get; }
    /// <summary>Rule title, or an empty string when the rule has none.</summary>
    public string Title { get; }
    /// <summary>Rule ID as written in the file, or an empty string when the rule has none.</summary>
    public string Id { get; }
    /// <summary>Stable diagnostic code of the reason.</summary>
    public string Code { get; }
    /// <summary>Why the rule does not run.</summary>
    public string Reason { get; }
    /// <summary>Whether the file is not a valid Sigma YAML file, as opposed to a rule that EventViewerX does not support.</summary>
    public bool IsMalformed => Code is "EVXSIGMA001" or "EVXSIGMA002";

    /// <summary>Returns the file, title or ID, and reason on one line.</summary>
    public override string ToString() {
        string rule = Title.Length != 0 ? $"'{Title}'" : Id;
        string source = string.Join(": ", new[] { Path, rule }.Where(static part => !string.IsNullOrEmpty(part)));
        return $"{(IsMalformed ? "Malformed" : "Unsupported")} {(source.Length == 0 ? "Sigma document" : source)}. {Code}: {Reason}";
    }
}
