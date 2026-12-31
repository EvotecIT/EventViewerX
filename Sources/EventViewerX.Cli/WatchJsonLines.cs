using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;

namespace EventViewerX.Cli;

/// <summary>
/// Writes watched events to a file, one JSON object per line. A watch that continues from a saved position adds to the
/// lines of the earlier one.
/// </summary>
internal sealed class WatchJsonLines : IDisposable {
    private readonly object _lock = new();
    private readonly FileStream _file;
    private readonly StreamWriter _writer;
    private ExceptionDispatchInfo? _failure;
    private bool _isDisposed;

    /// <summary>Opens or creates the file and leaves its content as it is until <see cref="Begin"/>.</summary>
    internal WatchJsonLines(string path) {
        string fullPath = Path.GetFullPath(path);
        if (Path.GetDirectoryName(fullPath) is { Length: > 0 } directory) {
            Directory.CreateDirectory(directory);
        }
        _file = new FileStream(fullPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        _writer = new StreamWriter(_file, new UTF8Encoding(false), bufferSize: 65536);
    }

    /// <summary>Starts writing: after the lines that are there when a watch continues, otherwise in an empty file.</summary>
    internal void Begin(bool continues) {
        if (!continues) {
            _file.SetLength(0);
            return;
        }
        long lineStart = FindLastLine();
        _file.Position = lineStart;
        using var tail = new MemoryStream();
        _file.CopyTo(tail);
        if (tail.Length == 0) {
            return;
        }
        // The earlier watch stopped inside its last line. That event comes again, because its position wasn't saved.
        if (IsJson(tail.ToArray())) {
            _file.Write(Encoding.UTF8.GetBytes(Environment.NewLine));
        } else {
            _file.SetLength(lineStart);
            _file.Position = lineStart;
        }
    }

    internal void WriteLine(string json) {
        lock (_lock) {
            Run(() => _writer.WriteLine(json));
        }
    }

    /// <summary>Hands every line to the file. A position may only be saved after this.</summary>
    internal void Flush() {
        lock (_lock) {
            _failure?.Throw();
            if (!_isDisposed) {
                Run(_writer.Flush);
            }
        }
    }

    public void Dispose() {
        lock (_lock) {
            if (_isDisposed) {
                return;
            }
            _isDisposed = true;
            if (_failure == null) {
                Run(_writer.Dispose);
            } else {
                _file.Dispose();
            }
        }
    }

    // A failed write loses buffered lines, so a later one that works must not let the position move past them.
    private void Run(Action write) {
        _failure?.Throw();
        try {
            write();
        } catch (Exception exception) {
            _failure = ExceptionDispatchInfo.Capture(exception);
            throw;
        }
    }

    /// <summary>Finds where the text after the last line end starts.</summary>
    private long FindLastLine() {
        var buffer = new byte[4096];
        for (long end = _file.Length; end > 0;) {
            int length = (int)Math.Min(buffer.Length, end);
            _file.Position = end - length;
            _file.ReadExactly(buffer, 0, length);
            int found = Array.LastIndexOf(buffer, (byte)'\n', length - 1, length);
            if (found >= 0) {
                return end - length + found + 1;
            }
            end -= length;
        }
        return 0;
    }

    private static bool IsJson(byte[] text) {
        try {
            using JsonDocument document = JsonDocument.Parse(text);
            return true;
        } catch (JsonException) {
            return false;
        }
    }
}
