namespace EventViewerX.Rules.Windows;

/// <summary>Windows couldn't apply Group Policy.</summary>
public sealed class GroupPolicyFailed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1006, 1030, 1053, 1054, 1055, 1058, 1079, 1080, 1088, 1096, 1097, 1101, 1110, 1125, 1127, 1129 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-GroupPolicy" };
    /// <inheritdoc />
    public override EventType Type => EventType.GroupPolicyFailed;

    /// <summary>What failed: SignIn, PolicyQuery, UserName, NoDomainController, ComputerName, PolicyFile, PolicyList, OrganizationalUnit, TooManyPolicies, RegistrySettings, ComputerAccount, DirectoryObject, Forest, InternalError or Network.</summary>
    public string FailureKind;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Error text in the language of the computer.</summary>
    public string Error;
    /// <summary>Domain controller that was used.</summary>
    public string DomainController;
    /// <summary>Directory path of the policy.</summary>
    public string Policy;
    /// <summary>File that couldn't be read.</summary>
    public string FilePath;
    /// <summary>Directory object that couldn't be found.</summary>
    public string DirectoryObject;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public GroupPolicyFailed(EventObject source) : base(source, nameof(GroupPolicyFailed)) {
        FailureKind = source.Id switch { 1006 => "SignIn", 1030 => "PolicyQuery", 1053 => "UserName", 1054 => "NoDomainController", 1055 => "ComputerName", 1058 => "PolicyFile", 1079 => "PolicyList", 1080 => "OrganizationalUnit", 1088 => "TooManyPolicies", 1096 => "RegistrySettings", 1097 => "ComputerAccount", 1101 => "DirectoryObject", 1110 => "Forest", 1125 or 1127 => "InternalError", 1129 => "Network", _ => string.Empty };
        ErrorCode = Value("ErrorCode");
        Error = Value("ErrorDescription");
        DomainController = Value("DCName");
        Policy = Value("GPOCNName");
        FilePath = Value("FilePath");
        DirectoryObject = Value("DSObjectName");
    }
}
