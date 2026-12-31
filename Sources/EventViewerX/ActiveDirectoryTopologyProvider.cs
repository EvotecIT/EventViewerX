using System.ComponentModel;
using EventViewerX.Native;
using LocatedDomain = EventViewerX.Native.WindowsDirectoryNativeMethods.LocatedDomain;

namespace EventViewerX;

internal sealed class ActiveDirectoryTopologyProvider : IActiveDirectoryTopologyProvider {
    public ActiveDirectoryTopologySnapshot Discover(
        EventTargetDiscoveryRequest request,
        CancellationToken cancellationToken,
        Action<EventTargetDomainResult> domainCompleted,
        Action<EventTargetDiscoveryFailure> failureReported) {

        var domains = new List<EventTargetDomainResult>();
        var failures = new ReportingFailureCollection(cancellationToken, failureReported);
        cancellationToken.ThrowIfCancellationRequested();
        WindowsDirectoryNativeMethods.RunWithCredential(
            request.Credential,
            () => DiscoverScope(request, domains, failures, cancellationToken, domainCompleted));
        cancellationToken.ThrowIfCancellationRequested();
        return new ActiveDirectoryTopologySnapshot(domains, failures);
    }

    private static void DiscoverScope(
        EventTargetDiscoveryRequest request,
        List<EventTargetDomainResult> domains,
        ICollection<EventTargetDiscoveryFailure> failures,
        CancellationToken cancellationToken,
        Action<EventTargetDomainResult> domainCompleted) {

        switch (request.Scope) {
            case EventTargetDiscoveryScope.CurrentDomain:
                DiscoverDomain(null, "CurrentDomain", request, domains, failures, cancellationToken, domainCompleted);
                break;
            case EventTargetDiscoveryScope.Domain:
                DiscoverDomain(request.Name!, request.Name!, request, domains, failures, cancellationToken, domainCompleted);
                break;
            case EventTargetDiscoveryScope.CurrentForest:
                DiscoverForest(null, "CurrentForest", request, domains, failures, cancellationToken, domainCompleted);
                break;
            case EventTargetDiscoveryScope.Forest:
                DiscoverForest(request.Name!, request.Name!, request, domains, failures, cancellationToken, domainCompleted);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(request.Scope));
        }
    }

    private static void DiscoverDomain(
        string? name,
        string scope,
        EventTargetDiscoveryRequest request,
        List<EventTargetDomainResult> domains,
        ICollection<EventTargetDiscoveryFailure> failures,
        CancellationToken cancellationToken,
        Action<EventTargetDomainResult> domainCompleted) {

        LocatedDomain domain;
        try {
            domain = LocateDomain(name, cancellationToken);
        } catch (OperationCanceledException) {
            throw;
        } catch (Exception exception) {
            failures.Add(CreateFailure(scope, "ResolveDomain", exception));
            return;
        }
        DiscoverDomainControllers(domain.Name, domain, domain.ForestName, request, domains, failures, cancellationToken, domainCompleted);
    }

    private static void DiscoverForest(
        string? name,
        string scope,
        EventTargetDiscoveryRequest request,
        List<EventTargetDomainResult> domains,
        ICollection<EventTargetDiscoveryFailure> failures,
        CancellationToken cancellationToken,
        Action<EventTargetDomainResult> domainCompleted) {

        LocatedDomain root;
        try {
            root = LocateForest(name, cancellationToken);
        } catch (OperationCanceledException) {
            throw;
        } catch (Exception exception) {
            failures.Add(CreateFailure(scope, "ResolveForest", exception));
            return;
        }

        var forestNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root.Name };
        DiscoverForestDomains(root, request, domains, failures, cancellationToken, domainCompleted);
        if (!request.IncludeTrustedForests) {
            return;
        }

        List<string> trusts;
        try {
            cancellationToken.ThrowIfCancellationRequested();
            trusts = WindowsDirectoryNativeMethods.GetTrustedForests(root.DomainController);
            cancellationToken.ThrowIfCancellationRequested();
        } catch (OperationCanceledException) {
            throw;
        } catch (Exception exception) {
            failures.Add(CreateFailure(root.Name, "EnumerateForestTrusts", exception));
            return;
        }
        foreach (string targetName in trusts) {
            cancellationToken.ThrowIfCancellationRequested();
            if (forestNames.Contains(targetName)) {
                continue;
            }
            if (TryReportReachedLimit(request, domains, failures, root.Name)) {
                break;
            }
            forestNames.Add(targetName);
            LocatedDomain trustedRoot;
            try {
                trustedRoot = LocateForest(targetName, cancellationToken);
            } catch (OperationCanceledException) {
                throw;
            } catch (Exception exception) {
                failures.Add(CreateFailure(targetName, "ResolveTrustedForest", exception));
                continue;
            }
            forestNames.Add(trustedRoot.Name);
            DiscoverForestDomains(trustedRoot, request, domains, failures, cancellationToken, domainCompleted);
        }
    }

    private static void DiscoverForestDomains(
        LocatedDomain root,
        EventTargetDiscoveryRequest request,
        List<EventTargetDomainResult> domains,
        ICollection<EventTargetDiscoveryFailure> failures,
        CancellationToken cancellationToken,
        Action<EventTargetDomainResult> domainCompleted) {

        List<string> names;
        try {
            cancellationToken.ThrowIfCancellationRequested();
            names = WindowsDirectoryNativeMethods.GetForestDomains(root.DomainController);
            cancellationToken.ThrowIfCancellationRequested();
        } catch (OperationCanceledException) {
            throw;
        } catch (Exception exception) {
            failures.Add(CreateFailure(root.Name, "EnumerateDomains", exception));
            return;
        }

        // The root comes first, so a limit on domains or targets keeps it.
        foreach (string name in names.OrderBy(name => string.Equals(name, root.Name, StringComparison.OrdinalIgnoreCase) ? 0 : 1)) {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryReportReachedLimit(request, domains, failures, root.Name)) {
                break;
            }
            LocatedDomain? located = string.Equals(name, root.Name, StringComparison.OrdinalIgnoreCase)
                ? root
                : null;
            DiscoverDomainControllers(name, located, root.Name, request, domains, failures, cancellationToken, domainCompleted);
        }
    }

    private static void DiscoverDomainControllers(
        string domainName,
        LocatedDomain? located,
        string? forestName,
        EventTargetDiscoveryRequest request,
        List<EventTargetDomainResult> domains,
        ICollection<EventTargetDiscoveryFailure> globalFailures,
        CancellationToken cancellationToken,
        Action<EventTargetDomainResult> domainCompleted) {

        var targets = new List<EventTargetInfo>();
        var failures = new List<EventTargetDiscoveryFailure>();
        int existingTargetCount = CountTargets(domains);
        try {
            located ??= LocateDomain(domainName, cancellationToken);
            foreach (WindowsDirectoryNativeMethods.DomainControllerDetails domainController in
                WindowsDirectoryNativeMethods.GetDomainControllers(located.DomainController, domainName)) {
                cancellationToken.ThrowIfCancellationRequested();
                if (existingTargetCount + targets.Count >= request.MaximumTargetCount) {
                    var failure = new EventTargetDiscoveryFailure(
                        domainName,
                        "MaximumTargetCount",
                        EventTargetDiscoveryFailureKind.LimitReached,
                        $"Discovery stopped after {request.MaximumTargetCount} target(s).");
                    failures.Add(failure);
                    AddLimitFailure(
                        globalFailures,
                        domainName,
                        failure.Stage,
                        failure.Message);
                    break;
                }
                targets.Add(new EventTargetInfo(
                    domainController.Name,
                    EventTargetKind.DomainController,
                    domainName,
                    forestName,
                    domainController.SiteName,
                    domainController.IsGlobalCatalog));
            }
        } catch (OperationCanceledException) {
            throw;
        } catch (Exception exception) {
            failures.Add(CreateFailure(domainName, "EnumerateDomainControllers", exception));
        }
        cancellationToken.ThrowIfCancellationRequested();
        var result = new EventTargetDomainResult(domainName, forestName, targets, failures);
        domains.Add(result);
        domainCompleted(result);
    }

    // Windows remembers the last domain controller for a while, even one that was switched off since then.
    private static LocatedDomain LocateDomain(string? name, CancellationToken cancellationToken) {
        LocatedDomain domain = Locate(name, findAnother: false, isForest: false, cancellationToken);
        try {
            try {
                WindowsDirectoryNativeMethods.Verify(domain.DomainController);
            } catch (Win32Exception exception) when (!IsRefused(exception)) {
                domain = Locate(name, findAnother: true, isForest: false, cancellationToken);
                WindowsDirectoryNativeMethods.Verify(domain.DomainController);
            }
        } catch (Win32Exception exception) when (IsRefused(exception)) {
            // Windows reports a wrong password as "Access is denied" here.
            throw new UnauthorizedAccessException(
                $"Domain controller '{domain.DomainController}' refused the account. Check the user name, the password and its rights. {exception.Message}",
                exception);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return domain;
    }

    private static LocatedDomain LocateForest(string? name, CancellationToken cancellationToken) {
        if (name == null) {
            LocatedDomain computerDomain = Locate(null, findAnother: false, isForest: true, cancellationToken);
            name = computerDomain.ForestName ?? computerDomain.Name;
        }
        LocatedDomain root;
        try {
            root = LocateDomain(name, cancellationToken);
        } catch (DirectoryNameNotFoundException) {
            throw new DirectoryNameNotFoundException(isForest: true, name);
        }
        // A domain that is not the root of its forest is no forest name.
        return root.ForestName == null || string.Equals(root.Name, root.ForestName, StringComparison.OrdinalIgnoreCase)
            ? root
            : throw new DirectoryNameNotFoundException(isForest: true, name);
    }

    private static LocatedDomain Locate(
        string? name,
        bool findAnother,
        bool isForest,
        CancellationToken cancellationToken) {

        cancellationToken.ThrowIfCancellationRequested();
        try {
            LocatedDomain located = WindowsDirectoryNativeMethods.Locate(name, findAnother);
            // Windows can search for a minute, and then nobody waits for the answer any more.
            cancellationToken.ThrowIfCancellationRequested();
            return located;
        } catch (Win32Exception exception) when (
            exception.NativeErrorCode == WindowsDirectoryNativeMethods.ErrorNoSuchDomain) {
            throw new DirectoryNameNotFoundException(isForest, name);
        }
    }

    private static bool IsRefused(Win32Exception exception) =>
        exception.NativeErrorCode is 5 or 1326 or 1327 or 1328 or 1329 or 1330 or 1331 or 1907 or 1909;

    private static int CountTargets(IEnumerable<EventTargetDomainResult> domains) =>
        domains.Sum(static domain => domain.Targets.Count);

    private static bool TryReportReachedLimit(
        EventTargetDiscoveryRequest request,
        IReadOnlyCollection<EventTargetDomainResult> domains,
        ICollection<EventTargetDiscoveryFailure> failures,
        string scope) {

        if (domains.Count >= request.MaximumDomainCount) {
            AddLimitFailure(
                failures,
                scope,
                "MaximumDomainCount",
                $"Discovery stopped after {request.MaximumDomainCount} domain(s).");
            return true;
        }
        if (CountTargets(domains) >= request.MaximumTargetCount) {
            AddLimitFailure(
                failures,
                scope,
                "MaximumTargetCount",
                $"Discovery stopped after {request.MaximumTargetCount} target(s).");
            return true;
        }
        return false;
    }

    private static void AddLimitFailure(
        ICollection<EventTargetDiscoveryFailure> failures,
        string scope,
        string stage,
        string message) {

        if (failures.Any(failure =>
                failure.Kind == EventTargetDiscoveryFailureKind.LimitReached &&
                string.Equals(failure.Stage, stage, StringComparison.OrdinalIgnoreCase))) {
            return;
        }
        failures.Add(new EventTargetDiscoveryFailure(
            scope,
            stage,
            EventTargetDiscoveryFailureKind.LimitReached,
            message));
    }

    internal static EventTargetDiscoveryFailure CreateFailure(
        string scope,
        string stage,
        Exception exception) {

        EventTargetDiscoveryFailureKind kind = exception switch {
            DirectoryNameNotFoundException { Name: null } => EventTargetDiscoveryFailureKind.NotDomainJoined,
            DirectoryNameNotFoundException => EventTargetDiscoveryFailureKind.NotFound,
            UnauthorizedAccessException => EventTargetDiscoveryFailureKind.AccessDenied,
            Win32Exception win32 when win32.NativeErrorCode == 5 => EventTargetDiscoveryFailureKind.AccessDenied,
            _ => EventTargetDiscoveryFailureKind.Error
        };
        return new EventTargetDiscoveryFailure(scope, stage, kind, exception.Message);
    }

    /// <summary>No domain controller answers for a domain or forest name, or for the domain of this computer.</summary>
    internal sealed class DirectoryNameNotFoundException : Exception {
        internal DirectoryNameNotFoundException(bool isForest, string? name)
            : base(name == null
                ? "The local computer is not joined to a domain or the domain cannot be contacted."
                : $"The specified {(isForest ? "forest" : "domain")} does not exist or cannot be contacted. {name}") {

            Name = name;
        }

        /// <summary>Requested name, or null for the domain of this computer.</summary>
        internal string? Name { get; }
    }

    private sealed class ReportingFailureCollection : ICollection<EventTargetDiscoveryFailure>, IReadOnlyList<EventTargetDiscoveryFailure> {
        private readonly List<EventTargetDiscoveryFailure> _items = new();
        private readonly CancellationToken _cancellationToken;
        private readonly Action<EventTargetDiscoveryFailure> _failureReported;

        internal ReportingFailureCollection(
            CancellationToken cancellationToken,
            Action<EventTargetDiscoveryFailure> failureReported) {

            _cancellationToken = cancellationToken;
            _failureReported = failureReported;
        }

        public int Count => _items.Count;
        public bool IsReadOnly => false;
        public EventTargetDiscoveryFailure this[int index] => _items[index];

        public void Add(EventTargetDiscoveryFailure item) {
            _items.Add(item);
            if (!_cancellationToken.IsCancellationRequested) {
                _failureReported(item);
            }
        }

        public void Clear() => _items.Clear();
        public bool Contains(EventTargetDiscoveryFailure item) => _items.Contains(item);
        public void CopyTo(EventTargetDiscoveryFailure[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
        public IEnumerator<EventTargetDiscoveryFailure> GetEnumerator() => _items.GetEnumerator();
        public bool Remove(EventTargetDiscoveryFailure item) => _items.Remove(item);
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
