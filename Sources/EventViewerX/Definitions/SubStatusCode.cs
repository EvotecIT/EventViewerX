namespace EventViewerX;

/// <summary>
/// Additional sub-status codes for failed authentication.
/// </summary>
public enum SubStatusCode : uint {
    /// <summary>No sub-status reported.</summary>
    None = 0x0,
    /// <summary>The account name does not exist.</summary>
    StatusNoSuchUser = 0xC0000064,
    /// <summary>The account exists but the password was wrong.</summary>
    StatusWrongPassword = 0xC000006A,
    /// <summary>Invalid logon hours.</summary>
    StatusInvalidLogonHours = 0xC000006F,
    /// <summary>Invalid workstation.</summary>
    StatusInvalidWorkstation = 0xC0000070,
    /// <summary>Password expired.</summary>
    StatusPasswordExpired = 0xC0000071,
    /// <summary>Account disabled.</summary>
    StatusAccountDisabled = 0xC0000072,
    /// <summary>The computer's clock differs too much from the domain controller's.</summary>
    StatusTimeDifferenceAtDomainController = 0xC0000133,
    /// <summary>The account does not have the right to sign in this way.</summary>
    StatusLogonTypeNotGranted = 0xC000015B,
    /// <summary>The account has expired.</summary>
    StatusAccountExpired = 0xC0000193,
    /// <summary>The password has to be changed before signing in.</summary>
    StatusPasswordMustChange = 0xC0000224,
    /// <summary>The account is locked out.</summary>
    StatusAccountLockedOut = 0xC0000234
}
