namespace EventViewerX;

/// <summary>
/// Combined set of NTSTATUS values (logon failures) and Kerberos KDC error/status codes used by security events.
/// </summary>
public enum StatusCode : uint
{
    /// <summary>Request succeeded / no error.</summary>
    None = 0x00000000,

    // Kerberos KDC status codes (RFC 4120 / MS-KILE)
    /// <summary>Client entry has expired in the KDC database.</summary>
    KdcErrNameExp = 0x00000001,
    /// <summary>Service entry has expired in the KDC database.</summary>
    KdcErrServiceExp = 0x00000002,
    /// <summary>Kerberos protocol version in the request is unsupported.</summary>
    KdcErrBadPvno = 0x00000003,
    /// <summary>Client key was encrypted with an outdated master key.</summary>
    KdcErrCOldMastKvno = 0x00000004,
    /// <summary>Service key was encrypted with an outdated master key.</summary>
    KdcErrSOldMastKvno = 0x00000005,
    /// <summary>Client principal not found in the realm.</summary>
    KdcErrCPrincipalUnknown = 0x00000006,
    /// <summary>Service principal not found in the realm.</summary>
    KdcErrSPrincipalUnknown = 0x00000007,
    /// <summary>Principal name maps to multiple directory entries.</summary>
    KdcErrPrincipalNotUnique = 0x00000008,
    /// <summary>Account has no usable key material configured.</summary>
    KdcErrNullKey = 0x00000009,
    /// <summary>Ticket cannot be issued with a postdated start time.</summary>
    KdcErrCannotPostdate = 0x0000000A,
    /// <summary>Requested ticket would never become valid.</summary>
    KdcErrNeverValid = 0x0000000B,
    /// <summary>KDC policy prevented issuing the ticket.</summary>
    KdcErrPolicy = 0x0000000C,
    /// <summary>Request contained an unsupported or invalid KDC option.</summary>
    KdcErrBadOption = 0x0000000D,
    /// <summary>Requested encryption type is not supported.</summary>
    KdcErrEtypeNotSupp = 0x0000000E,
    /// <summary>Requested checksum type is not supported.</summary>
    KdcErrSumtypeNotSupp = 0x0000000F,
    /// <summary>Requested pre-authentication data type is not supported.</summary>
    KdcErrPadataTypeNotSupp = 0x00000010,
    /// <summary>Transited encoding type is not supported.</summary>
    KdcErrTrtypeNotSupp = 0x00000011,
    /// <summary>Client credentials have been revoked.</summary>
    KdcErrClientRevoked = 0x00000012,
    /// <summary>Service credentials have been revoked.</summary>
    KdcErrServiceRevoked = 0x00000013,
    /// <summary>Ticket-granting ticket (TGT) has been revoked.</summary>
    KdcErrTgtRevoked = 0x00000014,
    /// <summary>Client account is not yet valid.</summary>
    KdcErrClientNotYet = 0x00000015,
    /// <summary>Service account is not yet valid.</summary>
    KdcErrServiceNotYet = 0x00000016,
    /// <summary>Account key has expired.</summary>
    KdcErrKeyExpired = 0x00000017,
    /// <summary>Pre-authentication failed (bad password or data).</summary>
    KdcErrPreauthFailed = 0x00000018,
    /// <summary>Pre-authentication is required before a ticket can be issued.</summary>
    KdcErrPreauthRequired = 0x00000019,
    /// <summary>Requested server principal could not be matched for referral.</summary>
    KdcErrServerNOMatch = 0x0000001A,
    /// <summary>The service accepts only user-to-user authentication.</summary>
    KdcErrMustUseUser2User = 0x0000001B,
    /// <summary>The path of realms in the ticket is not accepted.</summary>
    KdcErrPathNotAccepted = 0x0000001C,
    /// <summary>The service is not available.</summary>
    KdcErrSvcUnavailable = 0x0000001D,
    /// <summary>The integrity check of a decrypted field failed, often because of a wrong service key.</summary>
    KrbApErrBadIntegrity = 0x0000001F,
    /// <summary>The ticket has expired.</summary>
    KrbApErrTktExpired = 0x00000020,
    /// <summary>The clocks are too far apart.</summary>
    KrbApErrSkew = 0x00000025,

    // Version 5.0.0 gave these names to codes that mean something else. A name with the same number as another could
    // still be the one that gets printed, so they have numbers that Windows never writes.
    /// <summary>Not a Kerberos status.</summary>
    [Obsolete("Code 0x1B is KdcErrMustUseUser2User.")]
    KdcErrSKeyExpired = 0xFFFFFF1B,
    /// <summary>Not a Kerberos status.</summary>
    [Obsolete("Code 0x1C is KdcErrPathNotAccepted. An expired ticket is KrbApErrTktExpired.")]
    KdcErrAuthExp = 0xFFFFFF1C,
    /// <summary>Not a Kerberos status.</summary>
    [Obsolete("Code 0x1D is KdcErrSvcUnavailable. A failed integrity check is KrbApErrBadIntegrity.")]
    KdcErrPreauthBadIntegrity = 0xFFFFFF1D,
    /// <summary>Not a Kerberos status.</summary>
    [Obsolete("Code 0x1F is KrbApErrBadIntegrity.")]
    KdcErrAdditionalTickets = 0xFFFFFF1F,
    /// <summary>Not a status that Windows has.</summary>
    [Obsolete("Code 0xC000005E is StatusNoLogonServers. A computer without an account is StatusNoTrustSamAccount.")]
    StatusNoTrust = 0xFFFFFF5E,

    // NTSTATUS codes for logon failures
    /// <summary>No domain controller was available.</summary>
    StatusNoLogonServers = 0xC000005E,
    /// <summary>The account name does not exist.</summary>
    StatusNoSuchUser = 0xC0000064,
    /// <summary>The account exists but the password was wrong.</summary>
    StatusWrongPassword = 0xC000006A,
    /// <summary>Unknown username or bad password.</summary>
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
    /// <summary>Account locked out.</summary>
    StatusAccountLockedOut = 0xC0000234,
    /// <summary>Account expired.</summary>
    StatusAccountExpired = 0xC0000193,
    /// <summary>Logon type not granted.</summary>
    StatusLogonTypeNotGranted = 0xC000015B,
    /// <summary>The domain has no account for the computer.</summary>
    StatusNoTrustSamAccount = 0xC000018B,
    /// <summary>The server is in the wrong state for the request.</summary>
    StatusInvalidServerState = 0xC00000DC,
    /// <summary>The computer's clock differs too much from the domain controller's.</summary>
    StatusTimeDifferenceAtDomainController = 0xC0000133,
    /// <summary>The trust with the other domain failed.</summary>
    StatusTrustedDomainFailure = 0xC000018C,
    /// <summary>The Netlogon service is not running.</summary>
    StatusNetlogonNotStarted = 0xC0000192,
    /// <summary>The password has to be changed before signing in.</summary>
    StatusPasswordMustChange = 0xC0000224,
    /// <summary>The authentication firewall of a trust doesn't let the account sign in to this computer.</summary>
    StatusAuthenticationFirewallFailed = 0xC0000413
}
