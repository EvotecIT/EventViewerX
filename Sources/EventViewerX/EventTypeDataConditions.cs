namespace EventViewerX;

/// <summary>
/// Finds conditions on raw event data that Windows can check before it returns an event.
/// They only leave out events that the event type or the typed filter would reject anyway.
/// </summary>
internal static class EventTypeDataConditions {
    /// <summary>
    /// Splits the events of one source into parts with their own data condition. Every event ID is in one part at most.
    /// </summary>
    internal static IReadOnlyList<Part> Split(EventTypeQuery query, EventSourceDefinition source) {
        // Every requested type that reads an event has to allow the condition, so all of them are looked at per event ID.
        var wanted = new Dictionary<int, Requirement>();
        foreach (EventType type in EventTypeCatalog.Expand(query.Types)) {
            foreach (EventSourceDefinition own in EventTypeCatalog.GetSourcesForInspection(new[] { type })) {
                if (!string.Equals(own.LogName, source.LogName, StringComparison.OrdinalIgnoreCase) ||
                    !own.ProviderNames.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(source.ProviderNames)) {
                    continue;
                }
                Requirement fromFilter = query.Predicate == null ? Requirement.None : FromPredicate(type, query.Predicate);
                foreach (int id in own.EventIds) {
                    Requirement requirement = Both(ForType(type, id), fromFilter);
                    wanted[id] = wanted.TryGetValue(id, out Requirement? existing) ? Either(existing, requirement) : requirement;
                }
            }
        }

        var parts = new List<Part>();
        foreach (IGrouping<string, int> group in source.EventIds
                     .GroupBy(id => (wanted.TryGetValue(id, out Requirement? requirement) ? requirement : Requirement.None).Key, StringComparer.Ordinal)) {
            int[] ids = group.OrderBy(static id => id).ToArray();
            Requirement requirement = wanted.TryGetValue(ids[0], out Requirement? found) ? found : Requirement.None;
            // No alternatives at all means that the filter rejects every one of these events.
            if (requirement.Alternatives is not { Count: 0 }) {
                parts.Add(new Part(ids, requirement.Alternatives));
            }
        }
        return parts;
    }

    /// <summary>Builds the filters of one source. Filters that fit together become one, because Windows reads the whole log again for each.</summary>
    internal static IReadOnlyList<string> BuildXPaths(IReadOnlyList<Part> parts, Func<Part, EventFilter?> createFilter, int reservedExpressions) {
        var result = new List<string>();
        int used = 0;
        foreach (Part part in parts) {
            if (createFilter(part) is not { } filter) { continue; }
            IReadOnlyList<EventFilter> partitions = EventFilterPartitioner.Partition(filter, reservedExpressions);
            // The events are checked again after reading, so a condition that doesn't fit, or needs another read of the log, is left out.
            bool conditional = false;
            if (part.ExpressionCount > 0) {
                try {
                    IReadOnlyList<EventFilter> smaller = EventFilterPartitioner.Partition(filter, reservedExpressions + part.ExpressionCount);
                    conditional = smaller.Count <= partitions.Count;
                    if (conditional) { partitions = smaller; }
                } catch (ArgumentException) {
                    // No room for the condition, or far too many parts with it.
                }
            }
            foreach (EventFilter partition in partitions) {
                string xpath = EventFilterCompiler.BuildXPath(partition);
                int count = EventFilterCompiler.CountExpressions(partition);
                if (conditional) {
                    xpath = part.AddTo(xpath);
                    count += part.ExpressionCount;
                }
                if (result.Count > 0 && used + count + reservedExpressions <= EventFilterCompiler.MaximumXPathExpressions) {
                    result[result.Count - 1] = $"({result[result.Count - 1]}) or ({xpath})";
                    used += count;
                } else {
                    result.Add(xpath);
                    used = count;
                }
            }
        }
        return result;
    }

    private static Requirement ForType(EventType type, int eventId) => type switch {
        EventType.ADUserLogonNTLMv1 => Requirement.OneOf("LmPackageName", "NTLM V1"),
        // A domain controller writes these for every ticket, and nearly all of them succeed.
        EventType.KerberosTicketFailure when Rules.Kerberos.KerberosTicketFailure.NeedsStatus(eventId) =>
            new Requirement(new[] { new Condition("Data[@Name='Status']!='0x0'", 2) }),
        _ => Requirement.None
    };

    private static Requirement FromPredicate(EventType type, EventPredicate predicate) {
        switch (predicate.Kind) {
            case EventPredicateKind.All:
                return predicate.Children.Aggregate(Requirement.None, (current, child) => Both(current, FromPredicate(type, child)));
            case EventPredicateKind.Any when predicate.Children.Count > 0:
                return predicate.Children.Select(child => FromPredicate(type, child)).Aggregate(Either);
            case EventPredicateKind.Comparison:
                return FromComparison(type, predicate);
            default:
                return Requirement.None;
        }
    }

    private static Requirement FromComparison(EventType type, EventPredicate predicate) {
        bool kerberos = type is EventType.KerberosTGTRequest or EventType.KerberosServiceTicket;
        if (!kerberos && type != EventType.ADUserLogonNTLMv1 ||
            predicate.Operator is not (EventPredicateOperator.Equal or EventPredicateOperator.In) || predicate.Values.Count == 0) {
            return Requirement.None;
        }
        if (Is(predicate, "TypeName")) {
            return predicate.Values.Contains(type.ToString(), StringComparer.OrdinalIgnoreCase) ? Requirement.None : Requirement.Never;
        }
        if (!kerberos) {
            return Requirement.None;
        }
        if (Is(predicate, "WeakEncryptionAlgorithm") && OnlyTrue(predicate)) {
            return NotAes("TicketEncryptionType");
        }
        if (Is(predicate, "WeakSessionKeyEncryptionAlgorithm") && OnlyTrue(predicate)) {
            return NotAes("SessionKeyEncryptionType");
        }
        if (Is(predicate, "EncryptionType") && TryReadEncryption(predicate, out string[] ticket)) {
            return Requirement.OneOf("TicketEncryptionType", ticket);
        }
        if (Is(predicate, "SessionKeyEncryptionType") && TryReadEncryption(predicate, out string[] session)) {
            return Requirement.OneOf("SessionKeyEncryptionType", session);
        }
        return Requirement.None;
    }

    // Nearly every ticket uses one of these two. Windows checks a condition on all events of the log,
    // so two comparisons cost half as much as naming the four weak types.
    private static Requirement NotAes(string field) => new(new[] {
        new Condition($"Data[@Name='{field}']!='0x12' and Data[@Name='{field}']!='0x11'", 4)
    });

    private static bool Is(EventPredicate predicate, string field) => string.Equals(predicate.Field, field, StringComparison.OrdinalIgnoreCase);

    private static bool OnlyTrue(EventPredicate predicate) => predicate.Values.All(static value => bool.TryParse(value, out bool result) && result);

    private static bool TryReadEncryption(EventPredicate predicate, out string[] values) {
        var found = new List<TicketEncryptionType>();
        foreach (string? text in predicate.Values) {
            if (!EventPredicateEvaluator.TryConvertExpected(text, typeof(TicketEncryptionType), predicate.IgnoreCase, out object? value) ||
                value is not TicketEncryptionType encryption) {
                values = Array.Empty<string>();
                return false;
            }
            found.Add(encryption);
        }
        values = Hex(found);
        return true;
    }

    // Windows writes these fields as 0x17, without leading zeros.
    private static string[] Hex(IEnumerable<TicketEncryptionType> values) =>
        values.Select(static value => "0x" + ((uint)value).ToString("x", System.Globalization.CultureInfo.InvariantCulture)).Distinct().ToArray();

    // Both sides have to match, so either of them is enough to ask for. The one with fewer fields is simpler.
    private static Requirement Both(Requirement left, Requirement right) {
        if (left.Alternatives == null) { return right; }
        if (right.Alternatives == null) { return left; }
        return right.Alternatives.Count < left.Alternatives.Count ? right : left;
    }

    private static Requirement Either(Requirement left, Requirement right) =>
        left.Alternatives == null || right.Alternatives == null
            ? Requirement.None
            : new Requirement(left.Alternatives.Concat(right.Alternatives)
                .GroupBy(static condition => condition.XPath, StringComparer.Ordinal).Select(static group => group.First()).ToArray());

    /// <summary>Event IDs of one source that share a data condition.</summary>
    internal sealed class Part {
        private readonly IReadOnlyList<Condition>? _alternatives;

        internal Part(IReadOnlyList<int> eventIds, IReadOnlyList<Condition>? alternatives) {
            EventIds = eventIds;
            _alternatives = alternatives;
        }

        internal IReadOnlyList<int> EventIds { get; }

        /// <summary>Number of expressions the condition needs, which Windows limits for each query.</summary>
        internal int ExpressionCount => _alternatives?.Sum(static condition => condition.ExpressionCount) ?? 0;

        internal string AddTo(string xpath) =>
            _alternatives == null
                ? xpath
                : $"({xpath}) and (*[EventData[{string.Join(" or ", _alternatives.Select(static condition => $"({condition.XPath})"))}]])";
    }

    /// <summary>A condition on event data in the form Windows expects.</summary>
    internal sealed class Condition {
        internal Condition(string xpath, int expressionCount) {
            XPath = xpath;
            ExpressionCount = expressionCount;
        }

        internal string XPath { get; }
        /// <summary>The field name and its value count as one each, like everywhere else.</summary>
        internal int ExpressionCount { get; }
    }

    /// <summary>Conditions of which at least one must be met. Null means no condition, and none means no event can match.</summary>
    private sealed class Requirement {
        internal static readonly Requirement None = new(null);
        internal static readonly Requirement Never = new(Array.Empty<Condition>());

        internal Requirement(IReadOnlyList<Condition>? alternatives) {
            Alternatives = alternatives;
            Key = alternatives == null
                ? "*"
                : string.Join("\n", alternatives.Select(static condition => condition.XPath).OrderBy(static xpath => xpath, StringComparer.Ordinal));
        }

        internal IReadOnlyList<Condition>? Alternatives { get; }
        internal string Key { get; }

        internal static Requirement OneOf(string field, params string[] values) =>
            new(new[] { new Condition(string.Join(" or ", values.Select(value => $"Data[@Name='{field}']='{value}'")), values.Length * 2) });
    }
}
