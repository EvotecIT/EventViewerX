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
            fields.AddEventData(Attribute(element, "Name"), element.Value);
        }
        foreach (XElement element in document.Descendants().FirstOrDefault(Is("UserData"))?.Descendants() ?? []) {
            if (!element.HasElements) {
                fields.Data[element.Name.LocalName] = element.Value;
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
        IntValue(value) ?? throw new InvalidDataException($"Event XML does not contain a valid {fieldName} value.");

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

    private static DateTime? DateTimeValue(string value) =>
        DateTime.TryParse(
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
