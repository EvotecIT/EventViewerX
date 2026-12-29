using System.ComponentModel;
using EventViewerX.Presentation;

namespace PSEventViewer;

/// <summary>Values that PSEventViewer.Format.ps1xml shows in redirected output, such as local times and sizes with units.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ResultText {
    /// <summary>Reads one value of a command result as text.</summary>
    /// <param name="result">Result of a command.</param>
    /// <param name="heading">Heading of the value.</param>
    /// <returns>The text.</returns>
    public static string Get(object result, string heading) =>
        EventResultText.Get(result is PSObject wrapped ? wrapped.BaseObject : result, heading);

    /// <summary>Writes a time in the local zone, and the same way for every culture and its calendar.</summary>
    /// <param name="value">Time of an event.</param>
    /// <returns>The text.</returns>
    public static string Time(DateTime value) => EventResultText.Time(value);
}
