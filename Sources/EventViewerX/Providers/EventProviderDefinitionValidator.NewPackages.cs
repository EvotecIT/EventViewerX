using System.Globalization;
using EventViewerX.Native;

namespace EventViewerX.Providers;

public static partial class EventProviderDefinitionValidator {
    /// <summary>
    /// Checks a definition of a package that already exists. Earlier versions built packages that <see cref="Validate"/>
    /// refuses now, and those must stay readable, removable and upgradable.
    /// </summary>
    internal static void ValidateExistingOrThrow(EventProviderDefinition definition) {
        EventProviderValidationResult result = new(ValidateSchema(definition));
        if (!result.IsValid) {
            throw new EventProviderValidationException(result);
        }
    }

    /// <summary>Whether no value could ever be written for this event, so that no log holds one.</summary>
    internal static bool CanNeverBeWritten(EventProviderEventDefinition definition) {
        var issues = new List<EventProviderValidationIssue>();
        ValidatePayload(definition, string.Empty, issues);
        return issues.Count > 0;
    }

    private static void ValidateNewPackage(EventProviderDefinition definition, List<EventProviderValidationIssue> issues) {
        int before = issues.Count;
        for (int index = 0; index < definition.Events.Count; index++) {
            EventProviderEventDefinition item = definition.Events[index];
            string path = $"Events[{index}]";
            ValidatePayload(item, path, issues);
            for (int field = 0; field < item.Fields.Count; field++) {
                if (item.Fields[field].Type == EventProviderFieldType.Sid && !string.IsNullOrWhiteSpace(item.Fields[field].Length)) {
                    Error("FieldLengthTypeIncompatible", $"{path}.Fields[{field}].Length", "A Sid has its own length, so Length must be empty.", issues);
                }
            }
            foreach (KeyValuePair<string, string> message in item.Messages) {
                try {
                    _ = EventProviderMessageTemplateCompiler.Compile(message.Value, item.Fields);
                } catch (FormatException exception) {
                    Error("EventMessageInvalid", path + $".Messages[{message.Key}]", exception.Message, issues);
                }
            }
        }
        if (issues.Count == before) {
            ValidateLocalizedTexts(EventProviderMessageCatalog.Create(definition), issues);
        }
    }

    private static void ValidatePayload(EventProviderEventDefinition definition, string path, List<EventProviderValidationIssue> issues) {
        long minimum = 0;
        for (int index = 0; index < definition.Fields.Count; index++) {
            EventProviderFieldDefinition field = definition.Fields[index];
            RejectArrayReference(field.Length, "Length", definition.Fields, $"{path}.Fields[{index}]", issues);
            RejectArrayReference(field.Count, "Count", definition.Fields, $"{path}.Fields[{index}]", issues);
            minimum += (long)(ReadDimension(field.Count) ?? 1) *
                ManifestEventPayloadBuffer.GetMinimumEncodedSize(field.Type.ToString().ToLowerInvariant(), ReadDimension(field.Length));
        }
        if (minimum > ManifestEventPayloadBuffer.MaximumPayloadBytes) {
            Error("PayloadTooLarge", path + ".Fields",
                $"The fields need at least {minimum} bytes, but an event can hold {ManifestEventPayloadBuffer.MaximumPayloadBytes}.", issues);
        }
    }

    /// <summary>The number itself, null without one, and zero for the name of another field, whose value isn't known yet.</summary>
    private static int? ReadDimension(string expression) =>
        string.IsNullOrWhiteSpace(expression) ? null
            : int.TryParse(expression, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;

    private static void RejectArrayReference(
        string expression, string name, IReadOnlyList<EventProviderFieldDefinition> fields, string path, List<EventProviderValidationIssue> issues) {

        // A number is a size, also when a field has it as its name.
        if (int.TryParse(expression, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) {
            return;
        }
        EventProviderFieldDefinition? reference = fields.FirstOrDefault(field => string.Equals(field.Name, expression, StringComparison.Ordinal));
        if (reference != null && ReadDimension(reference.Count) is not (null or 1)) {
            Error($"Field{name}ReferenceIsArray", path + "." + name, $"{name} needs one number, but the field '{expression}' is an array.", issues);
        }
    }

    private static void ValidateLocalizedTexts(EventProviderMessageCatalog catalog, List<EventProviderValidationIssue> issues) {
        var languages = new Dictionary<ushort, string>();
        foreach (string culture in catalog.Cultures) {
            string path = $"Cultures[{culture}]";
            try {
                ushort language = EventProviderResourcePeWriter.LanguageId(culture);
                if (languages.TryGetValue(language, out string? other)) {
                    Error("LanguageDuplicate", path, $"Windows has the same language number for '{culture}' and '{other}'. Keep one of them.", issues);
                }
                languages[language] = culture;
            } catch (InvalidDataException exception) {
                Error("LanguageUnsupported", path, exception.Message, issues);
            }
            foreach (string text in catalog.Messages(culture).Values) {
                if (!EventProviderMessageTableWriter.Fits(text)) {
                    Error("MessageTooLong", path,
                        $"The text '{text.Substring(0, 40)}...' has {text.Length} characters. Windows allows {EventProviderMessageTableWriter.MaximumCharacters}, including the places of the fields.", issues);
                }
            }
        }
    }
}
