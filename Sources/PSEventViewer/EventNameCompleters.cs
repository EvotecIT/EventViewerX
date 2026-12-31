using System.Collections;
using System.Management.Automation.Language;

namespace PSEventViewer;

/// <summary>Offers names for the Tab key. Names that contain the typed text match too.</summary>
internal abstract class NameCompleter : IArgumentCompleter {
    /// <inheritdoc />
    public IEnumerable<CompletionResult> CompleteArgument(string commandName, string parameterName, string wordToComplete, CommandAst commandAst, IDictionary fakeBoundParameters) {
        string typed = (wordToComplete ?? string.Empty).Trim('\'', '"');
        string[] names;
        try {
            names = GetNames().Where(name => name.IndexOf(typed, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(name => name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(static name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            // Without names the Tab key does nothing. An error text in the middle of typing would help nobody.
            yield break;
        }
        foreach (string name in names) {
            string text = name.All(static character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.' or '/')
                ? name
                : $"'{name.Replace("'", "''")}'";
            yield return new CompletionResult(text, name, CompletionResultType.ParameterValue, name);
        }
    }

    protected abstract IEnumerable<string> GetNames();
}

/// <summary>Logs of this computer.</summary>
internal sealed class LogNameCompleter : NameCompleter {
    protected override IEnumerable<string> GetNames() => EventLogCatalog.GetChannelNames(new EventLogCatalogQuery(), new[] { "*" });
}

/// <summary>Providers of this computer.</summary>
internal sealed class ProviderNameCompleter : NameCompleter {
    protected override IEnumerable<string> GetNames() => EventLogCatalog.GetProviderNames(new EventLogCatalogQuery(), new[] { "*" });
}

/// <summary>Watchers that run in this process.</summary>
internal sealed class WatcherNameCompleter : NameCompleter {
    protected override IEnumerable<string> GetNames() => WatcherManager.GetWatchers()
        .Select(static watcher => watcher.Name).Where(static name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase)!;
}

/// <summary>Scheduled reports of this computer.</summary>
internal sealed class ReportNameCompleter : NameCompleter {
    protected override IEnumerable<string> GetNames() => new ScheduledReportManager().GetNames();
}
