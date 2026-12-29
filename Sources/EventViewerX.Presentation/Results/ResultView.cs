using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace EventViewerX.Presentation;

/// <summary>Describes how results of one type are shown: the console view and the table for redirected output both follow it.</summary>
internal abstract class ResultView {
    private protected ResultView(Type type, string singular, string plural) {
        Type = type;
        Singular = singular;
        Plural = plural;
    }

    internal Type Type { get; }

    /// <summary>Title of one result, such as "Event log".</summary>
    internal string Singular { get; }
    internal string Plural { get; }
    internal List<ResultColumn> Columns { get; } = new();
    internal List<ResultSection> Sections { get; } = new();

    /// <summary>Text lines that explain a problem.</summary>
    internal Func<object, IEnumerable<string?>>? Notes { get; private protected set; }
    internal string NotesTitle { get; private protected set; } = "Problems";

    /// <summary>What went wrong, counted, for the header of one result.</summary>
    internal Func<object, IEnumerable<ResultProblem>>? Problems { get; private protected set; }

    /// <summary>A list shows only what needs attention and counts the rest.</summary>
    internal bool IsProblemsOnly { get; private protected set; }

    /// <summary>The result is a verdict with details, so redirected output uses a list instead of a table.</summary>
    internal bool IsList { get; private protected set; }

    /// <summary>Several results are a table at the prompt, but a list in redirected output.</summary>
    internal bool IsListWhenRedirected { get; private protected set; }

    /// <summary>Redirected output comes in rows of a fixed width, because waiting for all results to measure them takes too long.</summary>
    internal bool IsLong { get; private protected set; }

    internal ResultColumn? VerdictColumn => Columns.FirstOrDefault(static column => column.IsVerdict);
}

/// <summary>Adds the columns in the order of their importance.</summary>
internal sealed class ResultView<T> : ResultView {
    internal ResultView(string singular, string? plural = null) : base(typeof(T), singular, plural ?? singular + "s") { }

    /// <summary>The answer of the command: ready or not, valid or not. Its texts are counted above the list.</summary>
    internal ResultView<T> Verdict(string heading, Func<T, ResultState> read) {
        State(heading, read);
        Columns[Columns.Count - 1].IsVerdict = true;
        return this;
    }

    /// <summary>A colored word, such as a severity.</summary>
    internal ResultView<T> State(string heading, Func<T, ResultState> read) => Add(heading, ResultKind.State, value => read(value), null);

    internal ResultView<T> Text(string heading, Func<T, object?> read, bool wide = false, int width = 0, [CallerArgumentExpression(nameof(read))] string? source = null) {
        Add(heading, ResultKind.Text, read, source);
        Columns[Columns.Count - 1].IsWide = wide;
        Columns[Columns.Count - 1].Width = width;
        return this;
    }

    internal ResultView<T> Number(string heading, Func<T, object?> read, [CallerArgumentExpression(nameof(read))] string? source = null) => Add(heading, ResultKind.Number, read, source);

    internal ResultView<T> Size(string heading, Func<T, long?> read) => Add(heading, ResultKind.Size, value => read(value), null);

    /// <summary>A part of a whole between 0 and 1, drawn as a bar.</summary>
    internal ResultView<T> Share(string heading, Func<T, double?> read) => Add(heading, ResultKind.Share, value => read(value), null);

    /// <summary>A time in any zone. The view shows local time, so the heading must not say UTC.</summary>
    internal ResultView<T> Time(string heading, Func<T, object?> read) => Add(heading, ResultKind.Time, read, null);

    internal ResultView<T> Computer(Func<T, string?> read, [CallerArgumentExpression(nameof(read))] string? source = null) => Add("Computer", ResultKind.Computer, value => read(value), source);

    internal ResultView<T> Detail(string heading, Func<T, object?> read, ResultKind kind = ResultKind.Text) {
        Add(heading, kind, read, null);
        Columns[Columns.Count - 1].IsDetail = true;
        return this;
    }

    internal ResultView<T> Section<TRow>(string title, Func<T, IEnumerable<TRow>> read, string? empty = null) where TRow : notnull {
        Sections.Add(new ResultSection(title, value => read((T)value).Cast<object>().ToArray(), empty));
        return this;
    }

    internal ResultView<T> Because(Func<T, IEnumerable<string?>> read, string title = "Problems") {
        Notes = value => read((T)value);
        NotesTitle = title;
        return this;
    }

    internal ResultView<T> Counting(Func<T, IEnumerable<ResultProblem>> read) {
        Problems = value => read((T)value);
        return this;
    }

    internal ResultView<T> ProblemsOnly() {
        IsProblemsOnly = true;
        return this;
    }

    /// <summary>Redirected output shows one value per line. For results whose texts need more than the 80 columns of a table.</summary>
    internal ResultView<T> ListedWhenRedirected() {
        IsListWhenRedirected = true;
        return this;
    }

    internal ResultView<T> Long() {
        IsLong = true;
        return this;
    }

    internal ResultView<T> AsList() {
        IsList = true;
        return this;
    }

    private ResultView<T> Add(string heading, ResultKind kind, Func<T, object?> read, string? source) {
        // "static item => item.LogName" reads one property as it is. Its name can then be used in the next command.
        Match property = Regex.Match(source ?? string.Empty, @"^(?:static )?(\w+) => \1\.(\w+)$", RegexOptions.CultureInvariant);
        Columns.Add(new ResultColumn(heading, kind, value => read((T)value), property.Success ? property.Groups[2].Value : null));
        return this;
    }
}
