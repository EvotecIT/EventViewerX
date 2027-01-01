namespace EventViewerX;

/// <summary>
/// Keeps an empty list of values from selecting everything. Null means that a condition is not set; an empty list means that a caller
/// looked for values and found none.
/// </summary>
internal static class EventSelection {
    /// <summary>Returns null for an empty list, for lists that are documented as optional.</summary>
    internal static T[]? NullWhenEmpty<T>(IEnumerable<T>? values) => values?.ToArray() is { Length: > 0 } found ? found : null;

    /// <summary>Refuses a list without values.</summary>
    internal static void Ensure<T>(IReadOnlyCollection<T>? values, string property, string parameterName) {
        if (values is { Count: 0 }) {
            throw Empty(property, parameterName);
        }
    }

    /// <summary>Refuses a list without names. Blank names would be dropped and leave the list empty.</summary>
    internal static void EnsureNames(IReadOnlyCollection<string>? values, string property, string parameterName) {
        if (values != null && values.All(static value => string.IsNullOrWhiteSpace(value))) {
            throw Empty(property, parameterName);
        }
    }

    /// <summary>Refuses a filter with an empty list. Exclusions may be empty, because they then leave out nothing.</summary>
    internal static void Ensure(EventFilter? filter, string parameterName) {
        if (filter == null) {
            return;
        }
        Ensure(filter.EventIds, nameof(filter.EventIds), parameterName);
        Ensure(filter.RecordIds, nameof(filter.RecordIds), parameterName);
        EnsureNames(filter.ProviderNames, nameof(filter.ProviderNames), parameterName);
        Ensure(filter.Levels, nameof(filter.Levels), parameterName);
        Ensure(filter.Keywords, nameof(filter.Keywords), parameterName);
        EnsureNames(filter.UserIds, nameof(filter.UserIds), parameterName);
        Ensure(filter.Data, nameof(filter.Data), parameterName);
    }

    private static ArgumentException Empty(string property, string parameterName) =>
        new($"{property} is an empty list, which selects nothing. Set it to null to leave the condition out.", parameterName);
}
