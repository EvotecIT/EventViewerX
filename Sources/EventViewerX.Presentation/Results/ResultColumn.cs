namespace EventViewerX.Presentation;

/// <summary>What a value is, which decides how it is written and aligned.</summary>
internal enum ResultKind {
    Text,
    State,
    Number,
    Size,
    Share,
    Time,
    Computer
}

/// <summary>How good or bad a state is. The text always says it too, so nothing depends on color.</summary>
internal enum ResultTone {
    /// <summary>Says something, but nothing good or bad.</summary>
    Plain,
    /// <summary>Expected and of little interest.</summary>
    Quiet,
    Good,
    Warning,
    Bad
}

/// <summary>A verdict in words, with its tone.</summary>
internal readonly struct ResultState {
    internal ResultState(string text, ResultTone tone) {
        Text = text;
        Tone = tone;
    }

    internal string Text { get; }
    internal ResultTone Tone { get; }

    internal static ResultState Good(string text) => new(text, ResultTone.Good);
    internal static ResultState Quiet(string text) => new(text, ResultTone.Quiet);
    internal static ResultState Warning(string text) => new(text, ResultTone.Warning);
    internal static ResultState Bad(string text) => new(text, ResultTone.Bad);
    internal static ResultState Of(bool good, string yes, string no, ResultTone otherwise = ResultTone.Bad) => good ? Good(yes) : new ResultState(no, otherwise);

    public override string ToString() => Text;
}

/// <summary>How often something went wrong, in words for one and for many.</summary>
internal readonly struct ResultProblem {
    internal ResultProblem(ResultTone tone, long count, string one, string? many = null) {
        Tone = tone;
        Count = count;
        One = one;
        Many = many ?? one + "s";
    }

    internal ResultTone Tone { get; }
    internal long Count { get; }
    internal string One { get; }
    internal string Many { get; }
}

/// <summary>One value of a result: a column in a list, and a line when the result is shown alone.</summary>
internal sealed class ResultColumn {
    internal ResultColumn(string heading, ResultKind kind, Func<object, object?> read, string? property) {
        Heading = heading;
        Kind = kind;
        Read = read;
        Property = property;
    }

    internal string Heading { get; }
    internal ResultKind Kind { get; }
    internal Func<object, object?> Read { get; }

    /// <summary>The property that holds exactly this value, or null when the view converts or combines something.</summary>
    internal string? Property { get; }

    /// <summary>Only shown when the result is alone. A list has no room for it.</summary>
    internal bool IsDetail { get; set; }

    /// <summary>Takes the width that other columns leave, and may use a second line.</summary>
    internal bool IsWide { get; set; }

    /// <summary>Characters for a text in a table of fixed width.</summary>
    internal int Width { get; set; }

    /// <summary>The state that answers what the command was asked. Its texts are counted in the header.</summary>
    internal bool IsVerdict { get; set; }

    internal bool IsRight => Kind is ResultKind.Number or ResultKind.Size or ResultKind.Share;
}

/// <summary>Rows inside a result, such as the checks of a readiness report.</summary>
internal sealed class ResultSection {
    internal ResultSection(string title, Func<object, IReadOnlyList<object>> read, string? empty) {
        Title = title;
        Read = read;
        Empty = empty;
    }

    internal string Title { get; }
    internal Func<object, IReadOnlyList<object>> Read { get; }

    /// <summary>What to say when there are no rows. Without it the section is left out.</summary>
    internal string? Empty { get; }
}
