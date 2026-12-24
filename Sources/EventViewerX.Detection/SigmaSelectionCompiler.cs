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
            ["User"] = "Who",
            ["TargetUserName"] = "TargetUserName",
            ["IpAddress"] = "IpAddress",
            ["SourceIp"] = "IpAddress"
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
            return EventPredicate.Compare(
                "Message",
                EventPredicateOperator.Contains,
                scalar.AsString());
        }
        throw new SigmaConditionException("EVXSIGMA120", "Unsupported Sigma selection node.");
    }

    private static EventPredicate CompileField(YamlMappingEntry item, SigmaFieldContract? contract) {
        string expression = Scalar(item.Key, "Sigma selection field");
        string[] parts = expression.Split('|');
        string field = contract == null ? MapField(parts[0]) : contract.MapField(parts[0]);
        string[] modifiers = parts.Skip(1)
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .Select(static value => value.Trim().ToLowerInvariant())
            .ToArray();
        bool requireAll = modifiers.Contains("all", StringComparer.Ordinal);
        bool ignoreCase = !modifiers.Contains("cased", StringComparer.Ordinal) &&
            !modifiers.Contains("re", StringComparer.Ordinal);
        string[] behavior = modifiers.Where(static value => value is not "all" and not "cased").ToArray();
        if (behavior.Length > 1) {
            throw new SigmaConditionException(
                "EVXSIGMA121",
                $"Sigma field '{expression}' combines unsupported modifiers. Only 'all' or 'cased' may accompany one value modifier.");
        }
        string? modifier = behavior.SingleOrDefault();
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
            CreateFieldComparison(parts[0], field, modifier, ScalarOrNull(value), ignoreCase, contract)).ToArray();
        return Combine(comparisons, requireAll);
    }

    private static EventPredicate CreateFieldComparison(
        string sigmaField,
        string field,
        string? modifier,
        string? value,
        bool ignoreCase,
        SigmaFieldContract? contract) {

        if (contract == null || value == null) {
            return CreateComparison(field, modifier, value, ignoreCase);
        }
        return Combine(contract.MapValue(sigmaField, modifier, value)
            .Select(mapped => CreateComparison(field, modifier, mapped, ignoreCase))
            .ToArray(), requireAll: false);
    }

    private static EventPredicate CreateComparison(
        string field,
        string? modifier,
        string? value,
        bool ignoreCase) {

        if (value == null) {
            if (modifier != null) {
                throw new SigmaConditionException(
                    "EVXSIGMA128",
                    $"Sigma null selector for '{field}' cannot use the '{modifier}' modifier.");
            }
            return EventPredicate.Compare(field, EventPredicateOperator.IsNull);
        }

        if (modifier is null or "contains" or "startswith" or "endswith") {
            return SigmaStringPattern.Compile(field, value, modifier, ignoreCase);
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

    private static string MapField(string value) {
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
