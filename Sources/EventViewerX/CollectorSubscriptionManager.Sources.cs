using System.Security.AccessControl;
using System.Security.Principal;
using System.Xml.Linq;

namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private const int GenericAll = 0x10000000;

    /// <summary>Finds the security identifier of a computer account or a group of computers.</summary>
    /// <param name="name">A computer such as DC01 or dc01.contoso.com, a group such as "Domain Controllers", or a security identifier.</param>
    /// <param name="group">Whether the name is a group.</param>
    public static string ResolveSourceSid(string name, bool group = false) {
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
        }
    }

    /// <summary>Lists the computers and groups that may send events to a local subscription.</summary>
    public static IReadOnlyList<CollectorSubscriptionSourceAccount> GetSources(string subscriptionName, CancellationToken cancellationToken = default) =>
        ReadSources(ReadXml(subscriptionName, RunWecUtil, cancellationToken));

    /// <summary>Plans adding computers to a local subscription, or removing them from it.</summary>
    public static EventForwardingPlan PlanSourceChange(
        string subscriptionName,
        IEnumerable<string>? add = null,
        IEnumerable<string>? remove = null,
        CancellationToken cancellationToken = default) =>
        PlanSourceChange(subscriptionName, add, remove, static name => GetCollectorSubscriptionSnapshot(name), RunWecUtil, static name => ResolveSourceSid(name), cancellationToken);

    internal static EventForwardingPlan PlanSourceChange(
        string subscriptionName,
        IEnumerable<string>? add,
        IEnumerable<string>? remove,
        Func<string, CollectorSubscriptionSnapshot?> snapshotResolver,
        Func<IReadOnlyList<string>, CancellationToken, string> wecUtilRunner,
        Func<string, string> sidResolver,
        CancellationToken cancellationToken) {

        string name = subscriptionName.Trim();
        XDocument document = ReadXml(name, wecUtilRunner, cancellationToken);
        var plan = new EventForwardingPlan(name);
        var added = new List<string>();
        var removed = new List<string>();
        if (IsSourceInitiated(document)) {
            XElement access = document.Root!.Elements().First(static item => item.Name.LocalName == "AllowedSourceDomainComputers");
            var descriptor = new RawSecurityDescriptor(access.Value);
            descriptor.DiscretionaryAcl ??= new RawAcl(GenericAcl.AclRevision, 1);
            RawAcl acl = descriptor.DiscretionaryAcl;
            foreach (string computer in add ?? Array.Empty<string>()) {
                var sid = new SecurityIdentifier(sidResolver(computer));
                if (IndexOf(acl, sid) >= 0) { continue; }
                // The entry of the service stays last, as in a new subscription.
                int service = IndexOf(acl, new SecurityIdentifier(WellKnownSidType.NetworkServiceSid, null));
                acl.InsertAce(service < 0 ? acl.Count : service, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, GenericAll, sid, false, null));
                added.Add(computer);
            }
            foreach (string computer in remove ?? Array.Empty<string>()) {
                int index = IndexOf(acl, new SecurityIdentifier(sidResolver(computer)));
                if (index < 0) {
                    throw new InvalidOperationException($"{computer} is not listed in '{name}'. If it is allowed through a group, take it out of that group, or stop it with Disable-EVXForwarding.");
                }
                acl.RemoveAce(index);
                removed.Add(computer);
            }
            access.Value = descriptor.GetSddlForm(AccessControlSections.All);
        } else {
            XElement sources = document.Root!.Elements().First(static item => item.Name.LocalName == "EventSources");
            XNamespace ns = sources.Name.Namespace;
            foreach (string computer in add ?? Array.Empty<string>()) {
                if (Find(sources, computer) != null) { continue; }
                sources.Add(new XElement(ns + "EventSource", new XAttribute("Enabled", "true"), new XElement(ns + "Address", computer)));
                added.Add(computer);
            }
            foreach (string computer in remove ?? Array.Empty<string>()) {
                (Find(sources, computer) ?? throw new InvalidOperationException($"{computer} is not listed in '{name}'.")).Remove();
                removed.Add(computer);
            }
        }
        if (added.Count + removed.Count == 0) { return plan; }
        string xml = document.ToString(SaveOptions.DisableFormatting);
        string text = string.Join(" and ", new[] {
            added.Count > 0 ? $"add {string.Join(", ", added)}" : null,
            removed.Count > 0 ? $"remove {string.Join(", ", removed)}" : null
        }.Where(static part => part != null));
        plan.Add(char.ToUpperInvariant(text[0]) + text.Substring(1), token => ApplyCollectorSubscriptionXmlCore(name, xml, snapshotResolver, wecUtilRunner, token));
        return plan;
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

    internal static XDocument ReadXml(string name, Func<IReadOnlyList<string>, CancellationToken, string> wecUtilRunner, CancellationToken cancellationToken) {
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

    private static bool IsSourceInitiated(XDocument document) => string.Equals(
        document.Root?.Elements().FirstOrDefault(static item => item.Name.LocalName == "SubscriptionType")?.Value.Trim(), "SourceInitiated", StringComparison.OrdinalIgnoreCase);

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
public sealed class CollectorSubscriptionSourceAccount {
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
