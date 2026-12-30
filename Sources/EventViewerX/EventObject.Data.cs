using System;
using System.Collections.Generic;
using System.Xml;

namespace EventViewerX {
    public partial class EventObject {
        private static readonly string[] NewLineSeparators = { "\r\n", "\n" };
        private static readonly System.Text.UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

        internal void InitializeSavedPayload(IReadOnlyDictionary<string, string> values) {
            _data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> value in values) {
                _data[value.Key] = value.Value;
            }
        }

        /// <summary>
        /// Lays parser values over the fields from the XML when the payload is first used.
        /// The values must not change afterwards.
        /// </summary>
        internal void OverlaySavedPayload(IReadOnlyDictionary<string, string> values) {
            _savedData = values;
            _savedXml = XMLData;
        }

        /// <summary>Gets whether the fields are held in memory.</summary>
        internal bool IsPayloadParsed => _payloadParsed;

        /// <summary>Writes the values of another parser into the fields. The XML does not hold them all.</summary>
        internal void AddSavedPayload(IReadOnlyDictionary<string, string> values) {
            Dictionary<string, string> data = Data;
            foreach (KeyValuePair<string, string> value in values) {
                data[value.Key] = value.Value;
            }
            _canParseAgain = false;
        }

        /// <summary>
        /// Lowers what an event needs while it waits: the XML is held as UTF-8, and fields that were read from it are
        /// dropped and read again on the next use. Nothing else may use or have changed the event.
        /// </summary>
        internal void Compact() {
            if (_payloadParsed && _canParseAgain) {
                _payloadParsed = false;
                _data = null;
                _nicIdentifiers = null;
                _attachments = null;
            }
            // The parser values that are still laid over the fields hold on to the text themselves.
            if (_xmlUtf8 != null || string.IsNullOrEmpty(_xml) || _savedData is { Count: > 0 }) {
                return;
            }
            try {
                _xmlUtf8 = StrictUtf8.GetBytes(_xml);
            } catch (System.Text.EncoderFallbackException) {
                // The text has half of a surrogate pair, which UTF-8 cannot hold.
                return;
            }
            _xml = string.Empty;
            _savedData = null;
            _savedXml = null;
        }

        private void EnsurePayloadParsed() {
            if (_payloadParsed) {
                return;
            }

            object sync = _payloadSync ??=
                new object();
            lock (sync) {
                if (_payloadParsed) {
                    return;
                }

                if (_data != null) {
                    _nicIdentifiers ??=
                        ExtractNicIdentifiers(_data) ??
                        new List<string>();
                    _attachments ??= Array.Empty<byte[]>();
                } else if (_payloadParsingEnabled) {
                    ParseXmlPayload(
                        _savedXml ?? XMLData,
                        out Dictionary<string, string> data,
                        out IReadOnlyList<byte[]> attachments,
                        _includeAttachments);
                    _data = data;
                    _nicIdentifiers =
                        ExtractNicIdentifiers(data) ??
                        new List<string>();
                    _attachments = attachments;
                    _canParseAgain = _savedData == null || _savedData.Count == 0;
                    if (_savedData != null) {
                        foreach (KeyValuePair<string, string> value in _savedData) {
                            data[value.Key] = value.Value;
                        }
                        _savedData = null;
                        _savedXml = null;
                    }
                } else {
                    _data = new Dictionary<string, string>(
                        StringComparer.OrdinalIgnoreCase);
                    _nicIdentifiers = new List<string>();
                    _attachments = Array.Empty<byte[]>();
                }
                _payloadParsed = true;
            }
        }

        private static string[] SplitMessageLines(string message) {
            if (string.IsNullOrEmpty(message)) {
                return Array.Empty<string>();
            }

            return message.Split(NewLineSeparators, StringSplitOptions.None);
        }

        /// <summary>
        /// Parses the message of the event record into a dictionary converting it into a key value pair
        /// </summary>
        /// <param name="message">Provider-formatted message.</param>
        /// <returns></returns>
        private static Dictionary<string, string> ParseMessage(
            string message) {

            var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(message)) {
                return data;
            }

            bool subjectFound = false;
            int lineStart = 0;
            while (lineStart < message.Length) {
                int newLineIndex = message.IndexOf('\n', lineStart);
                int lineEnd = newLineIndex >= 0
                    ? newLineIndex
                    : message.Length;
                if (lineEnd > lineStart &&
                    message[lineEnd - 1] == '\r') {
                    lineEnd--;
                }

                TrimRange(
                    message,
                    ref lineStart,
                    ref lineEnd);
                if (lineEnd > lineStart) {
                    if (!subjectFound) {
                        data["Message"] = message.Substring(
                            lineStart,
                            lineEnd - lineStart);
                        subjectFound = true;
                    } else {
                        int colonIndex = message.IndexOf(
                            ':',
                            lineStart,
                            lineEnd - lineStart);
                        if (colonIndex > lineStart) {
                            int keyStart = lineStart;
                            int keyEnd = colonIndex;
                            TrimRange(
                                message,
                                ref keyStart,
                                ref keyEnd);
                            int valueStart = colonIndex + 1;
                            int valueEnd = lineEnd;
                            TrimRange(
                                message,
                                ref valueStart,
                                ref valueEnd);
                            if (keyEnd > keyStart) {
                                string key = message.Substring(
                                    keyStart,
                                    keyEnd - keyStart);
                                data[key] = message.Substring(
                                    valueStart,
                                    valueEnd - valueStart);
                            }
                        }
                    }
                }

                if (newLineIndex < 0) {
                    break;
                }
                lineStart = newLineIndex + 1;
            }

            return data;
        }

        private static string GetMessageSubject(string message) {
            if (string.IsNullOrEmpty(message)) {
                return string.Empty;
            }

            int lineStart = 0;
            while (lineStart < message.Length) {
                int newLineIndex = message.IndexOf('\n', lineStart);
                int lineEnd = newLineIndex >= 0
                    ? newLineIndex
                    : message.Length;
                if (lineEnd > lineStart &&
                    message[lineEnd - 1] == '\r') {
                    lineEnd--;
                }
                TrimRange(
                    message,
                    ref lineStart,
                    ref lineEnd);
                if (lineEnd > lineStart) {
                    return message.Substring(
                        lineStart,
                        lineEnd - lineStart);
                }
                if (newLineIndex < 0) {
                    break;
                }
                lineStart = newLineIndex + 1;
            }
            return string.Empty;
        }

        private static void TrimRange(
            string text,
            ref int start,
            ref int end) {

            while (start < end &&
                   char.IsWhiteSpace(text[start])) {
                start++;
            }
            while (end > start &&
                   char.IsWhiteSpace(text[end - 1])) {
                end--;
            }
        }

        /// <summary>
        /// Parses lines containing colon separated key/value pairs.
        /// </summary>
        /// <param name="data">Dictionary that receives keys that are not already present.</param>
        /// <param name="text">Text to parse</param>
        private static void AddColonSeparatedLines(Dictionary<string, string> data, string text) {
            if (string.IsNullOrEmpty(text)) {
                return;
            }
            if (text.IndexOf(':') < 0) {
                return;
            }

            Dictionary<string, string>? parsed = null;
            int lineStart = 0;
            while (lineStart < text.Length) {
                int newLineIndex = text.IndexOf('\n', lineStart);
                int lineEnd = newLineIndex >= 0 ? newLineIndex : text.Length;
                if (lineEnd > lineStart && text[lineEnd - 1] == '\r') {
                    lineEnd--;
                }

                int contentStart = lineStart;
                while (contentStart < lineEnd && char.IsWhiteSpace(text[contentStart])) {
                    contentStart++;
                }
                while (lineEnd > contentStart && char.IsWhiteSpace(text[lineEnd - 1])) {
                    lineEnd--;
                }

                int colonIndex = contentStart < lineEnd
                    ? text.IndexOf(':', contentStart, lineEnd - contentStart)
                    : -1;
                if (colonIndex >= 0) {
                    int keyEnd = colonIndex;
                    while (keyEnd > contentStart && char.IsWhiteSpace(text[keyEnd - 1])) {
                        keyEnd--;
                    }

                    int valueStart = colonIndex + 1;
                    while (valueStart < lineEnd && char.IsWhiteSpace(text[valueStart])) {
                        valueStart++;
                    }

                    if (keyEnd > contentStart) {
                        string key = text.Substring(contentStart, keyEnd - contentStart);
                        parsed ??= new Dictionary<string, string>(
                            StringComparer.OrdinalIgnoreCase);
                        parsed[key] = text.Substring(
                            valueStart,
                            lineEnd - valueStart);
                    }
                }

                if (newLineIndex < 0) {
                    break;
                }
                lineStart = newLineIndex + 1;
            }

            if (parsed == null) {
                return;
            }
            foreach (KeyValuePair<string, string> field in parsed) {
                if (!data.ContainsKey(field.Key)) {
                    data[field.Key] = field.Value;
                }
            }
        }

        /// <summary>
        /// Parses structured event data and, when requested, binary attachments in one XML pass.
        /// </summary>
        /// <param name="xmlData">The XML data.</param>
        /// <param name="data">Parsed named EventData fields.</param>
        /// <param name="attachments">Decoded binary attachments.</param>
        /// <param name="includeAttachments">Whether binary payloads should be decoded and retained.</param>
        private static void ParseXmlPayload(
            string xmlData,
            out Dictionary<string, string> data,
            out IReadOnlyList<byte[]> attachments,
            bool includeAttachments) {

            data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            attachments = Array.Empty<byte[]>();
            if (string.IsNullOrEmpty(xmlData)) {
                return;
            }
            if (TryParseSimplePayload(xmlData, data, ref attachments, includeAttachments)) {
                return;
            }
            data.Clear();
            attachments = Array.Empty<byte[]>();

            try {
                using var stringReader = new StringReader(xmlData);
                using XmlReader reader = XmlReader.Create(stringReader, new XmlReaderSettings {
                    DtdProcessing = DtdProcessing.Prohibit,
                    IgnoreComments = true,
                    XmlResolver = null
                });

                List<byte[]>? decodedAttachments = null;
                while (reader.Read()) {
                    if (reader.NodeType != XmlNodeType.Element) {
                        continue;
                    }
                    if (string.Equals(reader.LocalName, "EventData", StringComparison.Ordinal)) {
                        ParsePayloadContainer(reader, data, ref decodedAttachments, includeAttachments);
                        break;
                    }
                    if (string.Equals(reader.LocalName, "UserData", StringComparison.Ordinal)) {
                        ParseUserData(reader, data, ref decodedAttachments, includeAttachments);
                        break;
                    }
                }
                if (decodedAttachments != null) {
                    attachments = decodedAttachments;
                }
            } catch (Exception ex) {
                Settings._logger.WriteWarning($"Failed to parse event XML. Error: {ex.Message}");
            }
        }

        /// <summary>Deeper values keep only the text of the element above them.</summary>
        internal const int MaximumNestedLevels = 8;

        private static void ParseUserData(
            XmlReader reader,
            Dictionary<string, string> data,
            ref List<byte[]>? attachments,
            bool includeAttachments) {

            int userDataDepth = reader.Depth;
            if (reader.IsEmptyElement) {
                return;
            }

            while (reader.Read()) {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == userDataDepth) {
                    break;
                }
                if (reader.NodeType == XmlNodeType.Element && reader.Depth == userDataDepth + 1) {
                    ParsePayloadContainer(reader, data, ref attachments, includeAttachments, includeNested: true);
                    break;
                }
            }
        }

        private static void ParsePayloadContainer(
            XmlReader reader,
            Dictionary<string, string> data,
            ref List<byte[]>? attachments,
            bool includeAttachments,
            bool includeNested = false) {

            int containerDepth = reader.Depth;
            int noNameIndex = 0;
            if (reader.IsEmptyElement) {
                return;
            }

            while (reader.Read()) {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == containerDepth) {
                    break;
                }
                if (reader.NodeType != XmlNodeType.Element || reader.Depth != containerDepth + 1) {
                    continue;
                }

                string localName = reader.LocalName;
                string? name = reader.GetAttribute("Name");
                string? type = reader.GetAttribute("Type");
                string value = includeNested ? ReadNestedText(reader, localName, data) : ReadElementText(reader);
                AddPayloadValue(localName, name, type, value, ref noNameIndex, data, ref attachments, includeAttachments);
            }
        }

        private static void AddPayloadValue(
            string localName,
            string? name,
            string? type,
            string value,
            ref int noNameIndex,
            Dictionary<string, string> data,
            ref List<byte[]>? attachments,
            bool includeAttachments) {

            if (string.IsNullOrEmpty(name)) {
                if (string.Equals(localName, "Data", StringComparison.Ordinal)) {
                    int index = noNameIndex++;
                    if (string.IsNullOrEmpty(value)) {
                        return;
                    }
                    name = $"NoNameA{index}";
                } else {
                    name = localName;
                }
            }

            data[name!] = value;
            AddColonSeparatedLines(data, value);

            bool isBinaryElement = string.Equals(localName, "Binary", StringComparison.OrdinalIgnoreCase);
            bool isBinaryData = string.Equals(type, "Binary", StringComparison.OrdinalIgnoreCase);
            if (includeAttachments && (isBinaryElement || isBinaryData) && TryDecodeBinary(value, out byte[] bytes)) {
                attachments ??= new List<byte[]>();
                attachments.Add(bytes);
            }
        }

        /// <summary>Reads the whole text of an element. Values below it also get their own name, such as SystemInfo/SystemCommitLimit.</summary>
        private static string ReadNestedText(XmlReader reader, string path, Dictionary<string, string> data, int level = 1) {
            if (level == MaximumNestedLevels) {
                return ReadElementText(reader);
            }
            if (reader.IsEmptyElement) {
                if (level > 1) {
                    data[path] = string.Empty;
                }
                return string.Empty;
            }
            int depth = reader.Depth;
            bool hasElements = false;
            var text = new StringBuilder();
            while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)) {
                if (reader.NodeType == XmlNodeType.Element) {
                    hasElements = true;
                    text.Append(ReadNestedText(reader, path + "/" + reader.LocalName, data, level + 1));
                } else if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace) {
                    text.Append(reader.Value);
                }
            }
            string value = text.ToString();
            if (level > 1 && !hasElements) {
                data[path] = value;
            }
            return value;
        }

        private static string ReadElementText(XmlReader reader) {
            if (reader.IsEmptyElement) {
                return string.Empty;
            }

            int elementDepth = reader.Depth;
            string? singleValue = null;
            StringBuilder? builder = null;
            while (reader.Read()) {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == elementDepth) {
                    break;
                }
                if (reader.NodeType != XmlNodeType.Text &&
                    reader.NodeType != XmlNodeType.CDATA &&
                    reader.NodeType != XmlNodeType.Whitespace &&
                    reader.NodeType != XmlNodeType.SignificantWhitespace) {
                    continue;
                }

                if (singleValue == null && builder == null) {
                    singleValue = reader.Value;
                } else {
                    builder ??= new StringBuilder(singleValue);
                    builder.Append(reader.Value);
                }
            }
            return builder?.ToString() ?? singleValue ?? string.Empty;
        }

        /// <summary>
        /// Returns the fields that a Windows query can filter on: the Data elements of EventData, empty and repeated ones
        /// included. The name is empty when the event has none.
        /// </summary>
        internal IReadOnlyList<KeyValuePair<string, string>> ReadRecordedFields() {
            string xml = XMLData;
            if (string.IsNullOrEmpty(xml)) { return Data.ToArray(); }
            var fields = new List<KeyValuePair<string, string>>();
            try {
                using var text = new StringReader(xml);
                using XmlReader reader = XmlReader.Create(text, new XmlReaderSettings {
                    DtdProcessing = DtdProcessing.Prohibit,
                    IgnoreComments = true,
                    XmlResolver = null
                });
                while (reader.Read()) {
                    if (reader.NodeType != XmlNodeType.Element) { continue; }
                    if (reader.LocalName == "UserData") { break; }
                    if (reader.LocalName != "EventData") { continue; }
                    if (reader.IsEmptyElement) { break; }
                    int end = reader.Depth;
                    while (reader.Read() && reader.Depth > end) {
                        if (reader.NodeType != XmlNodeType.Element || reader.Depth != end + 1 || reader.LocalName != "Data") { continue; }
                        fields.Add(new KeyValuePair<string, string>(reader.GetAttribute("Name") ?? string.Empty, ReadElementText(reader)));
                    }
                    break;
                }
                return fields;
            } catch (XmlException) {
                return Data.ToArray();
            }
        }

        private T ParseXML<T>(string xmlData) where T : IDictionary<string, string>, new() {
            ParseXmlPayload(xmlData, out Dictionary<string, string> parsed, out _, includeAttachments: false);
            if (typeof(T) == typeof(Dictionary<string, string>)) {
                return (T)(object)parsed;
            }

            var result = new T();
            foreach (KeyValuePair<string, string> item in parsed) {
                result[item.Key] = item.Value;
            }
            return result;
        }

        private static List<string>? ExtractNicIdentifiers(IReadOnlyDictionary<string, string> data) {
            List<string>? nics = null;
            foreach (KeyValuePair<string, string> kvp in data) {
                var key = kvp.Key;
                if (key.IndexOf("nic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("nasidentifier", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("calledstationid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("callingstationid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    key.IndexOf("mac", StringComparison.OrdinalIgnoreCase) >= 0) {
                    if (!string.IsNullOrEmpty(kvp.Value)) {
                        nics ??= new List<string>();
                        nics.Add(kvp.Value);
                    }
                }
            }
            return nics;
        }

        private static bool TryDecodeBinary(string value, out byte[] bytes) {
            bytes = Array.Empty<byte>();
            if (string.IsNullOrWhiteSpace(value)) {
                return false;
            }

            value = value.Trim();
            value = value.Replace(" ", string.Empty);

            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                value = value.Substring(2);
            }

            if (value.Length > 0 && value.Length % 2 == 0) {
                bytes = new byte[value.Length / 2];
                for (int i = 0; i < bytes.Length; i++) {
                    int high = HexValue(value[i * 2]);
                    int low = HexValue(value[(i * 2) + 1]);
                    if (high < 0 || low < 0) {
                        bytes = Array.Empty<byte>();
                        break;
                    }
                    bytes[i] = (byte)((high << 4) | low);
                }
                if (bytes.Length > 0) {
                    return true;
                }
            }

            try {
                bytes = Convert.FromBase64String(value);
                return true;
            } catch {
                return false;
            }
        }

        private static int HexValue(char value) {
            if (value >= '0' && value <= '9') {
                return value - '0';
            }
            if (value >= 'a' && value <= 'f') {
                return value - 'a' + 10;
            }
            if (value >= 'A' && value <= 'F') {
                return value - 'A' + 10;
            }
            return -1;
        }
    }
}
