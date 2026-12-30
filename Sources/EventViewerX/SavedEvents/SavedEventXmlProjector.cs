using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace EventViewerX;

/// <summary>Projects parser-produced event XML into the parser-neutral saved-event contract.</summary>
public static class SavedEventXmlProjector {
    /// <summary>Creates a normalized saved event from rendered EVTX XML.</summary>
    /// <param name="xml">One complete Event XML document.</param>
    /// <param name="fallbackRecordId">Record identifier used when XML omits EventRecordID.</param>
    /// <param name="fallbackTimeCreatedUtc">UTC timestamp used when XML omits TimeCreated.</param>
    public static SavedEventRecord Create(
        string xml,
        long? fallbackRecordId = null,
        DateTime? fallbackTimeCreatedUtc = null) {

        return Create(xml, ParseDocument(xml), fallbackRecordId, fallbackTimeCreatedUtc);
    }

    internal static XDocument ParseDocument(string xml) {

        if (string.IsNullOrWhiteSpace(xml)) {
            throw new ArgumentException("Event XML cannot be null or empty.", nameof(xml));
        }
        try {
            using var textReader = new StringReader(xml);
            using XmlReader reader = XmlReader.Create(textReader, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            });
            return XDocument.Load(reader, LoadOptions.None);
        } catch (XmlException exception) {
            throw new InvalidDataException("The parser produced invalid event XML.", exception);
        }
    }

    internal static SavedEventRecord Create(
        string xml,
        XDocument document,
        long? fallbackRecordId = null,
        DateTime? fallbackTimeCreatedUtc = null) {

        return Create(xml, ReadFields(document), fallbackRecordId, fallbackTimeCreatedUtc);
    }

    /// <summary>Converts field text that a reader already extracted from the same XML.</summary>
    internal static SavedEventRecord Create(
        string xml,
        SavedEventXmlFields fields,
        long? fallbackRecordId,
        DateTime? fallbackTimeCreatedUtc) => new() {
            ProviderName = fields.ProviderName,
            ProviderId = GuidValue(fields.ProviderId),
            EventId = RequiredInt(fields.EventId, "EventID"),
            Qualifiers = ushort.TryParse(fields.Qualifiers, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out ushort qualifiers) ? qualifiers : null,
            UserId = fields.UserId.Length > 0 ? fields.UserId : null,
            RecordId = LongValue(fields.RecordId) ?? fallbackRecordId,
            Channel = fields.Channel,
            Computer = fields.Computer,
            TimeCreatedUtc = DateTimeValue(fields.TimeCreated) ??
                fallbackTimeCreatedUtc?.ToUniversalTime() ??
                throw new InvalidDataException("Event XML does not contain a valid TimeCreated/SystemTime value."),
            Version = ByteValue(fields.Version),
            Level = ByteValue(fields.Level),
            Task = IntValue(fields.Task),
            Opcode = ShortValue(fields.Opcode),
            Keywords = KeywordsValue(fields.Keywords),
            ProcessId = IntValue(fields.ProcessId),
            ThreadId = IntValue(fields.ThreadId),
            ActivityId = GuidValue(fields.ActivityId),
            RelatedActivityId = GuidValue(fields.RelatedActivityId),
            RawXml = xml,
            Data = fields.Data,
            MessageRenderStatus = EventMessageRenderStatus.MessageResourceUnavailable
        };

    private static SavedEventXmlFields ReadFields(XDocument document) {
        XElement system = document.Descendants().FirstOrDefault(Is("System")) ??
            throw new InvalidDataException("Event XML does not contain a System element.");
        XElement? provider = system.Elements().FirstOrDefault(Is("Provider"));
        XElement? correlation = system.Elements().FirstOrDefault(Is("Correlation"));
        XElement? execution = system.Elements().FirstOrDefault(Is("Execution"));
        var fields = new SavedEventXmlFields {
            ProviderName = Attribute(provider, "Name"),
            ProviderId = Attribute(provider, "Guid"),
            EventId = ElementValue(system, "EventID"),
            Qualifiers = Attribute(system.Elements().FirstOrDefault(Is("EventID")), "Qualifiers"),
            UserId = Attribute(system.Elements().FirstOrDefault(Is("Security")), "UserID"),
            RecordId = ElementValue(system, "EventRecordID"),
            Channel = ElementValue(system, "Channel"),
            Computer = ElementValue(system, "Computer"),
            TimeCreated = Attribute(system.Elements().FirstOrDefault(Is("TimeCreated")), "SystemTime"),
            Version = ElementValue(system, "Version"),
            Level = ElementValue(system, "Level"),
            Task = ElementValue(system, "Task"),
            Opcode = ElementValue(system, "Opcode"),
            Keywords = ElementValue(system, "Keywords"),
            ProcessId = Attribute(execution, "ProcessID"),
            ThreadId = Attribute(execution, "ThreadID"),
            ActivityId = Attribute(correlation, "ActivityID"),
            RelatedActivityId = Attribute(correlation, "RelatedActivityID")
        };
        foreach (XElement element in document.Descendants().FirstOrDefault(Is("EventData"))?.Elements() ?? []) {
            fields.AddEventData(element.Name.LocalName, Attribute(element, "Name"), element.Value);
        }
        XElement? userData = document.Descendants().FirstOrDefault(Is("UserData"));
        // Paths come only from the first container, as EventObject reads the event.
        XElement? container = userData?.Elements().FirstOrDefault();
        foreach (XElement element in userData?.Descendants() ?? []) {
            if (!element.HasElements) {
                fields.Data[element.Name.LocalName] = element.Value;
                // The names above it up to the element that holds all data.
                string[] path = element.AncestorsAndSelf().TakeWhile(item => item != container && item != userData)
                    .Select(static item => item.Name.LocalName).Take(EventObject.MaximumNestedLevels).Reverse().ToArray();
                if (path.Length is > 1 and < EventObject.MaximumNestedLevels && element.Ancestors().Contains(container)) {
                    fields.Data[string.Join("/", path)] = element.Value;
                }
            }
        }
        return fields;
    }

    private static Func<XElement, bool> Is(string localName) =>
        element => string.Equals(element.Name.LocalName, localName, StringComparison.Ordinal);

    private static string ElementValue(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(Is(localName))?.Value ?? string.Empty;

    private static string Attribute(XElement? element, string localName) =>
        element?.Attributes().FirstOrDefault(attribute =>
            string.Equals(attribute.Name.LocalName, localName, StringComparison.Ordinal))?.Value ?? string.Empty;

    private static int RequiredInt(string value, string fieldName) =>
        IntValue(value) is int number and >= 0
            ? number
            : throw new InvalidDataException($"Event XML does not contain a valid {fieldName} value.");

    private static int? IntValue(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result) ? result : null;

    private static long? LongValue(string value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long result) ? result : null;

    private static short? ShortValue(string value) =>
        short.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out short result) ? result : null;

    private static byte? ByteValue(string value) =>
        byte.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte result) ? result : null;

    private static Guid? GuidValue(string value) =>
        Guid.TryParse(value, out Guid result) ? result : null;

    /// <summary>Reads the form that Windows writes, such as 2026-01-02T03:04:05.1234567Z. Other forms return false.</summary>
    internal static bool TryReadUtcTime(string value, out DateTime result) {
        result = default;
        // The fraction has seven digits.
        if (value.Length != 28 || value[4] != '-' || value[7] != '-' || value[10] != 'T' || value[13] != ':' ||
            value[16] != ':' || value[19] != '.' || value[27] != 'Z' ||
            !TryReadDigits(value, 0, 4, out int year) || !TryReadDigits(value, 5, 2, out int month) ||
            !TryReadDigits(value, 8, 2, out int day) || !TryReadDigits(value, 11, 2, out int hour) ||
            !TryReadDigits(value, 14, 2, out int minute) || !TryReadDigits(value, 17, 2, out int second) ||
            !TryReadDigits(value, 20, 7, out int fraction) ||
            year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) ||
            hour > 23 || minute > 59 || second > 59) {
            return false;
        }
        result = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc).AddTicks(fraction);
        return true;
    }

    private static bool TryReadDigits(string value, int start, int count, out int number) {
        number = 0;
        for (int index = start; index < start + count; index++) {
            if (value[index] is < '0' or > '9') {
                return false;
            }
            number = number * 10 + (value[index] - '0');
        }
        return true;
    }

    private static DateTime? DateTimeValue(string value) =>
        TryReadUtcTime(value, out DateTime time) ? time : DateTime.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out DateTime result)
            ? result
            : null;

    private static long? KeywordsValue(string value) {
        if (string.IsNullOrWhiteSpace(value)) {
            return null;
        }
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            ulong.TryParse(value.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong hex)) {
            return unchecked((long)hex);
        }
        return LongValue(value);
    }
}
