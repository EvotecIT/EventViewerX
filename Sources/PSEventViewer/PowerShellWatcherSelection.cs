namespace PSEventViewer;

/// <summary>Finds watchers by name, by pattern, or by the name of a group.</summary>
internal static class PowerShellWatcherSelection {
    /// <summary>Start-EVXWatcher -Type with several logs starts one watcher per log, named "name:log:number".</summary>
    internal static IReadOnlyCollection<WatcherInfo> Find(string name) {
        string trimmed = name.Trim();
        IReadOnlyCollection<WatcherInfo> watchers = WatcherManager.GetWatchers();
        WatcherInfo[] named = watchers.Where(watcher =>
            string.Equals(watcher.Name, trimmed, StringComparison.OrdinalIgnoreCase) || IsPartOf(watcher.Name, trimmed)).ToArray();
        // A name can contain wildcard characters itself.
        if (named.Length > 0 || !WildcardPattern.ContainsWildcardCharacters(trimmed)) { return named; }
        var pattern = new WildcardPattern(trimmed, WildcardOptions.IgnoreCase);
        return watchers.Where(watcher => pattern.IsMatch(watcher.Name)).ToArray();
    }

    private static bool IsPartOf(string? watcher, string group) {
        if (watcher == null || !watcher.StartsWith(group + ":", StringComparison.OrdinalIgnoreCase)) { return false; }
        int number = watcher.LastIndexOf(':');
        if (number <= group.Length || number == watcher.Length - 1 || !watcher.Skip(number + 1).All(char.IsDigit)) { return false; }
        // One more colon belongs to a longer group name, such as "audit:other" beside "audit".
        return watcher.IndexOf(':', group.Length + 1) == number;
    }
}
