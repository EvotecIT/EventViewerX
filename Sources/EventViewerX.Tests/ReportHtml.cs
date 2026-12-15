using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EventViewerX.Tests;

/// <summary>Reads what a report file carries. Pages, drawers and table rows are compressed inside it, so searching the file alone misses them.</summary>
internal static class ReportHtml {
    private static readonly Regex Payload = new(
        "<script type=\"application/octet-stream\" (?<attributes>[^>]*data-hfx-encoding=\"gzip-base64\"[^>]*)>(?<data>[^<]*)</script>",
        RegexOptions.CultureInvariant);

    /// <summary>The file followed by every compressed part. Table values follow as plain text unless only the markup matters.</summary>
    internal static string Expand(string html, bool tables = true) {
        var text = new StringBuilder(html);
        foreach (Match match in Payload.Matches(html)) {
            bool table = match.Groups["attributes"].Value.Contains("data-hfx-dataset=", StringComparison.Ordinal);
            if (table && !tables) {
                continue;
            }
            using var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(match.Groups["data"].Value)), CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            string part = reader.ReadToEnd();
            text.Append('\n');
            if (table) {
                using JsonDocument document = JsonDocument.Parse(part);
                AppendValues(text, document.RootElement);
            } else {
                text.Append(part);
            }
        }
        return text.ToString();
    }

    private static void AppendValues(StringBuilder text, JsonElement element) {
        switch (element.ValueKind) {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject()) {
                    AppendValues(text, property.Value);
                }
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray()) {
                    AppendValues(text, item);
                }
                break;
            case JsonValueKind.String:
                text.Append(element.GetString()).Append('\n');
                break;
        }
    }
}
