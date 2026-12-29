namespace EventViewerX.Presentation;

/// <summary>Texts for the tables of redirected output. They need no console library.</summary>
public static class EventResultText {
    /// <summary>Writes a time in the local zone, the same way for every culture.</summary>
    /// <param name="value">Time to write.</param>
    /// <returns>The text.</returns>
    public static string Time(DateTime value) => EventViewText.Time(value);

    /// <summary>
    /// Shortens the SID of a domain account to its start and end, such as S-1-5-21-…8659-512. A narrow column would otherwise cut
    /// off the end, which is the only part that tells the accounts of a domain apart. Names stay as they are.
    /// </summary>
    /// <param name="account">Name or SID of an account.</param>
    /// <returns>The text.</returns>
    public static string? Account(string? account) {
        const string domain = "S-1-5-21-";
        if (account == null || !account.StartsWith(domain, StringComparison.OrdinalIgnoreCase)) { return account; }
        int end = account.LastIndexOf('-');
        return end < domain.Length + 8 ? account : domain + "…" + account.Substring(end - 4);
    }

    /// <summary>Reads one column or section of a result as text.</summary>
    /// <param name="item">Result of a command.</param>
    /// <param name="heading">Heading of the column or title of the section.</param>
    /// <returns>The text, or nothing when the result has no such value.</returns>
    public static string Get(object? item, string heading) {
        if (item == null || ResultViews.Find(item.GetType()) is not ResultView view) { return string.Empty; }
        ResultColumn? column = view.Columns.FirstOrDefault(column => column.Heading == heading);
        if (column != null) { return ResultText.Plain(ResultText.Of(column, item)); }
        ResultSection? section = view.Sections.FirstOrDefault(section => section.Title == heading);
        if (section != null) { return ResultText.Plain(ResultText.Of(section, item)); }
        return heading == view.NotesTitle && view.Notes != null
            ? ResultText.Plain(string.Join("\n", view.Notes(item).Select(static note => EventViewText.OneLine(note)).Where(static note => note.Length > 0))) : string.Empty;
    }
}
