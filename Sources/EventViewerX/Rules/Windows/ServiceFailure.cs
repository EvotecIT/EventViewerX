namespace EventViewerX.Rules.Windows;

/// <summary>Service Control Manager reported a start failure, a missing dependency, a refused sign-in, a timeout, an error or an unexpected end of a service.</summary>
public sealed class ServiceFailure : WorkstationHealthEvent {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 7000, 7001, 7002, 7003, 7009, 7011, 7021, 7022, 7023, 7024, 7031, 7032, 7034, 7038, 7041, 7044, 7046 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Service Control Manager" };
    /// <inheritdoc />
    public override EventType Type => EventType.ServiceFailure;

    /// <summary>Service display name supplied by SCM; this need not be the internal service name.</summary>
    public string ServiceName;
    /// <summary>StartFailure, DependencyFailed, DependencyMissing, StartTimeout, StartSlow, StartHung, SignInFailure, NotResponding, TerminationError, RecoveryFailure or UnexpectedTermination.</summary>
    public string FailureKind;
    /// <summary>Service or group that this service needs and that didn't start or isn't installed.</summary>
    public string Dependency;
    /// <summary>Provider error or message-resource token, when present.</summary>
    public string Error;
    /// <summary>Account of the service that couldn't sign in, for events 7038 and 7041.</summary>
    public string ServiceAccount;
    /// <summary>SCM unexpected-termination count, when present.</summary>
    public long? FailureCount;
    /// <summary>Timeout of events 7009 and 7011.</summary>
    public long? TimeoutMilliseconds;
    /// <summary>Delay before the recovery action announced by event 7031.</summary>
    public long? RecoveryDelayMilliseconds;
    /// <summary>Recovery action announced by SCM; this does not prove the action completed.</summary>
    public string RecoveryAction;

    /// <summary>Projects the provider's payload without relying on a localized message.</summary>
    public ServiceFailure(EventObject source) : base(source, nameof(ServiceFailure)) {
        ServiceName = source.Id switch { 7009 or 7011 => Value("param2"), 7032 => Value("param3"), _ => Value("param1") };
        FailureKind = source.Id switch { 7000 or 7021 => "StartFailure", 7001 or 7002 => "DependencyFailed", 7003 => "DependencyMissing", 7009 => "StartTimeout", 7011 or 7046 => "NotResponding", 7044 => "StartSlow", 7022 => "StartHung", 7023 or 7024 => "TerminationError", 7032 => "RecoveryFailure", 7038 or 7041 => "SignInFailure", _ => "UnexpectedTermination" };
        Dependency = source.Id is 7001 or 7002 or 7003 ? Value("param2") : string.Empty;
        Error = source.Id switch { 7000 or 7023 or 7024 => Value("param2"), 7001 or 7038 => Value("param3"), 7032 => Value("param4"), _ => string.Empty };
        ServiceAccount = source.Id is 7038 or 7041 ? Value("param2") : string.Empty;
        FailureCount = source.Id == 7031 || source.Id == 7034 ? Number("param2") : null;
        TimeoutMilliseconds = source.Id is 7009 or 7011 ? Number("param1") : null;
        RecoveryDelayMilliseconds = source.Id == 7031 ? Number("param3") : null;
        RecoveryAction = source.Id switch { 7031 => Value("param5"), 7032 => Value("param2"), _ => string.Empty };
    }
}
