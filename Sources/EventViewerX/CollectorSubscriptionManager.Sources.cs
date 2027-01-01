using System.Security.AccessControl;
using System.Security.Principal;
using System.Xml.Linq;

namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private const int GenericAll = 0x10000000;

    /// <summary>Finds the security identifier of a computer account or a group of computers.</summary>
    /// <param name="name">A computer such as DC01 or dc01.contoso.com, a group such as "Domain Controllers", or a security identifier.</param>
    /// <param name="group">Whether the name is a group.</param>
    internal static string ResolveSourceSid(string name, bool group = false) {
        string text = name.Trim();
        if (text.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)) { return new SecurityIdentifier(text).Value; }
        string account = text;
        if (!group) {
            int dot = text.IndexOf('.');
            account = EventLogTarget.IsLocalMachine(text) ? Environment.MachineName + "$"
                : dot > 0 ? $"{text.Substring(dot + 1)}\\{text.Substring(0, dot)}$"
                : text + "$";
        }
        try {
            return ((SecurityIdentifier)new NTAccount(account).Translate(typeof(SecurityIdentifier))).Value;
        } catch (IdentityNotMappedException exception) {
            throw new ArgumentException(group ? $"There is no group named '{text}'." : $"There is no computer account named '{text}' in the domain.", nameof(name), exception);
        } catch (SystemException exception) {
            throw new ArgumentException(EventStructuredQueryFilterService.LookupProblem(text, exception), nameof(name), exception);
        }
    }

    /// <summary>Plans adding computers to a local subscription, or removing them from it.</summary>
    /// <param name="subscriptionName">The subscription.</param>
    /// <param name="add">Computers to add.</param>
    /// <param name="remove">Computers to remove.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    internal static EventForwardingPlan PlanSourceChange(
        string subscriptionName,
        IEnumerable<string>? add = null,
        IEnumerable<string>? remove = null,
        CancellationToken cancellationToken = default) =>
        PlanSourceChange(subscriptionName, add, remove, static name => GetCollectorSubscriptionSnapshot(name), RunWecUtil, name => add == null ? ResolveListedSid(name) : ResolveSourceSid(name), cancellationToken);

    /// <summary>Finds the account of a computer, also when it was deleted after the computer was set up from here.</summary>
    private static string ResolveListedSid(string name) {
        try {
            return ResolveSourceSid(name);
        } catch (ArgumentException) when (Remembered(name) is not null) {
            return Remembered(name)!.Sid;
        }
    }

    private static EventForwardingComputer? Remembered(string name) =>
        EventForwardingComputer.Read(new EventForwardingSourceHost(null).ReadRecord()).FirstOrDefault(item => EventLogTarget.IsSameHost(item.Name, name));

    internal static EventForwardingPlan PlanSourceChange(
        string subscriptionName,
        IEnumerable<string>? add,
        IEnumerable<string>? remove,
        Func<string, CollectorSubscriptionSnapshot?> snapshotResolver,
        Func<IReadOnlyList<string>, CancellationToken, string> wecUtilRunner,
        Func<string, string> sidResolver,
        CancellationToken cancellationToken) {

        string name = subscriptionName.Trim();
        return EventForwardingPlan.Create(() => {
            // Windows only says that the collector service can't be reached when it isn't running.
            if (snapshotResolver(name) == null) { throw NoSubscription(name); }
            XDocument document = ReadXml(name, wecUtilRunner, cancellationToken);
            bool accounts = IsSourceInitiated(document);
            (string Name, SecurityIdentifier? Sid)[] Resolve(IEnumerable<string>? computers) => (computers ?? Array.Empty<string>())
                .Select(computer => (computer, accounts ? new SecurityIdentifier(sidResolver(computer)) : null)).ToArray();
            (string Name, SecurityIdentifier? Sid)[] removing = Resolve(remove);
            (List<string> added, List<string> removed) = ChangeSources(document, Resolve(add), removing);
            // Some may be gone already, because an earlier attempt could remove only them.
            if (removing.Length > 0 && removed.Count == 0) { throw NotListed(name, removing.Select(static item => item.Name), accounts); }
            var plan = new EventForwardingPlan(name);
            if (added.Count + removed.Count == 0) { return plan; }
            string text = string.Join(" and ", new[] {
                added.Count > 0 ? $"add {string.Join(", ", added)}" : null,
                removed.Count > 0 ? $"remove {string.Join(", ", removed)}" : null
            }.Where(static part => part != null));
            plan.Add(char.ToUpperInvariant(text[0]) + text.Substring(1), token =>
                ApplyCollectorSubscriptionXmlCore(name, document.ToString(SaveOptions.DisableFormatting), snapshotResolver, wecUtilRunner, token));
            return plan;
        });
    }

    private static InvalidOperationException NotListed(string subscription, IEnumerable<string> computers, bool accounts) =>
        new($"{string.Join(", ", computers)} is not listed in '{subscription}'." +
            (accounts ? " If it is allowed through a group, take it out of that group, or stop it with Disable-EVXForwarding." : string.Empty));

    /// <summary>Returns the given computers that a subscription lists, and fails when it lists none of them.</summary>
    /// <param name="subscription">Name of the subscription.</param>
    /// <param name="document">Its definition.</param>
    /// <param name="computers">Computers to look for.</param>
    /// <param name="sids">Receives the account of each listed computer, when the subscription stores accounts.</param>
    internal static IReadOnlyList<string> FindListed(string subscription, XDocument document, IReadOnlyList<string> computers, IDictionary<string, string> sids) {
        bool accounts = IsSourceInitiated(document);
        IReadOnlyList<CollectorSubscriptionSourceAccount> sources = ReadSources(document);
        var listed = new List<string>();
        foreach (string computer in computers) {
            string? sid = accounts ? ResolveListedSid(computer) : null;
            if (!sources.Any(source => sid != null ? source.Sid == sid : EventLogTarget.IsSameHost(source.Name, computer))) { continue; }
            listed.Add(computer);
            if (sid != null) { sids[computer] = sid; }
        }
        return listed.Count > 0 ? listed : throw NotListed(subscription, computers, accounts);
    }

    /// <summary>Adds computers that are missing and removes those that are listed. Returns what was changed.</summary>
    private static (List<string> Added, List<string> Removed) ChangeSources(
        XDocument document, (string Name, SecurityIdentifier? Sid)[] add, (string Name, SecurityIdentifier? Sid)[] remove) {

        var added = new List<string>();
        var removed = new List<string>();
        if (IsSourceInitiated(document)) {
            XElement access = document.Root!.Elements().First(static item => item.Name.LocalName == "AllowedSourceDomainComputers");
            var descriptor = new RawSecurityDescriptor(access.Value);
            descriptor.DiscretionaryAcl ??= new RawAcl(GenericAcl.AclRevision, 1);
            RawAcl acl = descriptor.DiscretionaryAcl;
            foreach ((string computer, SecurityIdentifier? sid) in add) {
                if (IndexOf(acl, sid!) >= 0) { continue; }
                // The entry of the service stays last, as in a new subscription.
                int service = IndexOf(acl, new SecurityIdentifier(WellKnownSidType.NetworkServiceSid, null));
                acl.InsertAce(service < 0 ? acl.Count : service, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, GenericAll, sid!, false, null));
                added.Add(computer);
            }
            foreach ((string computer, SecurityIdentifier? sid) in remove) {
                int index = IndexOf(acl, sid!);
                if (index < 0) { continue; }
                // A subscription made elsewhere can list the same computer more than once.
                for (; index >= 0; index = IndexOf(acl, sid!)) { acl.RemoveAce(index); }
                removed.Add(computer);
            }
            access.Value = descriptor.GetSddlForm(AccessControlSections.All);
        } else {
            XElement sources = document.Root!.Elements().First(static item => item.Name.LocalName == "EventSources");
            XNamespace ns = sources.Name.Namespace;
            foreach ((string computer, _) in add) {
                if (Find(sources, computer) != null) { continue; }
                sources.Add(new XElement(ns + "EventSource", new XAttribute("Enabled", "true"), new XElement(ns + "Address", computer)));
                added.Add(computer);
            }
            foreach ((string computer, _) in remove) {
                XElement[] listed = FindOnly(sources, computer);
                if (listed.Length == 0) { continue; }
                foreach (XElement source in listed) { source.Remove(); }
                removed.Add(computer);
            }
        }
        return (added, removed);
    }

    /// <summary>Returns the transport (HTTP or HTTPS) and the port of a subscription. Port 0 is the usual one.</summary>
    internal static (string Transport, int Port) TransportOf(XDocument definition) {
        string? Value(string name) => definition.Root?.Elements().FirstOrDefault(item => item.Name.LocalName == name)?.Value.Trim();
        return (string.Equals(Value("TransportName"), "HTTPS", StringComparison.OrdinalIgnoreCase) ? "HTTPS" : "HTTP",
            int.TryParse(Value("TransportPort"), out int port) ? port : 0);
    }

    internal static IReadOnlyList<CollectorSubscriptionSourceAccount> ReadSources(XDocument document) {
        if (!IsSourceInitiated(document)) {
            return document.Descendants().Where(static item => item.Name.LocalName == "Address")
                .Select(static item => new CollectorSubscriptionSourceAccount(item.Value.Trim(), null, false)).ToArray();
        }
        string? sddl = document.Root!.Elements().FirstOrDefault(static item => item.Name.LocalName == "AllowedSourceDomainComputers")?.Value;
        RawAcl? acl = string.IsNullOrWhiteSpace(sddl) ? null : new RawSecurityDescriptor(sddl!).DiscretionaryAcl;
        return (acl?.Cast<GenericAce>() ?? Array.Empty<GenericAce>())
            .OfType<CommonAce>()
            .Where(static ace => ace.AceQualifier == AceQualifier.AccessAllowed && !ace.SecurityIdentifier.IsWellKnown(WellKnownSidType.NetworkServiceSid))
            .Select(static ace => Describe(ace.SecurityIdentifier))
            .ToArray();
    }

    /// <summary>Returns the definition of a subscription of this computer, and says so when there is none.</summary>
    internal static XDocument ReadXml(string name, CancellationToken cancellationToken) =>
        ReadXml(Require(name).SubscriptionName, RunWecUtil, cancellationToken);

    private static XDocument ReadXml(string name, Func<IReadOnlyList<string>, CancellationToken, string> wecUtilRunner, CancellationToken cancellationToken) {
        string xml = wecUtilRunner(new[] { "gs", name.Trim(), "/f:xml" }, cancellationToken);
        return XDocument.Parse(xml.Substring(Math.Max(0, xml.IndexOf('<'))));
    }

    private static CollectorSubscriptionSourceAccount Describe(SecurityIdentifier sid) {
        string account;
        try {
            account = sid.Translate(typeof(NTAccount)).Value;
        } catch (Exception exception) when (exception is IdentityNotMappedException or SystemException) {
            return new CollectorSubscriptionSourceAccount(sid.Value, sid.Value, false);
        }
        bool computer = account.EndsWith("$", StringComparison.Ordinal);
        return new CollectorSubscriptionSourceAccount(computer ? account.Substring(account.IndexOf('\\') + 1).TrimEnd('$') : account, sid.Value, !computer);
    }

    internal static bool IsSourceInitiated(XDocument document) => string.Equals(
        document.Root?.Elements().FirstOrDefault(static item => item.Name.LocalName == "SubscriptionType")?.Value.Trim(), "SourceInitiated", StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns the entries of one computer, and fails when a short name fits computers of several domains.</summary>
    private static XElement[] FindOnly(XElement sources, string computer) {
        static string AddressOf(XElement source) => source.Elements().First(static child => child.Name.LocalName == "Address").Value.Trim().TrimEnd('.');
        XElement[] matches = sources.Elements().Where(item => item.Elements().Any(child =>
            child.Name.LocalName == "Address" && EventLogTarget.IsSameHost(child.Value, computer))).ToArray();
        string[] names = matches.Select(AddressOf).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string wanted = computer.Trim().TrimEnd('.');
        if (names.Count(static name => name.IndexOf('.') >= 0) < 2) { return matches; }
        return names.Contains(wanted, StringComparer.OrdinalIgnoreCase)
            ? matches.Where(item => AddressOf(item).Equals(wanted, StringComparison.OrdinalIgnoreCase)).ToArray()
            : throw new ArgumentException($"'{computer}' fits {string.Join(", ", names)}. Use the full name of the computer to remove.");
    }

    private static XElement? Find(XElement sources, string computer) => sources.Elements().FirstOrDefault(item =>
        item.Elements().Any(child => child.Name.LocalName == "Address" && EventLogTarget.IsSameHost(child.Value, computer)));

    private static int IndexOf(RawAcl acl, SecurityIdentifier sid) {
        for (int index = 0; index < acl.Count; index++) {
            if (acl[index] is CommonAce { AceQualifier: AceQualifier.AccessAllowed } ace && ace.SecurityIdentifier == sid) { return index; }
        }
        return -1;
    }
}

/// <summary>A computer or group that may send events to a subscription.</summary>
internal sealed class CollectorSubscriptionSourceAccount {
    internal CollectorSubscriptionSourceAccount(string name, string? sid, bool isGroup) {
        Name = name;
        Sid = sid;
        IsGroup = isGroup;
    }

    /// <summary>Name of the computer or group.</summary>
    public string Name { get; }
    /// <summary>Security identifier, when the subscription stores one.</summary>
    public string? Sid { get; }
    /// <summary>Whether this is a group of computers.</summary>
    public bool IsGroup { get; }
    /// <inheritdoc />
    public override string ToString() => Name;
}
