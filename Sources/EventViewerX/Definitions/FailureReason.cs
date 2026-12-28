namespace EventViewerX;

/// <summary>
/// Failure reasons that Windows records for unsuccessful sign-ins, as <c>%%</c> message numbers.
/// </summary>
public enum FailureReason {
    /// <summary>No failure reason provided.</summary>
    None = 0,
    /// <summary>An error occurred during logon.</summary>
    LogonError = 2304,
    /// <summary>The account has expired.</summary>
    AccountExpired = 2305,
    /// <summary>The Netlogon component is not active.</summary>
    NetlogonNotActive = 2306,
    /// <summary>The account is locked out.</summary>
    AccountLockedOut = 2307,
    /// <summary>The account is not granted the requested logon type on this computer.</summary>
    LogonTypeNotGranted = 2308,
    /// <summary>The password has expired.</summary>
    PasswordExpired = 2309,
    /// <summary>The account is disabled.</summary>
    AccountDisabled = 2310,
    /// <summary>The account is not allowed to log on at this time.</summary>
    LogonTimeRestriction = 2311,
    /// <summary>The account is not allowed to log on to this computer.</summary>
    ComputerNotAllowed = 2312,
    /// <summary>Unknown user name or bad password.</summary>
    UnknownUserNameOrBadPassword = 2313,
    /// <summary>The domain SID is inconsistent.</summary>
    DomainSidInconsistent = 2314,
    /// <summary>Smart card logon is required and was not used.</summary>
    SmartcardRequired = 2315
}
