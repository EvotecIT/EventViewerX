namespace EventViewerX.Rules.Kerberos;

/// <summary>
/// A failed request for a Kerberos ticket: 4768 and 4769 with an error, and 4771.
/// Current versions of Windows don't write 4772 and 4773.
/// </summary>
public class KerberosTicketFailure : EventRuleBase
{
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4768, 4769, 4771, 4772, 4773 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.KerberosTicketFailure;

    /// <summary>Windows writes 4768 and 4769 for every request. Only the ones with an error belong here.</summary>
    public override bool CanHandle(EventObject eventObject)
    {
        return RuleHelpers.IsProvider(eventObject, "Microsoft-Windows-Security-Auditing") &&
            (!NeedsStatus(eventObject.Id) || RuleHelpers.ParseCode(eventObject.GetDataValueOrEmpty(KnownEventField.Status)) > 0);
    }

    /// <summary>Whether only the status tells that an event of this number is a failure.</summary>
    internal static bool NeedsStatus(int eventId) => eventId is 4768 or 4769;

    /// <summary>Leaves out requests for a service. They fail for everyday reasons, such as an expired ticket, and never because of a password.</summary>
    internal static EventPredicate IsNotServiceTicket() =>
        EventPredicate.Not(EventPredicate.Compare(nameof(FailedStep), EventPredicateOperator.Equal, "ServiceTicket"));

    /// <summary>Domain controller processing the ticket.</summary>
    public string Computer;
    /// <summary>Action reported in the event (e.g., failure reason).</summary>
    public string Action;
    /// <summary>What failed: SignInTicket, PreAuthentication or ServiceTicket.</summary>
    public string FailedStep;
    /// <summary>Account associated with the failed ticket request.</summary>
    public string AccountName;
    /// <summary>Status or failure code returned by the KDC.</summary>
    public string FailureCode;
    /// <summary>Name of the failure code with the raw value retained.</summary>
    public string StatusText;
    /// <summary>Service that the ticket was for.</summary>
    public string ServiceName;
    /// <summary>Source IP address.</summary>
    public string IpAddress;
    /// <summary>Source port.</summary>
    public string IpPort;
    /// <summary>Encryption type requested/used. Windows often has none to record for a failure.</summary>
    public TicketEncryptionType? EncryptionType;
    /// <summary>True when a weak encryption algorithm was involved.</summary>
    public bool WeakEncryptionAlgorithm;
    /// <summary>Time the event was created.</summary>
    public DateTime When;

    /// <summary>Initialises a Kerberos ticket failure wrapper from an event record.</summary>
    public KerberosTicketFailure(EventObject eventObject) : base(eventObject)
    {
        SourceEvent = eventObject;
        TypeName = "KerberosTicketFailure";
        Computer = SourceEvent.ComputerName;
        Action = SourceEvent.MessageSubject;
        FailedStep = eventObject.Id switch { 4771 => "PreAuthentication", 4769 or 4773 => "ServiceTicket", _ => "SignInTicket" };
        // A service ticket names the account with its realm: alex@CONTOSO.COM.
        string accountName = SourceEvent.GetDataValueOrEmpty(KnownEventField.TargetUserName);
        AccountName = accountName.IndexOf('@') >= 0 ? accountName : SourceEvent.GetTargetAccountOrEmpty();
        ServiceName = SourceEvent.GetDataValueOrEmpty("ServiceName");
        // 4772 and 4773 call it FailureCode, the others Status.
        FailureCode = SourceEvent.TryGetDataValue("FailureCode", out string failureCode)
            ? failureCode
            : SourceEvent.GetDataValueOrEmpty(KnownEventField.Status);
        StatusText = EventsHelper.DescribeStatus(EventsHelper.GetStatusCode(FailureCode), FailureCode);
        IpAddress = RuleHelpers.NormalizeIp(SourceEvent.GetDataValueOrEmpty(KnownEventField.IpAddress));
        IpPort = SourceEvent.GetDataValueOrEmpty(KnownEventField.IpPort);
        EncryptionType = EventsHelper.GetTicketEncryptionType(SourceEvent.GetDataValueOrEmpty(KnownEventField.TicketEncryptionType));
        When = SourceEvent.TimeCreated;

        WeakEncryptionAlgorithm = EventsHelper.IsWeakKerberosEncryption(EncryptionType);
    }
}



