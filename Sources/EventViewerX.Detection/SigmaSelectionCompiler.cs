using OfficeIMO.Yaml;

namespace EventViewerX.Sigma;

internal static class SigmaSelectionCompiler {
    private static readonly IReadOnlyDictionary<string, string> CanonicalFields =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            ["EventID"] = "EventId",
            ["EventId"] = "EventId",
            ["ComputerName"] = "SourceComputer",
            ["Computer"] = "SourceComputer",
            ["Channel"] = "SourceLog",
            ["Provider_Name"] = "ProviderName",
            ["ProviderName"] = "ProviderName",
            // The event's own field comes first. See EventObservationFields for the common field that replaces a missing one.
            ["User"] = "EventData.User",
            ["TargetUserName"] = "TargetUserName",
            ["IpAddress"] = "IpAddress",
            ["SourceIp"] = "EventData.SourceIp",
            ["ProcessId"] = "EventData.ProcessId",
            ["Type"] = "EventData.Type"
        };

    internal static EventPredicate Compile(YamlNode source) => Compile(source, null);

    internal static EventPredicate Compile(YamlNode source, SigmaFieldContract? contract) {
        YamlNode selection = SigmaYaml.Resolve(source);
        if (selection is YamlMapping mapping) {
            EventPredicate[] fields = mapping.Select(item => CompileField(item, contract)).ToArray();
            return Combine(fields, requireAll: true);
        }
        if (selection is YamlSequence sequence) {
            EventPredicate[] values = sequence.Select(item => Compile(item, contract)).ToArray();
            return Combine(values, requireAll: false);
        }
        if (selection is YamlScalar scalar) {
            return CompileKeyword(scalar.AsString());
        }
        throw new SigmaConditionException("EVXSIGMA120", "Unsupported Sigma selection node.");
    }

    // A keyword can stand anywhere in the event: in the message, or in the data when the message can't be rendered.
    // EventObservationFields puts a null character between the values of that field.
    private static EventPredicate CompileKeyword(string value) => EventPredicate.AnyOf(
        SigmaStringPattern.Compile("Message", value, "contains", ignoreCase: true),
        SigmaStringPattern.Compile(
            "EventData.*", value, "contains", ignoreCase: true, separator: '\0'));

    private static EventPredicate CompileField(YamlMappingEntry item, SigmaFieldContract? contract) {
        string expression = Scalar(item.Key, "Sigma selection field");
        string[] parts = expression.Split('|');
        if (parts.Length == 2 && string.IsNullOrWhiteSpace(parts[0]) &&
            string.Equals(parts[1].Trim(), "all", StringComparison.OrdinalIgnoreCase)) {
            // '|all' without a field is a list of keywords that must all occur.
            YamlNode[] keywords = SigmaYaml.Resolve(item.Value) is YamlSequence list ? list.ToArray() : new[] { item.Value };
            return Combine(keywords.Select(static keyword => CompileKeyword(Scalar(keyword, "Sigma keyword"))).ToArray(), requireAll: true);
        }
        string field = contract == null ? MapField(parts[0]) : contract.MapField(parts[0]);
        string[] modifiers = parts.Skip(1)
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .Select(static value => value.Trim().ToLowerInvariant())
            .ToArray();
        bool requireAll = modifiers.Contains("all", StringComparer.Ordinal);
        bool ignoreCase = !modifiers.Contains("cased", StringComparer.Ordinal) &&
            !modifiers.Contains("re", StringComparer.Ordinal);
        bool anyDash = modifiers.Contains("windash", StringComparer.Ordinal);
        bool base64Offset = modifiers.Contains("base64offset", StringComparer.Ordinal);
        string[] behavior = modifiers
            .Where(static value => value is not "all" and not "cased" and not "windash" and not "base64offset")
            .ToArray();
        string? modifier = behavior.Length == 1 ? behavior[0] : null;
        // An encoded value starts somewhere inside a longer text, and its dashes are no longer readable.
        if (behavior.Length > 1 ||
            anyDash && modifier is not null and not "contains" and not "startswith" and not "endswith" ||
            base64Offset && (anyDash || modifier != "contains" ||
                modifiers.Count(static value => value == "base64offset") > 1 ||
                Array.IndexOf(modifiers, "base64offset") > Array.IndexOf(modifiers, "contains"))) {
            throw new SigmaConditionException(
                "EVXSIGMA121",
                $"Sigma field '{expression}' combines unsupported modifiers. 'all' and 'cased' may accompany one value modifier, " +
                "'windash' also a text comparison, and 'base64offset' must come before 'contains'.");
        }
        if (modifier is not null and not "contains" and not "startswith" and not "endswith" and
            not "re" and not "cidr" and not "exists") {
            throw new SigmaConditionException(
                "EVXSIGMA122",
                $"Sigma modifier '{modifier}' is not supported and was not weakened silently.");
        }
        if (modifier == "exists") {
            string exists = Scalar(item.Value, $"Sigma exists value for '{field}'");
            if (!bool.TryParse(exists, out bool required)) {
                throw new SigmaConditionException("EVXSIGMA123", "Sigma exists modifier requires true or false.");
            }
            return EventPredicate.Compare(
                field,
                required ? EventPredicateOperator.IsNotNull : EventPredicateOperator.IsNull);
        }
        YamlNode[] nodes = SigmaYaml.Resolve(item.Value) is YamlSequence values
            ? values.ToArray()
            : new[] { item.Value };
        EventPredicate[] comparisons = nodes.Select(value =>
            CreateFieldComparison(
                parts[0], field, modifier, ScalarOrNull(value), ignoreCase, anyDash, base64Offset, contract)).ToArray();
        return Combine(comparisons, requireAll);
    }

    private static EventPredicate CreateFieldComparison(
        string sigmaField,
        string field,
        string? modifier,
        string? value,
        bool ignoreCase,
        bool anyDash,
        bool base64Offset,
        SigmaFieldContract? contract) {

        if (value == null) {
            return CreateComparison(field, modifier, value, ignoreCase, anyDash);
        }
        string[] values = contract == null ? new[] { value } : contract.MapValue(sigmaField, modifier, value);
        if (base64Offset) {
            values = values.SelectMany(SigmaStringPattern.EncodeBase64AtEachOffset).ToArray();
        }
        return Combine(values
            .Select(mapped => CreateComparison(field, modifier, mapped, ignoreCase, anyDash))
            .ToArray(), requireAll: false);
    }

    private static EventPredicate CreateComparison(
        string field,
        string? modifier,
        string? value,
        bool ignoreCase,
        bool anyDash) {

        if (value == null) {
            if (modifier != null) {
                throw new SigmaConditionException(
                    "EVXSIGMA128",
                    $"Sigma null selector for '{field}' cannot use the '{modifier}' modifier.");
            }
            return EventPredicate.Compare(field, EventPredicateOperator.IsNull);
        }

        if (modifier is null or "contains" or "startswith" or "endswith") {
            return SigmaStringPattern.Compile(field, value, modifier, ignoreCase, anyDash);
        }
        EventPredicateOperator comparison = modifier switch {
            "contains" => EventPredicateOperator.Contains,
            "startswith" => EventPredicateOperator.StartsWith,
            "endswith" => EventPredicateOperator.EndsWith,
            "re" => EventPredicateOperator.MatchesRegex,
            "cidr" => EventPredicateOperator.InSubnet,
            _ => throw new SigmaConditionException("EVXSIGMA124", "Unsupported comparison modifier.")
        };
        EventPredicate predicate = EventPredicate.Compare(field, comparison, value);
        predicate.IgnoreCase = ignoreCase;
        predicate.Validate();
        return predicate;
    }

    internal static int[] GetGuaranteedEventIds(EventPredicate predicate) =>
        TryGetGuaranteedEventIds(predicate, out HashSet<int> eventIds)
            ? eventIds.OrderBy(static eventId => eventId).ToArray()
            : Array.Empty<int>();

    private static bool TryGetGuaranteedEventIds(
        EventPredicate predicate,
        out HashSet<int> eventIds) {

        eventIds = new HashSet<int>();
        if (predicate.Kind == EventPredicateKind.Comparison) {
            if (!string.Equals(predicate.Field, "EventId", StringComparison.OrdinalIgnoreCase) ||
                predicate.Operator is not EventPredicateOperator.Equal and not EventPredicateOperator.In) {
                return false;
            }
            foreach (string? value in predicate.Values) {
                if (!int.TryParse(value, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out int eventId) || eventId <= 0) {
                    return false;
                }
                eventIds.Add(eventId);
            }
            return eventIds.Count > 0;
        }
        if (predicate.Kind == EventPredicateKind.Not) {
            return false;
        }
        if (predicate.Kind == EventPredicateKind.All) {
            foreach (EventPredicate child in predicate.Children) {
                if (!TryGetGuaranteedEventIds(child, out HashSet<int> childIds)) {
                    continue;
                }
                if (eventIds.Count == 0) {
                    eventIds.UnionWith(childIds);
                } else {
                    eventIds.IntersectWith(childIds);
                }
            }
            return eventIds.Count > 0;
        }
        foreach (EventPredicate child in predicate.Children) {
            if (!TryGetGuaranteedEventIds(child, out HashSet<int> childIds)) {
                eventIds.Clear();
                return false;
            }
            eventIds.UnionWith(childIds);
        }
        return eventIds.Count > 0;
    }

    internal static string MapField(string value) {
        string field = value.Trim();
        if (field.Length == 0) {
            throw new SigmaConditionException("EVXSIGMA124", "Sigma selection field cannot be empty.");
        }
        return CanonicalFields.TryGetValue(field, out string? canonical) ? canonical : field;
    }

    private static string Scalar(YamlNode node, string description) {
        if (SigmaYaml.Resolve(node) is not YamlScalar scalar) {
            throw new SigmaConditionException("EVXSIGMA125", description + " must be a scalar value.");
        }
        return scalar.AsString();
    }

    private static string? ScalarOrNull(YamlNode node) {
        if (SigmaYaml.Resolve(node) is not YamlScalar scalar) {
            throw new SigmaConditionException("EVXSIGMA126", "Sigma field values must be scalars or scalar lists.");
        }
        string value = scalar.AsString();
        if (scalar.Style == YamlStyle.Plain &&
            (value.Length == 0 ||
             string.Equals(value, "~", StringComparison.Ordinal) ||
             string.Equals(value, "null", StringComparison.OrdinalIgnoreCase))) {
            return null;
        }
        return value;
    }

    private static EventPredicate Combine(IReadOnlyList<EventPredicate> predicates, bool requireAll) {
        if (predicates.Count == 0) {
            throw new SigmaConditionException("EVXSIGMA127", "Sigma selection cannot be empty.");
        }
        if (predicates.Count == 1) {
            return predicates[0];
        }
        return requireAll
            ? EventPredicate.AllOf(predicates.ToArray())
            : EventPredicate.AnyOf(predicates.ToArray());
    }
}
