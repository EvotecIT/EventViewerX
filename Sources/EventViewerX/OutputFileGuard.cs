namespace EventViewerX;

/// <summary>
/// Keeps a command from writing over a file that it reads or over another of its outputs. Add every path, then call
/// <see cref="Validate"/> before anything is read or written.
/// </summary>
internal sealed class OutputFileGuard {
    private readonly List<(string Option, string Path)> _inputs = new();
    private readonly List<(string Option, string Path)> _stores = new();
    private readonly List<(string Option, string Path)> _outputs = new();

    /// <summary>Adds files that the command only reads. Wildcards and folders stand for the event logs they contain.</summary>
    internal OutputFileGuard Input(string option, params string?[]? paths) {
        foreach (string path in Present(paths)) {
            string value = path.Trim().Trim('"', '\'');
            if (File.Exists(value) || !(FileSystemPathIdentity.ContainsWildcard(value) || Directory.Exists(value))) {
                _inputs.Add((option, value));
                continue;
            }
            try {
                _inputs.AddRange(EventQueryPlanner.ExpandFilePaths(new[] { value }).Select(file => (option, file)));
            } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                // The command reports an input that it cannot list.
            }
        }
        return this;
    }

    /// <summary>Adds a file that is updated in place. The same store may be both read and written.</summary>
    internal OutputFileGuard Store(string option, string? path) {
        _stores.AddRange(Present(path).Select(value => (option, value)));
        return this;
    }

    /// <summary>Adds a file that the command creates or replaces.</summary>
    internal OutputFileGuard Output(string option, string? path) {
        _outputs.AddRange(Present(path).Select(value => (option, value)));
        return this;
    }

    /// <summary>Adds a CSV report, which may come with a metadata file.</summary>
    internal OutputFileGuard CsvOutput(string option, string? path) {
        Output(option, path);
        return Present(path).Any(static value => value.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            ? Output(option + " (metadata file)", path + ".metadata.json")
            : this;
    }

    /// <summary>Fails with both option names when a file would be overwritten.</summary>
    internal void Validate() {
        if (_outputs.Count == 0 && _stores.Count == 0) {
            return;
        }
        var used = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string option, string path) in _inputs) {
            used[FileSystemPathIdentity.GetPhysicalIdentity(path)] = option;
        }
        var stores = new List<KeyValuePair<string, string>>();
        foreach ((string option, string path) in _stores) {
            string identity = FileSystemPathIdentity.GetPhysicalIdentity(path);
            Refuse(used, identity, option, path);
            stores.Add(new KeyValuePair<string, string>(identity, option));
        }
        foreach (KeyValuePair<string, string> store in stores) {
            used[store.Key] = store.Value;
        }
        foreach ((string option, string path) in _outputs) {
            string identity = FileSystemPathIdentity.GetPhysicalIdentity(path);
            Refuse(used, identity, option, path);
            used[identity] = option;
        }
    }

    private static void Refuse(Dictionary<string, string> used, string identity, string option, string path) {
        if (used.TryGetValue(identity, out string? other)) {
            throw new ArgumentException(
                $"{option} cannot write to '{path}' because {other} uses the same file. Choose another path. Nothing was changed.");
        }
    }

    private static IEnumerable<string> Present(params string?[]? paths) =>
        (paths ?? Array.Empty<string?>()).Where(static path => !string.IsNullOrWhiteSpace(path)).Select(static path => path!);
}
