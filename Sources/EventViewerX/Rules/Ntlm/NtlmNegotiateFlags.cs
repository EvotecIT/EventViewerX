namespace EventViewerX.Rules.Ntlm;

/// <summary>NTLM negotiate flags from MS-NLMP 2.2.2.5, as Windows reports them in the NegotiatedFlags field.</summary>
[Flags]
public enum NtlmNegotiateFlags : uint {
    /// <summary>No flags.</summary>
    None = 0,
    /// <summary>NTLMSSP_NEGOTIATE_UNICODE.</summary>
    Unicode = 0x00000001,
    /// <summary>NTLM_NEGOTIATE_OEM.</summary>
    Oem = 0x00000002,
    /// <summary>NTLMSSP_REQUEST_TARGET.</summary>
    RequestTarget = 0x00000004,
    /// <summary>NTLMSSP_NEGOTIATE_SIGN: messages carry a signature, which is what gives the session integrity.</summary>
    Sign = 0x00000010,
    /// <summary>NTLMSSP_NEGOTIATE_SEAL.</summary>
    Seal = 0x00000020,
    /// <summary>NTLMSSP_NEGOTIATE_DATAGRAM.</summary>
    Datagram = 0x00000040,
    /// <summary>NTLMSSP_NEGOTIATE_LM_KEY.</summary>
    LmKey = 0x00000080,
    /// <summary>NTLMSSP_NEGOTIATE_NTLM.</summary>
    Ntlm = 0x00000200,
    /// <summary>NTLMSSP_NEGOTIATE_ANONYMOUS.</summary>
    Anonymous = 0x00000800,
    /// <summary>NTLMSSP_NEGOTIATE_OEM_DOMAIN_SUPPLIED.</summary>
    OemDomainSupplied = 0x00001000,
    /// <summary>NTLMSSP_NEGOTIATE_OEM_WORKSTATION_SUPPLIED.</summary>
    OemWorkstationSupplied = 0x00002000,
    /// <summary>NTLMSSP_NEGOTIATE_ALWAYS_SIGN: a placeholder signature; without <see cref="Sign"/> it gives no integrity.</summary>
    AlwaysSign = 0x00008000,
    /// <summary>NTLMSSP_TARGET_TYPE_DOMAIN.</summary>
    TargetTypeDomain = 0x00010000,
    /// <summary>NTLMSSP_TARGET_TYPE_SERVER.</summary>
    TargetTypeServer = 0x00020000,
    /// <summary>NTLMSSP_NEGOTIATE_EXTENDED_SESSIONSECURITY.</summary>
    ExtendedSessionSecurity = 0x00080000,
    /// <summary>NTLMSSP_NEGOTIATE_IDENTIFY.</summary>
    Identify = 0x00100000,
    /// <summary>NTLMSSP_REQUEST_NON_NT_SESSION_KEY.</summary>
    RequestNonNtSessionKey = 0x00400000,
    /// <summary>NTLMSSP_NEGOTIATE_TARGET_INFO.</summary>
    TargetInfo = 0x00800000,
    /// <summary>NTLMSSP_NEGOTIATE_VERSION.</summary>
    Version = 0x02000000,
    /// <summary>NTLMSSP_NEGOTIATE_128.</summary>
    Bits128 = 0x20000000,
    /// <summary>NTLMSSP_NEGOTIATE_KEY_EXCH: the session key is exchanged, which signing needs.</summary>
    KeyExchange = 0x40000000,
    /// <summary>NTLMSSP_NEGOTIATE_56.</summary>
    Bits56 = 0x80000000
}
