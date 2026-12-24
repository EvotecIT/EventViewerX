using System.Text.RegularExpressions;

namespace EventViewerX.Sigma;

/// <summary>
/// Rewrites a predicate so that it matches only when the fields present in the event prove the match.
/// Windows leaves a field empty when its policy is off and omits it in older event versions, so without this
/// an exclusion such as "not CommandLine contains X" would match every event that lacks a command line.
/// </summary>
internal static class SigmaKnownDataPredicate {
    internal static EventPredicate Create(EventPredicate predicate) => WhenTrue(predicate);

    private static EventPredicate WhenTrue(EventPredicate predicate) {
        switch (predicate.Kind) {
            case EventPredicateKind.All:
                return EventPredicate.AllOf(predicate.Children.Select(WhenTrue).ToArray());
            case EventPredicateKind.Any:
                return EventPredicate.AnyOf(predicate.Children.Select(WhenTrue).ToArray());
            case EventPredicateKind.Not:
                return WhenFalse(predicate.Children[0]);
        }
        if (SigmaFieldContract.IsSystemField(predicate.Field!)) {
            return predicate;
        }
        if (SelectsEmpty(predicate)) {
            throw EmptySelection(predicate.Field!);
        }
        if (predicate.Operator == EventPredicateOperator.IsNotNull) {
            return HasValue(predicate.Field!);
        }
        return AcceptsEmpty(predicate)
            ? EventPredicate.AllOf(predicate, HasValue(predicate.Field!))
            : predicate;
    }

    private static EventPredicate WhenFalse(EventPredicate predicate) {
        // One field: once it is present, the whole expression can be negated as it stands.
        if (predicate.Kind is EventPredicateKind.All or EventPredicateKind.Any &&
            TryGetSingleField(predicate, out string? field)) {
            return SigmaFieldContract.IsSystemField(field!)
                ? EventPredicate.Not(predicate)
                : EventPredicate.AllOf(EventPredicate.Not(predicate), HasValue(field!));
        }
        switch (predicate.Kind) {
            case EventPredicateKind.All:
                return EventPredicate.AnyOf(predicate.Children.Select(WhenFalse).ToArray());
            case EventPredicateKind.Any:
                return EventPredicate.AllOf(predicate.Children.Select(WhenFalse).ToArray());
            case EventPredicateKind.Not:
                return WhenTrue(predicate.Children[0]);
        }
        if (SigmaFieldContract.IsSystemField(predicate.Field!)) {
            return EventPredicate.Not(predicate);
        }
        if (predicate.Operator == EventPredicateOperator.IsNotNull) {
            throw EmptySelection(predicate.Field!);
        }
        return SelectsEmpty(predicate)
            ? HasValue(predicate.Field!)
            : EventPredicate.AllOf(EventPredicate.Not(predicate), HasValue(predicate.Field!));
    }

    private static bool TryGetSingleField(EventPredicate predicate, out string? field) {
        field = null;
        foreach (EventPredicate child in predicate.Children) {
            string? childField;
            if (child.Kind == EventPredicateKind.Comparison) {
                if (child.Operator == EventPredicateOperator.IsNotNull) {
                    return false;
                }
                childField = child.Field;
            } else if (child.Kind == EventPredicateKind.Not || !TryGetSingleField(child, out childField)) {
                return false;
            }
            if (field != null && !string.Equals(field, childField, StringComparison.OrdinalIgnoreCase)) {
                return false;
            }
            field = childField;
        }
        return field != null;
    }

    private static EventPredicate HasValue(string field) => EventPredicate.AllOf(
        EventPredicate.Compare(field, EventPredicateOperator.IsNotNull),
        IsNotEmpty(field));

    /// <summary>Rejects an empty value but lets an absent field through, which the engine reports itself.</summary>
    internal static EventPredicate IsNotEmpty(string field) =>
        EventPredicate.Not(EventPredicate.Compare(field, EventPredicateOperator.Equal, string.Empty));

    private static bool SelectsEmpty(EventPredicate predicate) =>
        predicate.Operator == EventPredicateOperator.IsNull ||
        predicate.Operator == EventPredicateOperator.Equal && string.IsNullOrEmpty(predicate.Values[0]);

    private static bool AcceptsEmpty(EventPredicate predicate) => predicate.Operator switch {
        EventPredicateOperator.Contains or
            EventPredicateOperator.StartsWith or
            EventPredicateOperator.EndsWith => string.IsNullOrEmpty(predicate.Values[0]),
        EventPredicateOperator.MatchesRegex => Regex.IsMatch(
            string.Empty,
            predicate.Values[0] ?? string.Empty,
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(250)),
        _ => false
    };

    private static SigmaConditionException EmptySelection(string field) => new(
        "EVXSIGMA027",
        $"The rule looks for an empty '{field}', but the event also leaves that field empty or out when Windows did not record it. The two cases cannot be told apart.");
}
