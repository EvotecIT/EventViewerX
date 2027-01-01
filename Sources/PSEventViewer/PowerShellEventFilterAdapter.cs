using System.Collections;
using System.Globalization;

namespace PSEventViewer;

/// <summary>
/// Converts the public PowerShell hashtable contract into the reusable EventViewerX query model.
/// </summary>
internal static class PowerShellEventFilterAdapter {
    private const string SelectTable = "FilterHashtable";
    private const string SuppressTable = "SuppressHashFilter";

    private static readonly HashSet<string> ReservedKeys = new(
        new[] {
            "LogName",
            "Path",
            "ProviderName",
            "Keywords",
            "Id",
            "Level",
            "StartTime",
            "EndTime",
            "UserID",
            "Data",
            SuppressTable
        },
        StringComparer.OrdinalIgnoreCase);

    internal static PowerShellEventFilterBinding Bind(Hashtable source) {
        if (source == null) {
            throw new ArgumentNullException(nameof(source));
        }

        string[] logNames = ReadNames(source, "LogName", SelectTable);
        string[] paths = ReadNames(source, "Path", SelectTable);
        EventFilter select = BindFilter(source);
        bool hasProviders = select.ProviderNames != null;
        if (logNames.Length == 0 &&
            paths.Length == 0 &&
            !hasProviders) {
            throw new PSArgumentException(
                "FilterHashtable must contain LogName, Path, or ProviderName.");
        }

        EventFilter? suppress = null;
        if (TryGetValue(source, SuppressTable, out object? rawSuppress)) {
            if (PowerShellEventInput.Unwrap(rawSuppress) is not Hashtable suppressTable) {
                throw new PSArgumentException(
                    "SuppressHashFilter needs a hashtable such as @{ Id = 4624 }. To leave out nothing, remove the key.");
            }
            if (ContainsKey(suppressTable, "LogName") ||
                ContainsKey(suppressTable, "Path") ||
                ContainsKey(suppressTable, SuppressTable)) {
                throw new PSArgumentException(
                    "SuppressHashFilter describes event predicates only; LogName, Path and SuppressHashFilter belong in the outer FilterHashtable.");
            }
            suppress = BindFilter(suppressTable, SuppressTable);
        }

        return new PowerShellEventFilterBinding(
            logNames,
            paths,
            select,
            suppress,
            logNames.Length == 0 &&
            paths.Length == 0 &&
            hasProviders);
    }

    /// <summary>
    /// Reads the conditions of a table. A key without a value is refused, because leaving out the condition would select every event
    /// and, in SuppressHashFilter, leave out none.
    /// </summary>
    private static EventFilter BindFilter(Hashtable source, string table = SelectTable) {
        var namedData = new Dictionary<string, IReadOnlyList<string>>(
            StringComparer.Ordinal);
        foreach (DictionaryEntry entry in source) {
            string key = Convert.ToString(
                Unwrap(entry.Key),
                CultureInfo.InvariantCulture) ?? string.Empty;
            if (key.Length == 0) {
                throw new PSArgumentException($"{table} has a key without a name.");
            }
            if (!ReservedKeys.Contains(key)) {
                namedData[key] = ReadTexts(entry.Value, key, table);
            }
        }

        return new EventFilter {
            EventIds = ReadNumbers(source, "Id", table, int.MinValue, int.MaxValue)?.Select(static value => (int)value).ToArray(),
            ProviderNames = NullWhenEmpty(ReadNames(source, "ProviderName", table)),
            Keywords = ReadNumbers(source, "Keywords", table, long.MinValue, long.MaxValue),
            Levels = ReadNumbers(source, "Level", table, byte.MinValue, byte.MaxValue)?.Select(static value => (byte)value).ToArray(),
            StartTime = ReadTime(source, "StartTime", table),
            EndTime = ReadTime(source, "EndTime", table),
            UserIds = NullWhenEmpty(ReadNames(source, "UserID", table)),
            Data = TryGetValue(source, "Data", out object? data) ? ReadTexts(data, "Data", table) : null,
            NamedData = namedData.Count == 0 ? null : namedData
        };
    }

    internal static EventFilter BindWatcherFilter(
        Hashtable source) {

        if (ContainsKey(source, "LogName") ||
            ContainsKey(source, "Path") ||
            ContainsKey(source, SuppressTable)) {
            throw new PSArgumentException(
                "Watcher FilterHashtable accepts event predicates only. Use the LogName parameter for the subscription source; Path and SuppressHashFilter are not supported by EvtSubscribe.");
        }
        return source.Count > 0
            ? BindFilter(source)
            : throw new PSArgumentException("FilterHashtable is empty. Leave the parameter out to watch every event of the log.");
    }

    internal static EventFilter CreateFilter(
        IReadOnlyList<int>? eventIds,
        IReadOnlyList<long>? recordIds,
        IReadOnlyList<string>? providerNames,
        IReadOnlyList<Level>? levels,
        IReadOnlyList<long>? keywords,
        DateTime? startTime,
        DateTime? endTime,
        TimePeriod? timePeriod,
        IReadOnlyList<string>? userIds,
        IReadOnlyList<string>? data,
        Hashtable? namedData,
        Hashtable? excludedNamedData,
        IReadOnlyList<int>? excludedEventIds) {

        (DateTime? resolvedStart, DateTime? resolvedEnd) =
            EventTimeRange.Resolve(startTime, endTime, timePeriod);
        return new EventFilter {
            EventIds = eventIds,
            RecordIds = recordIds,
            ProviderNames = Normalize(providerNames),
            Levels = levels?.Select(static value => (byte)value).ToArray(),
            Keywords = keywords,
            StartTime = resolvedStart,
            EndTime = resolvedEnd,
            UserIds = Normalize(userIds),
            Data = data,
            NamedData = ConvertNamedData(namedData),
            ExcludedNamedData = ConvertNamedData(excludedNamedData),
            ExcludedEventIds = excludedEventIds
        };
    }

    internal static IReadOnlyDictionary<string, IReadOnlyList<string>>?
        ConvertNamedData(Hashtable? table) {

        if (table == null || table.Count == 0) {
            return null;
        }
        var output = new Dictionary<string, IReadOnlyList<string>>(
            StringComparer.Ordinal);
        foreach (DictionaryEntry entry in table) {
            string key = EventFilterValueConverter
                .ToInvariantString(Unwrap(entry.Key))
                .Trim();
            if (key.Length == 0) {
                throw new PSArgumentException(
                    "Named-data filter keys cannot be empty.");
            }
            output[key] = ReadSelection(entry.Value, key, "The named-data filter")
                .Select(EventFilterValueConverter.ToInvariantString)
                .ToArray();
        }
        return output;
    }

    private static IReadOnlyList<string>? Normalize(IReadOnlyList<string>? values) =>
        values?.Select(static value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static long[]? ReadNumbers(Hashtable source, string key, string table, long minimum, long maximum) {
        if (!TryGetValue(source, key, out object? raw)) {
            return null;
        }
        return ReadSelection(raw, key, table)
            .Select(value => WholeNumber.TryRead(value, out long number) && number >= minimum && number <= maximum
                ? number
                : throw new PSArgumentException(
                    $"{table} key '{key}' accepts whole numbers such as 4 or 0x4, not '{Convert.ToString(value, CultureInfo.InvariantCulture)}'."))
            .Distinct()
            .ToArray();
    }

    /// <summary>Reads text as Get-WinEvent does: in the date format of the current culture, and in no other.</summary>
    private static DateTime? ReadTime(
        Hashtable source,
        string key,
        string table) {

        if (!TryGetValue(source, key, out object? raw)) {
            return null;
        }
        object[] values = ReadSelection(raw, key, table);
        if (values.Length != 1) {
            throw new PSArgumentException(
                $"{table} key '{key}' accepts one value.");
        }
        switch (values[0]) {
            case DateTime time:
                return time;
            case DateTimeOffset time:
                return time.LocalDateTime;
        }
        string text = Convert.ToString(values[0], CultureInfo.CurrentCulture) ?? string.Empty;
        return DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out DateTime parsed)
            ? parsed
            : throw new PSArgumentException(
                $"{table} key '{key}' accepts a DateTime, or text in the date format of the current culture ({CultureInfo.CurrentCulture.Name}) such as {DateTime.Today:d} or {DateTime.Today:yyyy-MM-dd}, not '{text}'.");
    }

    /// <summary>Reads names, which cannot be blank. Returns an empty list when the key is missing.</summary>
    private static string[] ReadNames(Hashtable source, string key, string table) {
        if (!TryGetValue(source, key, out object? raw)) {
            return Array.Empty<string>();
        }
        string[] names = ReadTexts(raw, key, table).Select(static name => name.Trim()).ToArray();
        return names.All(static name => name.Length > 0)
            ? names.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
            : throw new PSArgumentException($"{table} key '{key}' contains an empty name.");
    }

    private static string[] ReadTexts(object? raw, string key, string table) =>
        ReadSelection(raw, key, table)
            .Select(value => ConvertText(value, key, table))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static object[] ReadSelection(object? raw, string key, string table) {
        object? value = PowerShellEventInput.Unwrap(raw);
        object?[] values = value is string || value is not IEnumerable items
            ? new[] { value }
            : items.Cast<object?>().Select(PowerShellEventInput.Unwrap).ToArray();
        if (values.Length == 0 || values.Any(PowerShellEventInput.IsNull)) {
            throw new PSArgumentException(
                $"{table} key '{key}' {(values.Length == 0 ? "is empty" : "contains null")}. Give it a value, or remove the key if it must not limit the events.");
        }
        return values!;
    }

    private static string[]? NullWhenEmpty(string[] values) => values.Length == 0 ? null : values;

    private static string ConvertText(object value, string key, string table) {
        try {
            return LanguagePrimitives.ConvertTo<string>(value);
        } catch (PSInvalidCastException exception) {
            throw new PSArgumentException(
                $"{table} key '{key}' contains an invalid value: {exception.Message}",
                exception);
        }
    }

    private static object Unwrap(object value) {
        if (value is PSObject psObject && psObject.BaseObject != null) {
            return psObject.BaseObject;
        }
        return value;
    }

    private static bool ContainsKey(
        Hashtable source,
        string key) {

        return TryGetValue(source, key, out _);
    }

    private static bool TryGetValue(
        Hashtable source,
        string key,
        out object? value) {

        foreach (DictionaryEntry entry in source) {
            if (string.Equals(
                    Convert.ToString(entry.Key, CultureInfo.InvariantCulture),
                    key,
                    StringComparison.OrdinalIgnoreCase)) {
                value = entry.Value;
                return true;
            }
        }
        value = null;
        return false;
    }
}

internal sealed class PowerShellEventFilterBinding {
    internal PowerShellEventFilterBinding(
        IReadOnlyList<string> logNames,
        IReadOnlyList<string> paths,
        EventFilter select,
        EventFilter? suppress,
        bool providerOnly) {

        LogNames = logNames;
        Paths = paths;
        Select = select;
        Suppress = suppress;
        ProviderOnly = providerOnly;
    }

    internal IReadOnlyList<string> LogNames { get; }
    internal IReadOnlyList<string> Paths { get; }
    internal bool UsesChannels => LogNames.Count > 0;
    internal EventFilter Select { get; }
    internal EventFilter? Suppress { get; }
    internal bool UsesFiles => Paths.Count > 0;
    internal bool ProviderOnly { get; }
}
