namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>
/// The Group Policy links of a domain, organizational unit or site were changed.
/// Windows records the complete list of links before the change and the complete list after it, as two events with the
/// same OpCorrelationID. One event alone doesn't say which link is new or gone. The first link has no event for the list
/// before, and the last one to be removed none for the list after.
/// </summary>
/// <remarks>
/// Below is an example of the underlying XML structure for these events:
/// <code>
/// <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
///   <System>
///     <Provider Name="Microsoft-Windows-Security-Auditing" />
///     <!-- ...existing XML elements... -->
///     <EventID>5136</EventID>
///     <Version>0</Version>
///     <Level>0</Level>
///     <Task>14081</Task>
///     <Opcode>0</Opcode>
///     <Keywords>0x8020000000000000</Keywords>
///     <TimeCreated SystemTime="2024-12-23T18:21:28.8564009Z" />
///     <EventRecordID>164206417</EventRecordID>
///     <Correlation ActivityID="{3297f744-34cb-48ae-9913-24eced7ef9c5}" />
///     <Execution ProcessID="712" ThreadID="5136" />
///     <Channel>Security</Channel>
///     <Computer>AD1.ad.evotec.xyz</Computer>
///     <!-- ...existing XML elements... -->
///   </System>
///   <EventData>
///     <!-- ...existing XML elements... -->
///     <Data Name="OpCorrelationID">{8dd5dab8-8766-4449-80a2-2a34f73376ae}</Data>
///     <Data Name="AppCorrelationID">-</Data>
///     <Data Name="SubjectUserSid">S-1-5-21-853615985-2870445339-3163598659-1105</Data>
///     <Data Name="SubjectUserName">przemyslaw.klys</Data>
///     <Data Name="SubjectDomainName">EVOTEC</Data>
///     <Data Name="SubjectLogonId">0x13936d16</Data>
///     <Data Name="DSName">ad.evotec.xyz</Data>
///     <Data Name="DSType">%%14676</Data>
///     <Data Name="ObjectDN">OU=Tier2_Option4,DC=ad,DC=evotec,DC=xyz</Data>
///     <Data Name="ObjectGUID">{2433070c-472b-49f0-993b-fc4012ca9074}</Data>
///     <Data Name="ObjectClass">organizationalUnit</Data>
///     <Data Name="AttributeLDAPDisplayName">gPLink</Data>
///     <Data Name="AttributeSyntaxOID">2.5.5.12</Data>
///     <Data Name="AttributeValue">[LDAP://cn={E6422062-F0B5-4760-ABCC-4075DA2D4094},cn=policies,cn=system,DC=ad,DC=evotec,DC=xyz;0][LDAP://cn={1D011660-6649-4151-B87E-E24487032776},cn=policies,cn=system,DC=ad,DC=evotec,DC=xyz;0]</Data>
///     <Data Name="OperationType">%%14674</Data>
///     <!-- ...existing XML elements... -->
///   </EventData>
/// </Event>
/// </code>
/// </remarks>
public class ADGroupPolicyLinks : EventRuleBase {
    /// <inheritdoc />
    public override int MatchPriority => 300;

    /// <summary>Computer where the change occurred.</summary>
    public string Computer;
    /// <summary>
    /// Which list the event holds: the links before or after the change. Compare the two events with the same
    /// OpCorrelationID to see which links were added, removed or changed.
    /// </summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>Type of operation.</summary>
    public string OperationType;
    /// <summary>User performing the change.</summary>
    public string Who;
    /// <summary>Event timestamp.</summary>
    public DateTime When;
    /// <summary>Domain affected.</summary>
    public string DomainName;
    /// <summary>Type of object linked to.</summary>
    public string LinkedToType;
    /// <summary>Distinguished name of the linked object.</summary>
    public string LinkedTo;
    /// <summary>Identifier that Windows gives to all events of one change.</summary>
    public string OpCorrelationID;
    // public string AttributeLDAPDisplayName;
    // public string AttributeValue;
    /// <summary>Identifiers of the policies in the list. The event doesn't hold their names.</summary>
    public List<string> GroupPolicyNames { get; set; } = new();
    /// <summary>All links after the change, not only new ones.</summary>
    public List<GroupPolicyLinks> GroupPolicyLink { get; set; } = new();
    /// <summary>All links before the change. A link that is still there afterwards is included too.</summary>
    public List<GroupPolicyLinks> GroupPolicyUnlink { get; set; } = new();

    /// <summary>
    /// Initializes a new instance of the ADGroupPolicyLinks class using a specified event object.
    /// </summary>
    /// <inheritdoc />
    public override List<int> EventIds => new() { 5136 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.ADGroupPolicyLinks;

    /// <summary>Handles gpLink attribute changes on domain/OU/site objects.</summary>
    public override bool CanHandle(EventObject eventObject) {
        // Check if this is a domain DNS, organizational unit, or site object with gpLink attribute
        if (eventObject.TryGetDataValue("ObjectClass", out var objectClass)) {
            bool isValidObjectClass =
                objectClass.Equals("domainDNS", StringComparison.OrdinalIgnoreCase) ||
                objectClass.Equals("organizationalUnit", StringComparison.OrdinalIgnoreCase) ||
                objectClass.Equals("site", StringComparison.OrdinalIgnoreCase);
            bool hasGpLinkAttribute = eventObject.ValueMatches("AttributeLDAPDisplayName", "gpLink");
            return isValidObjectClass && hasGpLinkAttribute;
        }
        return false;
    }
    /// <summary>Initialises a GPO link/unlink wrapper from an event record.</summary>
    public ADGroupPolicyLinks(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;
        TypeName = "ADGroupPolicyLinks";
        Computer = SourceEvent.ComputerName;
        //Action = SourceEvent.MessageSubject;
        LinkedToType = SourceEvent.GetValueFromDataDictionary("ObjectClass");
        OperationType = ConvertFromOperationType(SourceEvent.GetDataValueOrEmpty("OperationType"));
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        When = SourceEvent.TimeCreated;
        DomainName = SourceEvent.GetValueFromDataDictionary("DSName");
        LinkedTo = SourceEvent.GetValueFromDataDictionary("ObjectDN");
        OpCorrelationID = SourceEvent.GetValueFromDataDictionary("OpCorrelationID");
        // AttributeLDAPDisplayName = SourceEvent.GetValueFromDataDictionary("AttributeLDAPDisplayName");
        var attributeValue = SourceEvent.GetValueFromDataDictionary("AttributeValue");
        var gpoLinks = ExtractGpoLinks(attributeValue);
        if (OperationType.IndexOf("Value Added", StringComparison.Ordinal) >= 0) {
            Action = "Group Policy links after the change";
            GroupPolicyLink = gpoLinks;
        } else if (OperationType.IndexOf("Value Deleted", StringComparison.Ordinal) >= 0) {
            Action = "Group Policy links before the change";
            GroupPolicyUnlink = gpoLinks;
        }
        GroupPolicyNames = gpoLinks.Select(static link => link.Guid.Length > 0 ? "{" + link.Guid + "}" : link.DistinguishedName).ToList();
    }

    /// <summary>
    /// Parses the specified LDAP string to extract associated GPO links.
    /// </summary>
    private static List<GroupPolicyLinks> ExtractGpoLinks(string ldapString) {
        var links = new List<GroupPolicyLinks>();
        if (!string.IsNullOrEmpty(ldapString)) {
            // e.g. [LDAP://cn={E6422062-F0B5-4760-ABCC-4075DA2D4094},cn=policies,...;0]
            var pattern = @"\[LDAP://(?<dn>[^;]+);(?<flag>\d+)\]";
            var matches = System.Text.RegularExpressions.Regex.Matches(
                ldapString, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (System.Text.RegularExpressions.Match match in matches) {
                if (match.Success) {
                    int options = int.TryParse(
                        match.Groups["flag"].Value,
                        System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out int parsedOptions)
                        ? parsedOptions
                        : 0;
                    var gpoLink = new GroupPolicyLinks {
                        DistinguishedName = match.Groups["dn"].Value,
                        Options = options,
                        IsEnabled = (options & 0x1) == 0,
                        IsEnforced = (options & 0x2) != 0
                    };
                    // parse out the GUID from the DN
                    var guidPattern = @"cn=\{(?<guid>[0-9A-Fa-f-]+)\}";
                    var guidMatch = System.Text.RegularExpressions.Regex.Match(
                        gpoLink.DistinguishedName, guidPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (guidMatch.Success) {
                        gpoLink.Guid = guidMatch.Groups["guid"].Value;
                    }
                    links.Add(gpoLink);
                }
            }
        }
        return links;
    }
}



