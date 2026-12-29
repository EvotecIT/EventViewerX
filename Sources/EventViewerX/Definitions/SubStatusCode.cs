namespace EventViewerX;

/// <summary>
/// Additional sub-status codes for failed authentication.
/// </summary>
public enum SubStatusCode : uint {
    /// <summary>No sub-status reported.</summary>
    None = 0x0,
    /// <summary>No domain controller was available.</summary>
    StatusNoLogonServers = 0xC000005E,
    /// <summary>The account name does not exist.</summary>
    StatusNoSuchUser = 0xC0000064,
    /// <summary>The account exists but the password was wrong.</summary>
    StatusWrongPassword = 0xC000006A,
    /// <summary>The account name or password was wrong.</summary>
    StatusLogonFailure = 0xC000006D,
    /// <summary>User account restrictions.</summary>
    StatusAccountRestriction = 0xC000006E,
    /// <summary>Invalid logon hours.</summary>
    StatusInvalidLogonHours = 0xC000006F,
    /// <summary>Invalid workstation.</summary>
    StatusInvalidWorkstation = 0xC0000070,
    /// <summary>Password expired.</summary>
    StatusPasswordExpired = 0xC0000071,
    /// <summary>Account disabled.</summary>
    StatusAccountDisabled = 0xC0000072,
    /// <summary>The server is in the wrong state for the request.</summary>
    StatusInvalidServerState = 0xC00000DC,
    /// <summary>The computer's clock differs too much from the domain controller's.</summary>
    StatusTimeDifferenceAtDomainController = 0xC0000133,
    /// <summary>The account does not have the right to sign in this way.</summary>
    StatusLogonTypeNotGranted = 0xC000015B,
    /// <summary>The domain has no account for the computer.</summary>
    StatusNoTrustSamAccount = 0xC000018B,
    /// <summary>The trust with the other domain failed.</summary>
    StatusTrustedDomainFailure = 0xC000018C,
    /// <summary>The Netlogon service is not running.</summary>
    StatusNetlogonNotStarted = 0xC0000192,
    /// <summary>The account has expired.</summary>
    StatusAccountExpired = 0xC0000193,
    /// <summary>The password has to be changed before signing in.</summary>
    StatusPasswordMustChange = 0xC0000224,
    /// <summary>The account is locked out.</summary>
    StatusAccountLockedOut = 0xC0000234,
    /// <summary>The authentication firewall of a trust doesn't let the account sign in to this computer.</summary>
    StatusAuthenticationFirewallFailed = 0xC0000413
}
