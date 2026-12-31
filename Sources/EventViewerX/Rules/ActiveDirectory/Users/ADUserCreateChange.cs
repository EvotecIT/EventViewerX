namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>
/// Represents creation or modification of user accounts (events 4720 and 4738).
/// </summary>
public class ADUserCreateChange : EventRuleBase {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4720, 4738 };

    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };

    /// <inheritdoc />
    public override EventType Type => EventType.ADUserCreateChange;

    /// <summary>Accepts matching create/change user events without extra filtering.</summary>
    public override bool CanHandle(EventObject eventObject) {
        return RuleHelpers.IsProvider(eventObject, "Microsoft-Windows-Security-Auditing");
    }
    /// <summary>Machine where the change occurred.</summary>
    public string Computer;
    /// <summary>Description of the action.</summary>
    public string Action;
    /// <summary>User account affected.</summary>
    public string UserAffected;
    /// <summary>SamAccountName of the user.</summary>
    public string SamAccountName;
    /// <summary>Display name of the user.</summary>
    public string DisplayName;
    /// <summary>User principal name.</summary>
    public string UserPrincipalName;
    /// <summary>Home directory path.</summary>
    public string HomeDirectory;
    /// <summary>Home path.</summary>
    public string HomePath;
    /// <summary>Logon script path.</summary>
    public string ScriptPath;
    /// <summary>Profile path.</summary>
    public string ProfilePath;
    /// <summary>Allowed workstations.</summary>
    public string UserWorkstations;
    /// <summary>Password last set timestamp.</summary>
    public string PasswordLastSet;
    /// <summary>Account expiration timestamp.</summary>
    public string AccountExpires;
    /// <summary>Primary group identifier.</summary>
    public string PrimaryGroupId;
    /// <summary>Delegation targets.</summary>
    public string AllowedToDelegateTo;
    /// <summary>Old UAC value.</summary>
    public string OldUacValue;
    /// <summary>New UAC value.</summary>
    public string NewUacValue;
    /// <summary>Windows codes of the options that were turned on or off. The old and new value name the options.</summary>
    public string UserAccountControl;
    /// <summary>User parameters string.</summary>
    public string UserParameters;
    /// <summary>SID history list.</summary>
    public string SidHistory;
    /// <summary>Logon hours settings.</summary>
    public string LogonHours;
    /// <summary>User performing the change.</summary>
    public string Who;
    /// <summary>Time of the change.</summary>
    public DateTime When;

    /// <summary>Initialises a user creation/change wrapper from an event record.</summary>
    public ADUserCreateChange(EventObject eventObject) : base(eventObject) {
        // main object initialization
        SourceEvent = eventObject;
        // dedicated properties initialization
        TypeName = "ADUserCreateChange";
        Computer = SourceEvent.ComputerName;
        Action = SourceEvent.MessageSubject;
        UserAffected = SourceEvent.GetTargetAccountOrEmpty();
        SamAccountName = SourceEvent.GetValueFromDataDictionary("SamAccountName");
        DisplayName = SourceEvent.GetValueFromDataDictionary("DisplayName");
        UserPrincipalName = SourceEvent.GetValueFromDataDictionary("UserPrincipalName");
        HomeDirectory = SourceEvent.GetValueFromDataDictionary("HomeDirectory");
        HomePath = SourceEvent.GetValueFromDataDictionary("HomePath");
        ScriptPath = SourceEvent.GetValueFromDataDictionary("ScriptPath");
        ProfilePath = SourceEvent.GetValueFromDataDictionary("ProfilePath");
        UserWorkstations = SourceEvent.GetValueFromDataDictionary("UserWorkstations");
        PasswordLastSet = SourceEvent.GetValueFromDataDictionary("PasswordLastSet");
        AccountExpires = SourceEvent.GetValueFromDataDictionary("AccountExpires");
        PrimaryGroupId = SourceEvent.GetValueFromDataDictionary("PrimaryGroupId");
        AllowedToDelegateTo = SourceEvent.GetValueFromDataDictionary("AllowedToDelegateTo");
        OldUacValue = SourceEvent.GetValueFromDataDictionary("OldUacValue");
        NewUacValue = SourceEvent.GetValueFromDataDictionary("NewUacValue");
        UserAccountControl = SourceEvent.GetValueFromDataDictionary("UserAccountControl");
        UserParameters = SourceEvent.GetValueFromDataDictionary("UserParameters");
        SidHistory = SourceEvent.GetValueFromDataDictionary("SidHistory");
        LogonHours = SourceEvent.GetValueFromDataDictionary("LogonHours");
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        When = SourceEvent.TimeCreated;

        // let's try to translate them
        DisplayName = TranslateAccountValue(DisplayName);
        HomeDirectory = TranslateAccountValue(HomeDirectory);
        HomePath = TranslateAccountValue(HomePath);
        ScriptPath = TranslateAccountValue(ScriptPath);
        ProfilePath = TranslateAccountValue(ProfilePath);
        UserWorkstations = TranslateAccountValue(UserWorkstations);
        PasswordLastSet = TranslateAccountValue(PasswordLastSet);
        AccountExpires = TranslateAccountValue(AccountExpires);
        AllowedToDelegateTo = TranslateAccountValue(AllowedToDelegateTo);
        UserParameters = TranslateAccountValue(UserParameters);
        SidHistory = TranslateAccountValue(SidHistory);
        LogonHours = TranslateAccountValue(LogonHours);
        OldUacValue = TranslateUacValue(OldUacValue);
        NewUacValue = TranslateUacValue(NewUacValue);
        // These are codes for what was turned on and off, not a value with options.
        UserAccountControl = WithoutPlaceholder(UserAccountControl);
    }
}


