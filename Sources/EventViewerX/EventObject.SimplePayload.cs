namespace EventViewerX {
    public partial class EventObject {
        private const string SystemEnd = "</System>";
        private const string EventDataStart = "<EventData>";
        private const string EventDataEnd = "</EventData>";

        /// <summary>
        /// Reads EventData written the way Windows and our own parser write it: one element per value, right after
        /// System, with a plain name, a Name or Type attribute and text. Starting an XmlReader costs more than this
        /// whole read. Returns false for any other markup or text, which the XmlReader then reads.
        /// </summary>
        private static bool TryParseSimplePayload(
            string xml,
            Dictionary<string, string> data,
            ref IReadOnlyList<byte[]> attachments,
            bool includeAttachments) {

            int position = xml.StartsWith("<Event ", StringComparison.Ordinal)
                ? xml.IndexOf(SystemEnd, StringComparison.Ordinal)
                : -1;
            // Comments can contain text that looks like the end of System, and the first payload is the one to read.
            if (position < 0 ||
                xml.IndexOf("<!", 0, position, StringComparison.Ordinal) >= 0 ||
                xml.IndexOf("EventData", 0, position, StringComparison.Ordinal) >= 0 ||
                xml.IndexOf("UserData", 0, position, StringComparison.Ordinal) >= 0) {
                return false;
            }
            position += SystemEnd.Length;
            if (!StartsAt(xml, position, EventDataStart)) {
                return false;
            }
            position += EventDataStart.Length;

            List<byte[]>? decoded = null;
            int noNameIndex = 0;
            while (!StartsAt(xml, position, EventDataEnd)) {
                if (!TryReadElement(xml, ref position, out string element, out string? name, out string? type, out string value)) {
                    return false;
                }
                AddPayloadValue(element, name, type, value, ref noNameIndex, data, ref decoded, includeAttachments);
            }
            if (decoded != null) {
                attachments = decoded;
            }
            return true;
        }

        private static bool TryReadElement(
            string xml, ref int position, out string element, out string? name, out string? type, out string value) {

            name = type = null;
            value = string.Empty;
            element = string.Empty;
            if (position >= xml.Length || xml[position] != '<') {
                return false;
            }
            int start = ++position;
            SkipName(xml, ref position);
            if (position == start) {
                return false;
            }
            element = StartsAt(xml, start, "Data") && position == start + 4 ? "Data" : xml.Substring(start, position - start);

            while (position < xml.Length && xml[position] == ' ') {
                position++;
                if (position < xml.Length && xml[position] == '/') {
                    break;
                }
                bool isName = StartsAt(xml, position, "Name=");
                if (!isName && !StartsAt(xml, position, "Type=")) {
                    return false;
                }
                position += 5;
                if ((isName ? name : type) != null || position >= xml.Length || xml[position] is not ('\'' or '"') ||
                    !TryReadText(xml, position + 1, xml[position], out int quote, out string text)) {
                    return false;
                }
                position = quote + 1;
                if (isName) {
                    name = text;
                } else {
                    type = text;
                }
            }
            if (StartsAt(xml, position, "/>")) {
                position += 2;
                return true;
            }
            if (position >= xml.Length || xml[position] != '>' ||
                !TryReadText(xml, position + 1, '<', out int end, out value) ||
                !StartsAt(xml, end, "</") || !StartsAt(xml, end + 2, element)) {
                return false;
            }
            position = end + 2 + element.Length;
            if (position >= xml.Length || xml[position] != '>') {
                return false;
            }
            position++;
            return true;
        }

        private static void SkipName(string xml, ref int position) {
            int start = position;
            while (position < xml.Length &&
                   (xml[position] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_' ||
                    (position > start && xml[position] is (>= '0' and <= '9') or '-' or '.'))) {
                position++;
            }
        }

        /// <summary>Reads text up to a character. An XmlReader changes or refuses some characters, so they return false.</summary>
        private static bool TryReadText(string xml, int start, char endCharacter, out int end, out string text) {
            text = string.Empty;
            bool isEscaped = false;
            for (end = start; end < xml.Length && xml[end] != endCharacter; end++) {
                char character = xml[end];
                if (character < ' ' ? character != '\n' || endCharacter != '<' : character is '<' or >= '\uD800') {
                    return false;
                }
                if (character == '>' && end - start > 1 && xml[end - 1] == ']' && xml[end - 2] == ']') {
                    return false;
                }
                isEscaped |= character == '&';
            }
            if (end == xml.Length) {
                return false;
            }
            if (end > start) {
                text = xml.Substring(start, end - start);
            }
            return !isEscaped || TryDecode(ref text);
        }

        private static bool TryDecode(ref string text) {
            var builder = new StringBuilder(text.Length);
            int position = 0;
            for (int reference = text.IndexOf('&'); reference >= 0; reference = text.IndexOf('&', position)) {
                int end = text.IndexOf(';', reference);
                char? character = end < 0 ? null : text.Substring(reference + 1, end - reference - 1) switch {
                    "lt" => '<',
                    "gt" => '>',
                    "amp" => '&',
                    "quot" => '"',
                    "apos" => '\'',
                    "#xD" or "#13" => '\r',
                    "#xA" or "#10" => '\n',
                    "#x9" or "#9" => '\t',
                    _ => null
                };
                if (character == null) {
                    return false;
                }
                builder.Append(text, position, reference - position).Append(character.Value);
                position = end + 1;
            }
            text = builder.Append(text, position, text.Length - position).ToString();
            return true;
        }

        private static bool StartsAt(string xml, int position, string text) =>
            string.CompareOrdinal(xml, position, text, 0, text.Length) == 0;
    }
}
