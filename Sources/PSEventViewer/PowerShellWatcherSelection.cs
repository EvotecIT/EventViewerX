namespace PSEventViewer;

/// <summary>Finds watchers by name, by pattern, or by the name of a group.</summary>
internal static class PowerShellWatcherSelection {
    /// <summary>Start-EVXWatcher -Type with several logs starts one watcher per log, named "name:log:number".</summary>
    internal static IReadOnlyCollection<WatcherInfo> Find(string name) {
        string trimmed = name.Trim();
        var pattern = new WildcardPattern(trimmed, WildcardOptions.IgnoreCase);
        return WatcherManager.GetWatchers().Where(watcher =>
            string.Equals(watcher.Name, trimmed, StringComparison.OrdinalIgnoreCase) || pattern.IsMatch(watcher.Name) || IsPartOf(watcher.Name, trimmed)).ToArray();
    }

    private static bool IsPartOf(string? watcher, string group) {
        if (watcher == null || !watcher.StartsWith(group + ":", StringComparison.OrdinalIgnoreCase)) { return false; }
        int number = watcher.LastIndexOf(':');
        return number > group.Length && number < watcher.Length - 1 && watcher.Skip(number + 1).All(char.IsDigit);
    }
}
