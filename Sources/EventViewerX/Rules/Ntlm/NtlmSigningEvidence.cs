namespace EventViewerX.Rules.Ntlm;

/// <summary>Signing readiness evidence in a single NTLM endpoint event.</summary>
public enum NtlmSigningEvidence {
    /// <summary>Required event data is absent or unrecognized.</summary>
    Unknown,
    /// <summary>SIGN and KEY_EXCH were negotiated and a session key was reported present.</summary>
    Signed,
    /// <summary>The negotiated bitmask lacks both SIGN and ALWAYS_SIGN.</summary>
    SignMissing,
    /// <summary>SIGN was negotiated, but KEY_EXCH or the session key is missing.</summary>
    Incomplete,
    /// <summary>The receiving host reported SEC_E_UNSUPPORTED_FUNCTION, which can indicate signing enforcement.</summary>
    UnsupportedFunction,
    /// <summary>The receiving host reported another authentication failure.</summary>
    AuthenticationFailed,
    /// <summary>The client event identifies a null session, which is exempt from signing enforcement.</summary>
    Anonymous,
    /// <summary>ALWAYS_SIGN was negotiated without SIGN: the session carries a placeholder signature and no integrity.</summary>
    SignPlaceholder
}
