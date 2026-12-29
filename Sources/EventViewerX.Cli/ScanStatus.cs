using System.Globalization;

namespace EventViewerX.Cli;

/// <summary>
/// One line that shows how far a long scan is. It goes to the error stream, so results stay clean, and only when a
/// person can see it.
/// </summary>
internal sealed class ScanStatus : IDisposable {
    private readonly object _gate = new();
    private readonly Timer? _timer;
    private string _task = string.Empty;
    private Func<long>? _count;
    private int _shown;
    private bool _isDone;

    internal ScanStatus() {
        if (!Console.IsErrorRedirected) {
            // A short scan ends before the first line appears.
            _timer = new Timer(_ => Write(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.5));
        }
    }

    /// <summary>Says what happens now.</summary>
    /// <param name="task">Shown before the count.</param>
    /// <param name="count">Returns the number of events so far.</param>
    internal void Set(string task, Func<long> count) {
        lock (_gate) { (_task, _count) = (task, count); }
    }

    /// <summary>Removes the line, so that something else can be written. A scan that goes on shows it again.</summary>
    internal void Clear() {
        lock (_gate) {
            if (_shown == 0) { return; }
            Console.Error.Write("\r" + new string(' ', _shown) + "\r");
            _shown = 0;
        }
    }

    public void Dispose() {
        _timer?.Dispose();
        lock (_gate) {
            _isDone = true;
            Clear();
        }
    }

    private void Write() {
        lock (_gate) {
            if (_isDone || _count == null) { return; }
            string line = $"{_task}: {_count().ToString("N0", CultureInfo.CurrentCulture)} events";
            int width;
            try {
                width = Console.WindowWidth - 1;
            } catch (IOException) {
                width = 79;
            }
            if (line.Length > width) { line = line[..Math.Max(0, width)]; }
            Console.Error.Write("\r" + line.PadRight(Math.Min(_shown, Math.Max(0, width))));
            _shown = line.Length;
        }
    }
}
