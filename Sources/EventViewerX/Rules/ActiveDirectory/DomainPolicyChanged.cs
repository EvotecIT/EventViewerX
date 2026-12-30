namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>The password, lockout or another policy of the domain was changed.</summary>
public sealed class DomainPolicyChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4739 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.DomainPolicyChanged;

    /// <summary>Account that did it.</summary>
    public string Who;
    /// <summary>Domain that was changed.</summary>
    public string Domain;
    /// <summary>Part of the policy, as Windows writes it.</summary>
    public string Policy;
    /// <summary>Minimum password length, when it changed.</summary>
    public string MinPasswordLength;
    /// <summary>Remembered passwords, when it changed.</summary>
    public string PasswordHistoryLength;
    /// <summary>Minimum password age, when it changed.</summary>
    public string MinPasswordAge;
    /// <summary>Maximum password age, when it changed.</summary>
    public string MaxPasswordAge;
    /// <summary>Complexity and storage flags, when they changed.</summary>
    public string PasswordProperties;
    /// <summary>Wrong passwords before a lockout, when it changed.</summary>
    public string LockoutThreshold;
    /// <summary>How long a lockout lasts, when it changed.</summary>
    public string LockoutDuration;
    /// <summary>Time in which wrong passwords are counted, when it changed.</summary>
    public string LockoutObservationWindow;
    /// <summary>Computers that a user may join, when it changed.</summary>
    public string MachineAccountQuota;
    /// <summary>Functional level of the domain, when it changed.</summary>
    public string FunctionalLevel;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public DomainPolicyChanged(EventObject source) : base(source, nameof(DomainPolicyChanged)) {
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        Domain = Value("DomainName");
        Policy = Value("DomainPolicyChanged");
        MinPasswordLength = Text("MinPasswordLength");
        PasswordHistoryLength = Text("PasswordHistoryLength");
        MinPasswordAge = Text("MinPasswordAge");
        MaxPasswordAge = Text("MaxPasswordAge");
        PasswordProperties = Text("PasswordProperties");
        LockoutThreshold = Text("LockoutThreshold");
        LockoutDuration = Text("LockoutDuration");
        LockoutObservationWindow = Text("LockoutObservationWindow");
        MachineAccountQuota = Text("MachineAccountQuota");
        FunctionalLevel = Text("DomainBehaviorVersion");
    }
}
