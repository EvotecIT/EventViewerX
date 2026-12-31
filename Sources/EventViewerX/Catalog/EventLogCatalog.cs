using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using EventViewerX.Native;

namespace EventViewerX;

/// <summary>Reusable channel and provider catalog service.</summary>
public static partial class EventLogCatalog {
    /// <summary>Enumerates provider names with wildcard filtering without opening provider metadata.</summary>
    public static IReadOnlyList<string> GetProviderNames(
        EventLogCatalogQuery? query = null,
        IEnumerable<string>? providerPatterns = null,
        CancellationToken cancellationToken = default) {

        cancellationToken.ThrowIfCancellationRequested();
        EventLogCatalogQuery snapshot = SnapshotAndValidate(query);
        Regex[] patterns = CompilePatterns(providerPatterns);
        using var sessionLifetime =
            new RetainedDisposable<EventLogSession>(
                OpenSession(
                    snapshot,
                    cancellationToken));
        EventLogSession session =
            sessionLifetime.Value;
        var providers = new List<string>();
        foreach (string name in EnumerateNamesBounded(
                     () => session.GetProviderNames(),
                     snapshot.ConnectionTimeoutMilliseconds,
                     $"Timed out enumerating event providers after {snapshot.ConnectionTimeoutMilliseconds} ms.",
                     cancellationToken,
                     sessionLifetime.Retain())) {
            cancellationToken.ThrowIfCancellationRequested();
            if (MatchesAny(name, patterns)) {
                providers.Add(name);
            }
        }
        providers.Sort(StringComparer.OrdinalIgnoreCase);
        return providers;
    }

    /// <summary>Enumerates detached provider metadata, preserving failures per provider.</summary>
    public static IEnumerable<EventProviderCatalogResult> GetProviders(
        EventLogCatalogQuery? query = null,
        IEnumerable<string>? providerPatterns = null,
        CancellationToken cancellationToken = default) {

        cancellationToken.ThrowIfCancellationRequested();
        EventLogCatalogQuery snapshot = SnapshotAndValidate(query);
        string[] requested = NormalizePatterns(providerPatterns);
        if (snapshot.ReadDetailsOnDemand) { return ListProviders(snapshot, requested, cancellationToken); }
        return EnumerateProviders(
            snapshot,
            requested,
            metadata => {
                EventProviderDetails details = ReadDetails(metadata, snapshot.IncludeEvents);
                return new EventProviderMetadataSnapshot(metadata.Name, () => details, ReadHelpLink(metadata.Name, snapshot));
            },
            static (name, provider, failure) => new EventProviderCatalogResult(name, provider, failure),
            cancellationToken);
    }

    private static IEnumerable<EventProviderCatalogResult> ListProviders(
        EventLogCatalogQuery query, string[] requested, CancellationToken cancellationToken) {

        IReadOnlyList<string> names = GetProviderNames(query, requested, cancellationToken);
        // Shared by all providers of the list, which may be kept for long after the last read.
        var shared = new IdleDisposable<EventLogSession>(() => OpenSession(query, CancellationToken.None), TimeSpan.FromSeconds(5));
        var reader = new EventProviderDetailReader(names.Count, ParallelReads(query), index => {
            try {
                // Opened before the read starts, because both need a place among the operations that may run at once.
                IdleDisposable<EventLogSession>.Lease session = shared.Acquire();
                return SnapshotProviderBounded(
                    () => {
                        using var metadata = new ProviderMetadata(names[index], session.Value, query.Culture ?? CultureInfo.CurrentUICulture);
                        return ReadDetails(metadata, query.IncludeEvents);
                    },
                    names[index],
                    query.ProviderTimeoutMilliseconds,
                    CancellationToken.None,
                    session);
            } catch (Exception exception) when (exception is not OutOfMemoryException) {
                return new EventProviderDetails { Diagnostics = new[] { exception.Message } };
            }
        });
        for (int position = 0; position < names.Count; position++) {
            cancellationToken.ThrowIfCancellationRequested();
            int index = position;
            yield return new EventProviderCatalogResult(
                names[index],
                new EventProviderMetadataSnapshot(names[index], () => reader.Get(index), ReadHelpLink(names[index], query)),
                null);
        }
    }

    /// <summary>
    /// Windows takes about as long to find the help link as to read everything else about a provider, so it is read
    /// when somebody asks for it.
    /// </summary>
    private static Func<(Uri? Link, string? Failure)> ReadHelpLink(string providerName, EventLogCatalogQuery query) => () => {
        try {
            EventLogSession session = OpenSession(query, CancellationToken.None);
            return SnapshotProviderBounded<(Uri?, string?)>(
                () => {
                    using var metadata = new ProviderMetadata(providerName, session, query.Culture ?? CultureInfo.CurrentUICulture);
                    return (metadata.HelpLink, null);
                },
                providerName,
                query.ConnectionTimeoutMilliseconds,
                CancellationToken.None,
                session);
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            return (null, $"HelpLink: {exception.Message}");
        }
    };

    private static IEnumerable<TResult> EnumerateProviders<TValue, TResult>(
            EventLogCatalogQuery snapshot,
            string[] requested,
            Func<ProviderMetadata, TValue> read,
            Func<string, TValue?, Exception?, TResult> createResult,
            CancellationToken cancellationToken) where TValue : class where TResult : class {

        Regex[] patterns = CompilePatterns(requested);
        using var sessionLifetime =
            new RetainedDisposable<EventLogSession>(
                OpenSession(
                    snapshot,
                    cancellationToken));
        EventLogSession session =
            sessionLifetime.Value;
        string[] ListNames() => EnumerateNamesBounded(
            () => session.GetProviderNames(),
            snapshot.ConnectionTimeoutMilliseconds,
            $"Timed out enumerating event providers after {snapshot.ConnectionTimeoutMilliseconds} ms.",
            cancellationToken,
            sessionLifetime.Retain());
        // Null stands for a provider that was removed after the names were listed.
        TResult? ReadOne(string providerName) {
            cancellationToken.ThrowIfCancellationRequested();
            try {
                return createResult(
                    providerName,
                    SnapshotProviderBounded(
                        () => {
                            using var metadata = new ProviderMetadata(
                                providerName,
                                session,
                                snapshot.Culture ??
                                CultureInfo.CurrentUICulture);
                            return read(metadata);
                        },
                        providerName,
                        snapshot.ProviderTimeoutMilliseconds,
                        cancellationToken,
                        sessionLifetime.Retain()),
                    null);
            } catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested) {
                throw;
            } catch (EventLogNotFoundException exception) {
                // Not an exception filter, which would hide a cancellation during the new listing.
                return WasRemoved(providerName, requested, ListNames)
                    ? null
                    : createResult(providerName, null, exception);
            } catch (Exception exception) {
                return createResult(providerName, null, exception);
            }
        }
        IEnumerable<string> selected = ListNames()
            .Where(name => MatchesAny(name, patterns))
            .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase);
        foreach (TResult? result in SelectInOrder(selected, ParallelReads(snapshot), ReadOne)) {
            // Some are read ahead, so they may be ready although the caller has cancelled.
            cancellationToken.ThrowIfCancellationRequested();
            if (result != null) { yield return result; }
        }
    }

    /// <summary>Reading from another computer is mostly waiting for it.</summary>
    private static int ParallelReads(EventLogCatalogQuery query) =>
        string.IsNullOrWhiteSpace(query.MachineName) ? Math.Min(4, Environment.ProcessorCount) : 8;

    internal static TValue
        SnapshotProviderBounded<TValue>(
            Func<TValue> snapshot,
            string providerName,
            int timeoutMilliseconds,
            CancellationToken cancellationToken,
            IDisposable? operationLease = null) {

        if (snapshot == null) {
            operationLease?.Dispose();
            throw new ArgumentNullException(
                nameof(snapshot));
        }
        if (cancellationToken.IsCancellationRequested) {
            operationLease?.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return EventLogNativeOperation.Execute(
            snapshot,
            timeoutMilliseconds,
            $"Timed out reading metadata for event provider '{providerName}' after {timeoutMilliseconds} ms.",
            cancellationToken,
            operationLease:
                operationLease);
    }

    /// <summary>Resolves the channels linked by matching providers.</summary>
    public static IReadOnlyList<string> ResolveProviderChannels(
        EventLogCatalogQuery? query,
        IEnumerable<string> providerPatterns,
        CancellationToken cancellationToken = default) {

        cancellationToken.ThrowIfCancellationRequested();
        var channels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string[] links in EnumerateProviders(
                     SnapshotAndValidate(query),
                     NormalizePatterns(providerPatterns),
                     static metadata => metadata.LogLinks.Select(static link => link.LogName ?? string.Empty).ToArray(),
                     static (_, links, _) => links ?? Array.Empty<string>(),
                     cancellationToken)) {
            channels.UnionWith(links.Where(static name => !string.IsNullOrWhiteSpace(name)));
        }
        return channels
            .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Enumerates channel names with wildcard filtering.</summary>
    public static IReadOnlyList<string> GetChannelNames(
        EventLogCatalogQuery? query = null,
        IEnumerable<string>? channelPatterns = null,
        bool includeAnalyticDebug = true,
        CancellationToken cancellationToken = default) {

        cancellationToken.ThrowIfCancellationRequested();
        EventLogCatalogQuery snapshot = SnapshotAndValidate(query);
        string[] normalizedPatterns =
            NormalizePatterns(channelPatterns);
        Regex[] patterns = CompilePatterns(normalizedPatterns);
        var explicitNames = new HashSet<string>(
            normalizedPatterns.Where(static pattern =>
                !ContainsWildcard(pattern)),
            StringComparer.OrdinalIgnoreCase);
        using var sessionLifetime =
            new RetainedDisposable<EventLogSession>(
                OpenSession(
                    snapshot,
                    cancellationToken));
        EventLogSession session =
            sessionLifetime.Value;
        string[] logNames = EnumerateNamesBounded(
            () => session.GetLogNames(),
            snapshot.ConnectionTimeoutMilliseconds,
            $"Timed out enumerating event logs after {snapshot.ConnectionTimeoutMilliseconds} ms.",
            cancellationToken,
            sessionLifetime.Retain());
        bool IsWanted(string name) =>
            explicitNames.Contains(name) ||
            !IsAnalyticOrDebug(
                session,
                name,
                snapshot.ConnectionTimeoutMilliseconds,
                cancellationToken,
                sessionLifetime.Retain());
        IEnumerable<string> matching = logNames.Where(name => MatchesAny(name, patterns));
        List<string> channels = includeAnalyticDebug
            ? matching.ToList()
            : SelectInOrder(matching, ParallelReads(snapshot), name => IsWanted(name) ? name : null)
                .OfType<string>()
                .ToList();
        channels.Sort(StringComparer.OrdinalIgnoreCase);
        return channels;
    }

    /// <summary>
    /// Leaves out the analytic and debug logs among exact names. A log whose type can't be read stays.
    /// </summary>
    internal static IReadOnlyList<string> WithoutAnalyticAndDebug(
        EventLogCatalogQuery query,
        IEnumerable<string> logNames,
        CancellationToken cancellationToken = default) {

        EventLogCatalogQuery snapshot = SnapshotAndValidate(query);
        string[] names = logNames.ToArray();
        EventLogSession session;
        try {
            session = OpenSession(snapshot, cancellationToken);
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            return names;
        }
        using var sessionLifetime = new RetainedDisposable<EventLogSession>(session);
        // A computer that stopped answering isn't asked, and waited for, once per log.
        int timedOut = 0;
        return SelectInOrder(names, ParallelReads(snapshot), name => IsLeftOut(name) ? null : name)
            .OfType<string>()
            .ToArray();

        bool IsLeftOut(string name) {
            if (Volatile.Read(ref timedOut) != 0) {
                return false;
            }
            try {
                return IsAnalyticOrDebug(session, name, snapshot.ConnectionTimeoutMilliseconds, cancellationToken, sessionLifetime.Retain());
            } catch (TimeoutException) {
                Volatile.Write(ref timedOut, 1);
                return false;
            }
        }
    }

    /// <summary>
    /// Adds the exact names that match no log, so that the query reports them instead of leaving them out unnoticed.
    /// </summary>
    internal static string[] WithMissingNames(IReadOnlyList<string> channels, IEnumerable<string> requested) => channels
        .Concat(requested.Where(static name => !string.IsNullOrWhiteSpace(name) && !ContainsWildcard(name)).Select(static name => name.Trim()))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    /// <summary>Replaces the patterns among log and provider names with the names they match on one computer.</summary>
    internal static (string[] Logs, string[]? Providers) ResolveNames(
        IEnumerable<string> logs,
        IEnumerable<string>? providers,
        string? machineName,
        NetworkCredential? credential,
        EventLogAuthentication authentication,
        CancellationToken cancellationToken) {

        string[] logNames = logs.ToArray();
        string[]? providerNames = providers?.ToArray();
        bool isLocal = EventLogTarget.IsLocalMachine(machineName);
        var query = new EventLogCatalogQuery {
            MachineName = isLocal ? null : machineName,
            Credential = isLocal ? null : credential,
            Authentication = authentication
        };
        if (logNames.Any(ContainsWildcard)) {
            IReadOnlyList<string> found = GetChannelNames(query, logNames, includeAnalyticDebug: false, cancellationToken);
            if (found.Count == 0) {
                throw new ArgumentException($"No event log matches '{string.Join("', '", logNames)}'.");
            }
            logNames = WithMissingNames(found, logNames);
        }
        if (providerNames?.Any(ContainsWildcard) == true) {
            IReadOnlyList<string> found = GetProviderNames(query, providerNames, cancellationToken);
            if (found.Count == 0) {
                throw new ArgumentException($"No event provider matches '{string.Join("', '", providerNames)}'.");
            }
            providerNames = found.ToArray();
        }
        return (logNames, providerNames);
    }

    private static bool IsAnalyticOrDebug(EventLogConfiguration configuration) {
        try {
            return configuration.LogType is EventLogType.Analytical or EventLogType.Debug;
        } catch (EventLogException) {
            return false;
        }
    }

    private static bool IsAnalyticOrDebug(
        EventLogSession session,
        string logName,
        int timeoutMilliseconds,
        CancellationToken cancellationToken,
        IDisposable? operationLease = null) {

        if (cancellationToken.IsCancellationRequested) {
            operationLease?.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        try {
            bool result = EventLogNativeOperation.Execute(
                () => {
                    using var configuration =
                        new EventLogConfiguration(
                            logName,
                            session);
                    return IsAnalyticOrDebug(configuration);
                },
                timeoutMilliseconds,
                $"Timed out reading the type of event log '{logName}' after {timeoutMilliseconds} ms.",
                cancellationToken,
                operationLease:
                    operationLease);
            return result;
        } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            throw;
        } catch (EventLogException) {
            return false;
        }
    }

    internal static string[] EnumerateNamesBounded(
        Func<IEnumerable<string>> enumerate,
        int timeoutMilliseconds,
        string timeoutMessage,
        CancellationToken cancellationToken,
        IDisposable? operationLease = null) {

        if (enumerate == null) {
            operationLease?.Dispose();
            throw new ArgumentNullException(
                nameof(enumerate));
        }
        if (cancellationToken.IsCancellationRequested) {
            operationLease?.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        string[] names =
            EventLogNativeOperation.Execute(
                () => enumerate().ToArray(),
                timeoutMilliseconds,
                timeoutMessage,
                cancellationToken,
                operationLease:
                    operationLease);
        return names;
    }

    private static EventProviderDetails ReadDetails(ProviderMetadata metadata, bool includeEvents) {

        var diagnostics = new List<string>();
        string displayName = Read(
            () => metadata.DisplayName,
            string.Empty,
            diagnostics,
            nameof(metadata.DisplayName));
        string messageFilePath = Read(
            () => metadata.MessageFilePath,
            string.Empty,
            diagnostics,
            nameof(metadata.MessageFilePath));
        string resourceFilePath = Read(
            () => metadata.ResourceFilePath,
            string.Empty,
            diagnostics,
            nameof(metadata.ResourceFilePath));
        string parameterFilePath = Read(
            () => metadata.ParameterFilePath,
            string.Empty,
            diagnostics,
            nameof(metadata.ParameterFilePath));
        EventProviderLogLink[] logLinks = Read(
            () => metadata.LogLinks.Select(link =>
                new EventProviderLogLink(
                    link.LogName ?? string.Empty,
                    SafeString(() => link.DisplayName),
                    link.IsImported)).ToArray(),
            Array.Empty<EventProviderLogLink>(),
            diagnostics,
            nameof(metadata.LogLinks));
        EventProviderValue[] levels = Read(
            () => metadata.Levels.Select(level =>
                new EventProviderValue(
                    level.Name ?? string.Empty,
                    SafeString(() => level.DisplayName),
                    level.Value)).ToArray(),
            Array.Empty<EventProviderValue>(),
            diagnostics,
            nameof(metadata.Levels));
        EventProviderValue[] tasks = Read(
            () => metadata.Tasks.Select(task =>
                new EventProviderValue(
                    task.Name ?? string.Empty,
                    SafeString(() => task.DisplayName),
                    task.Value,
                    task.EventGuid)).ToArray(),
            Array.Empty<EventProviderValue>(),
            diagnostics,
            nameof(metadata.Tasks));
        EventProviderValue[] opcodes = Read(
            () => metadata.Opcodes.Select(opcode =>
                new EventProviderValue(
                    opcode.Name ?? string.Empty,
                    SafeString(() => opcode.DisplayName),
                    opcode.Value)).ToArray(),
            Array.Empty<EventProviderValue>(),
            diagnostics,
            nameof(metadata.Opcodes));
        EventProviderValue[] keywords = Read(
            () => metadata.Keywords.Select(keyword =>
                new EventProviderValue(
                    keyword.Name ?? string.Empty,
                    SafeString(() => keyword.DisplayName),
                    keyword.Value)).ToArray(),
            Array.Empty<EventProviderValue>(),
            diagnostics,
            nameof(metadata.Keywords));
        EventProviderEventMetadataSnapshot[] events = includeEvents
            ? Read(
                () => metadata.Events.Select(eventMetadata =>
                    new EventProviderEventMetadataSnapshot(
                        eventMetadata.Id,
                        eventMetadata.Version,
                        eventMetadata.LogLink?.LogName ?? string.Empty,
                        null,
                        eventMetadata.Level?.Value,
                        eventMetadata.Opcode?.Value,
                        eventMetadata.Task?.Value,
                        eventMetadata.Keywords?
                            .Select(static keyword => keyword.Value)
                            .ToArray() ?? Array.Empty<long>(),
                        eventMetadata.Template ?? string.Empty,
                        SafeString(() => eventMetadata.Description)))
                    .ToArray(),
                Array.Empty<EventProviderEventMetadataSnapshot>(),
                diagnostics,
                nameof(metadata.Events))
            : Array.Empty<EventProviderEventMetadataSnapshot>();

        return new EventProviderDetails {
            Id = metadata.Id,
            DisplayName = displayName,
            MessageFilePath = messageFilePath,
            ResourceFilePath = resourceFilePath,
            ParameterFilePath = parameterFilePath,
            LogLinks = logLinks,
            Levels = levels,
            Tasks = tasks,
            Opcodes = opcodes,
            Keywords = keywords,
            Events = events,
            Diagnostics = diagnostics
        };
    }

    private static EventLogSession OpenSession(
        EventLogCatalogQuery query,
        CancellationToken cancellationToken) {

        return EventLogSessionManager.OpenRequiredSession(
            query.MachineName,
            "Catalog",
            logName: null,
            query.ConnectionTimeoutMilliseconds,
            query.Credential,
            query.Authentication,
            cancellationToken);
    }

    internal static EventLogCatalogQuery SnapshotAndValidate(
        EventLogCatalogQuery? query) {

        query ??= new EventLogCatalogQuery();
        if (!Enum.IsDefined(
                typeof(EventLogAuthentication),
                query.Authentication)) {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                "The catalog authentication value is not supported.");
        }
        if (query.ConnectionTimeoutMilliseconds <= 0) {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                "Catalog connection timeout must be greater than zero.");
        }
        if (query.EventReadTimeoutMilliseconds <= 0) {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                "The time limit for reading one provider must be greater than zero.");
        }
        string machineName = query.MachineName?.Trim() ?? string.Empty;
        if (EventLogTarget.IsLocalMachine(machineName) &&
            query.Credential != null) {
            throw new ArgumentException(
                "Credentials can only be used with a remote catalog query.",
                nameof(query));
        }
        if (!EventLogTarget.IsLocalMachine(machineName) &&
            query.Credential == null &&
            query.Authentication !=
            EventLogAuthentication.Default) {
            throw new ArgumentException(
                "An explicit catalog authentication package requires a credential because the managed Windows catalog API cannot enforce an authentication package with its current-identity overload.",
                nameof(query));
        }
        return new EventLogCatalogQuery {
            MachineName = string.IsNullOrWhiteSpace(machineName)
                ? null
                : machineName,
            Credential =
                EventLogCredentialIdentity.Copy(
                    query.Credential),
            Authentication = query.Authentication,
            ConnectionTimeoutMilliseconds =
                query.ConnectionTimeoutMilliseconds,
            EventReadTimeoutMilliseconds =
                query.EventReadTimeoutMilliseconds,
            Culture = query.Culture == null
                ? null
                : CultureInfo.GetCultureInfo(
                    query.Culture.Name),
            IncludeEvents = query.IncludeEvents,
            ReadDetailsOnDemand = query.ReadDetailsOnDemand
        };
    }

    private static Regex[] CompilePatterns(
        IEnumerable<string>? patterns) {

        string[] normalized =
            NormalizePatterns(patterns);
        return normalized
            .Select(static pattern =>
                new Regex(
                    "^" + Regex.Escape(pattern)
                        .Replace("\\*", ".*")
                        .Replace("\\?", ".") + "$",
                    RegexOptions.IgnoreCase |
                    RegexOptions.CultureInvariant))
            .ToArray();
    }

    private static string[] NormalizePatterns(
        IEnumerable<string>? patterns) {

        string[] normalized = patterns?
            .Select(static pattern => pattern?.Trim() ?? string.Empty)
            .Where(static pattern => pattern.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? Array.Empty<string>();
        if (normalized.Length == 0) {
            normalized = new[] { "*" };
        }
        return normalized;
    }

    /// <summary>
    /// Tells whether a listed log or provider that could not be found is gone. Windows also answers "not found" for
    /// registered items with missing files, so only a new listing can tell. An item requested by name is never treated
    /// as removed, so the caller sees its error.
    /// </summary>
    internal static bool WasRemoved(
        string name,
        IEnumerable<string>? requested,
        Func<IEnumerable<string>> listNames) {

        if (requested?.Any(item => string.Equals(item?.Trim(), name, StringComparison.OrdinalIgnoreCase)) == true) {
            return false;
        }
        try {
            return !listNames().Contains(name, StringComparer.OrdinalIgnoreCase);
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            return false;
        }
    }

    private static bool ContainsWildcard(
        string value) {

        return value.IndexOf('*') >= 0 ||
               value.IndexOf('?') >= 0;
    }

    private static bool MatchesAny(
        string value,
        IEnumerable<Regex> patterns) {

        foreach (Regex pattern in patterns) {
            if (pattern.IsMatch(value)) {
                return true;
            }
        }
        return false;
    }

    private static T Read<T>(
        Func<T> read,
        T fallback,
        ICollection<string> diagnostics,
        string propertyName) {

        try {
            return read();
        } catch (Exception exception) {
            diagnostics.Add(
                $"{propertyName}: {exception.GetType().Name}: {exception.Message}");
            return fallback;
        }
    }

    private static string SafeString(Func<string?> read) {
        try {
            return read() ?? string.Empty;
        } catch {
            return string.Empty;
        }
    }
}
