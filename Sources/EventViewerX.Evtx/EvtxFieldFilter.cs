using System.Globalization;

namespace EventViewerX.Evtx;

/// <summary>
/// Evaluates common event filters on the fields that the renderer reported, without building a document.
/// It covers comparisons of elements and attributes below the event, combined with "and", "or", "not" and parentheses.
/// Every other expression, and every value that XPath would have to convert in an unusual way, is left to the
/// XPath engine.
/// </summary>
internal sealed class EvtxFieldFilter {
    private const int MaximumNesting = 32;
    // Larger numbers in text do not convert to a double exactly.
    private const int MaximumNumberLength = 15;
    private readonly string _xpath;
    private int _position;
    private int _nesting;
    private Condition _root = null!;
    private Condition? _systemPart;

    private EvtxFieldFilter(string xpath) => _xpath = xpath;

    /// <summary>Creates a filter, or returns null when the expression needs the XPath engine.</summary>
    internal static EvtxFieldFilter? TryCreate(string xpath) {
        var filter = new EvtxFieldFilter(xpath);
        Condition? root = filter.ReadOr(isEvent: false);
        filter.SkipSpace();
        if (root == null || filter._position != xpath.Length) {
            return null;
        }
        filter._root = root;
        var names = new HashSet<string>(StringComparer.Ordinal);
        filter._systemPart = root.GetSystemPart(names);
        filter.SystemNames = filter._systemPart == null ? null : names.ToArray();
        return filter;
    }

    /// <summary>Returns whether the event matches, or null when the XPath engine has to decide.</summary>
    internal bool? IsMatch(EvtxEventProjector source) => source.ElementCount == 0 ? null : _root.IsMatch(source, 0);

    /// <summary>
    /// Gets the names of the System values that can already reject an event, or null when there are none.
    /// </summary>
    internal string[]? SystemNames { get; private set; }

    /// <summary>Returns whether these System values alone rule the event out.</summary>
    internal bool IsRejectedBySystem(EvtxEventProjector source) => _systemPart?.IsMatch(source, 0) == false;

    // isEvent is false outside "*[...]", where the only step selects the event itself.
    private Condition? ReadOr(bool isEvent) => ReadList("or", isEvent);

    private Condition? ReadList(string keyword, bool isEvent) {
        var items = new List<Condition>(1);
        do {
            Condition? item = keyword == "or" ? ReadList("and", isEvent) : ReadOperand(isEvent);
            if (item == null) {
                return null;
            }
            items.Add(item);
        } while (TryReadKeyword(keyword));
        return items.Count == 1 ? items[0] : new ListCondition(items.ToArray(), isAnd: keyword == "and");
    }

    private Condition? ReadOperand(bool isEvent) {
        if (TryRead('(')) {
            if (++_nesting > MaximumNesting) {
                return null;
            }
            Condition? inner = ReadOr(isEvent);
            _nesting--;
            return inner != null && TryRead(')') ? inner : null;
        }
        if (!isEvent) {
            return TryRead('*') && TryRead('[') && ReadOr(isEvent: true) is { } filter && TryRead(']') ? filter : null;
        }
        bool isAttribute = TryRead('@');
        string? name = ReadName();
        if (name == null || (isAttribute && name == "xmlns")) {
            return null;
        }
        if (!isAttribute && name == "not" && TryRead('(')) {
            if (++_nesting > MaximumNesting) {
                return null;
            }
            Condition? inner = ReadOr(isEvent);
            _nesting--;
            return inner != null && TryRead(')') ? new NotCondition(inner) : null;
        }
        Condition? predicate = null;
        if (!isAttribute && TryRead('[')) {
            if (++_nesting > MaximumNesting || (predicate = ReadOr(isEvent: true)) == null || !TryRead(']')) {
                return null;
            }
            _nesting--;
        }
        string? comparison = ReadComparison();
        if (comparison == null) {
            return new ValueCondition(name, isAttribute, predicate, null, null, null, null);
        }
        SkipSpace();
        if (_position < _xpath.Length && _xpath[_position] is '\'' or '"') {
            char quote = _xpath[_position];
            int end = _xpath.IndexOf(quote, _position + 1);
            if (end < 0) {
                return null;
            }
            string text = _xpath.Substring(_position + 1, end - _position - 1);
            _position = end + 1;
            if (isAttribute && name == "SystemTime") {
                // The matcher compares this attribute as a time, but not when the literal contains a quote.
                return text.IndexOfAny(['\'', '"']) < 0 && TryReadTime(text, out DateTime time)
                    ? new ValueCondition(name, isAttribute, predicate, comparison, null, null, time)
                    : null;
            }
            return text.IndexOf("@SystemTime", StringComparison.Ordinal) < 0
                ? new ValueCondition(name, isAttribute, predicate, comparison, text, null, null)
                : null;
        }
        int start = _position;
        while (_position < _xpath.Length && _xpath[_position] is >= '0' and <= '9') {
            _position++;
        }
        // A decimal point, a sign or an operator after the digits makes the caller fail at the next character.
        string digits = _xpath.Substring(start, _position - start);
        return TryReadWholeNumber(digits, out decimal whole)
            ? new ValueCondition(name, isAttribute, predicate, comparison, null, TryReadNumber(digits, out double number) ? number : double.NaN, null, whole)
            : null;
    }

    private string? ReadComparison() {
        SkipSpace();
        foreach (string comparison in Comparisons) {
            if (string.CompareOrdinal(_xpath, _position, comparison, 0, comparison.Length) == 0) {
                _position += comparison.Length;
                return comparison;
            }
        }
        return null;
    }

    private static readonly string[] Comparisons = { "!=", ">=", "<=", "=", ">", "<" };

    private string? ReadName() {
        SkipSpace();
        int start = _position;
        while (_position < _xpath.Length && IsNameCharacter(_xpath[_position], _position == start)) {
            _position++;
        }
        string name = _xpath.Substring(start, _position - start);
        return name.Length == 0 || name is "and" or "or" or "div" or "mod" ? null : name;
    }

    private static bool IsNameCharacter(char value, bool isFirst) =>
        value is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_' ||
        (!isFirst && value is (>= '0' and <= '9') or '-' or '.');

    private bool TryReadKeyword(string keyword) {
        SkipSpace();
        int end = _position + keyword.Length;
        if (string.CompareOrdinal(_xpath, _position, keyword, 0, keyword.Length) != 0 ||
            (end < _xpath.Length && IsNameCharacter(_xpath[end], isFirst: false))) {
            return false;
        }
        _position = end;
        return true;
    }

    private bool TryRead(char value) {
        SkipSpace();
        if (_position >= _xpath.Length || _xpath[_position] != value) {
            return false;
        }
        _position++;
        return true;
    }

    private void SkipSpace() {
        while (_position < _xpath.Length && _xpath[_position] is ' ' or '\t' or '\r' or '\n') {
            _position++;
        }
    }

    private static bool TryReadNumber(string text, out double number) {
        number = 0;
        if (text.Length is 0 or > MaximumNumberLength) {
            return false;
        }
        foreach (char character in text) {
            if (character is < '0' or > '9') {
                return false;
            }
            number = number * 10 + (character - '0');
        }
        return true;
    }

    /// <summary>Reads a decimal or hexadecimal number of up to 64 bits.</summary>
    private static bool TryReadWholeNumber(string text, out decimal number) {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
            bool isHex = ulong.TryParse(text.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong bits);
            number = bits;
            return isHex;
        }
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    private static bool TryReadTime(string text, out DateTime time) {
        if (SavedEventXmlProjector.TryReadUtcTime(text, out time)) {
            return true;
        }
        const DateTimeStyles styles = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
        bool isTime = DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, styles, out DateTimeOffset value);
        time = value.UtcDateTime;
        return isTime;
    }

    private static bool Compare(int order, string comparison) => comparison switch {
        "=" => order == 0,
        "!=" => order != 0,
        ">=" => order >= 0,
        "<=" => order <= 0,
        ">" => order > 0,
        _ => order < 0
    };

    private abstract class Condition {
        internal abstract bool? IsMatch(EvtxEventProjector source, int element);

        /// <summary>
        /// Gets the part that every matching event fulfills and that only needs System. Adds the names it uses.
        /// </summary>
        internal abstract Condition? GetSystemPart(HashSet<string> names);

        internal abstract void AddNames(HashSet<string> names);
    }

    private sealed class ListCondition : Condition {
        private readonly Condition[] _items;
        private readonly bool _isAnd;

        internal ListCondition(Condition[] items, bool isAnd) {
            _items = items;
            _isAnd = isAnd;
        }

        internal override bool? IsMatch(EvtxEventProjector source, int element) {
            bool? result = _isAnd;
            foreach (Condition item in _items) {
                bool? matched = item.IsMatch(source, element);
                if (matched == !_isAnd) {
                    return matched;
                }
                if (matched == null) {
                    result = null;
                }
            }
            return result;
        }

        internal override Condition? GetSystemPart(HashSet<string> names) {
            Condition[] parts = _items.Select(item => item.GetSystemPart(names)).OfType<Condition>().ToArray();
            // One alternative that needs other fields can still match.
            return parts.Length == 0 || (!_isAnd && parts.Length < _items.Length) ? null : new ListCondition(parts, _isAnd);
        }

        internal override void AddNames(HashSet<string> names) {
            foreach (Condition item in _items) {
                item.AddNames(names);
            }
        }
    }

    private sealed class NotCondition : Condition {
        private readonly Condition _item;

        internal NotCondition(Condition item) => _item = item;

        internal override bool? IsMatch(EvtxEventProjector source, int element) => !_item.IsMatch(source, element);

        // Other fields could still make the condition inside false, so System alone can't reject an event.
        internal override Condition? GetSystemPart(HashSet<string> names) => null;

        internal override void AddNames(HashSet<string> names) => _item.AddNames(names);
    }

    /// <summary>Tests an attribute or the children with one name. XPath needs only one of them to match.</summary>
    private sealed class ValueCondition : Condition {
        private readonly string _name;
        private readonly bool _isAttribute;
        private readonly Condition? _predicate;
        private readonly string? _comparison;
        private readonly string? _text;
        private readonly double? _number;
        private readonly DateTime? _time;
        private readonly decimal? _whole;

        internal ValueCondition(string name, bool isAttribute, Condition? predicate, string? comparison,
            string? text, double? number, DateTime? time, decimal? whole = null) {

            _name = name;
            _isAttribute = isAttribute;
            _predicate = predicate;
            _comparison = comparison;
            _text = text;
            _number = number;
            _time = time;
            _whole = text == null ? whole : TryReadWholeNumber(text, out decimal value) ? value : null;
        }

        internal override bool? IsMatch(EvtxEventProjector source, int element) {
            if (_isAttribute) {
                string? value = source.FindAttribute(element, _name);
                return value == null ? false : IsValueMatch(value, isWholeNumber: false);
            }
            bool? result = false;
            for (int child = source.FindChild(element, _name); child >= 0;
                 child = source.FindChild(element, _name, child)) {
                bool? matched = _predicate == null ? true : _predicate.IsMatch(source, child);
                if (matched != false && _comparison != null) {
                    bool? isValue = IsValueMatch(source.ReadValue(child), source.IsWholeNumber(child));
                    matched = isValue == false ? false : matched == null ? null : isValue;
                }
                if (matched == true) {
                    return true;
                }
                if (matched == null) {
                    result = null;
                }
            }
            return result;
        }

        internal override Condition? GetSystemPart(HashSet<string> names) {
            if (_isAttribute || _name != "System" || _predicate == null || _comparison != null) {
                return null;
            }
            _predicate.AddNames(names);
            return this;
        }

        internal override void AddNames(HashSet<string> names) {
            if (!_isAttribute) {
                names.Add(_name);
            }
        }

        private bool? IsValueMatch(string value, bool isWholeNumber) {
            if (_comparison == null) {
                return true;
            }
            if (_number is { } expected && !double.IsNaN(expected) && TryReadNumber(value, out double number)) {
                return Compare(number.CompareTo(expected), _comparison);
            }
            // Windows compares a stored number as a number, so 16, '16' and '0x10' all find 0x10. Text stays text.
            if (isWholeNumber && _whole.HasValue && TryReadWholeNumber(value, out decimal stored)) {
                return Compare(stored.CompareTo(_whole.Value), _comparison);
            }
            if (_text != null) {
                if (_comparison is not ("=" or "!=")) {
                    return null;
                }
                return WindowsTextComparer.Instance.Equals(value, _text) == (_comparison == "=");
            }
            if (_time.HasValue) {
                return SavedEventXmlProjector.TryReadUtcTime(value, out DateTime time)
                    ? Compare(time.Ticks.CompareTo(_time.Value.Ticks), _comparison)
                    : null;
            }
            return null;
        }
    }
}
