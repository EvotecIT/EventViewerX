namespace EventViewerX.Sigma;

public sealed partial class SigmaLogSourceProfile {
    private const string Version2 = "Windows 10 or Windows Server 2016";

    /// <summary>
    /// Gets the built-in profile that runs process creation rules on Security event 4688, without Sysmon.
    /// It accepts only rules whose fields event 4688 holds. Selecting it asserts that the process creation audit
    /// policy is on; <see cref="RequiredEventTypes"/> lets a readiness check verify that.
    /// </summary>
    public static SigmaLogSourceProfile WindowsSecurity { get; } = new(
        "windows-security",
        "1.0.0",
        new[] {
            new SigmaLogSourceMapping(
                "process_creation",
                new[] { "Security" },
                new[] { "Microsoft-Windows-Security-Auditing" },
                new[] { 4688 },
                CreateProcessCreationFields(),
                CreateUnavailableProcessCreationFields())
        },
        new[] { EventType.ProcessCreation });

    private static SigmaFieldMapping[] CreateProcessCreationFields() {
        const string commandLine =
            "Windows 8.1 or Windows Server 2012 R2 with 'Include command line in process creation events' enabled";
        return new[] {
            new SigmaFieldMapping("Image", "NewProcessName"),
            new SigmaFieldMapping("CommandLine", "CommandLine", requirement: commandLine),
            new SigmaFieldMapping("ParentImage", "ParentProcessName", requirement: Version2),
            new SigmaFieldMapping("IntegrityLevel", "MandatoryLabel", SigmaFieldValueFormat.IntegrityLevel, Version2),
            new SigmaFieldMapping("ProcessId", "NewProcessId", SigmaFieldValueFormat.ProcessId),
            // Event 4688 field names, for rules written directly against the event.
            new SigmaFieldMapping("NewProcessName", "NewProcessName"),
            new SigmaFieldMapping("NewProcessId", "NewProcessId", SigmaFieldValueFormat.ProcessId),
            new SigmaFieldMapping("ParentProcessName", "ParentProcessName", requirement: Version2),
            new SigmaFieldMapping("MandatoryLabel", "MandatoryLabel", SigmaFieldValueFormat.IntegrityLevel, Version2),
            new SigmaFieldMapping("TokenElevationType", "TokenElevationType"),
            new SigmaFieldMapping("SubjectUserSid", "SubjectUserSid"),
            new SigmaFieldMapping("SubjectUserName", "SubjectUserName"),
            new SigmaFieldMapping("SubjectDomainName", "SubjectDomainName"),
            new SigmaFieldMapping("SubjectLogonId", "SubjectLogonId"),
            new SigmaFieldMapping("TargetUserSid", "TargetUserSid", requirement: Version2),
            new SigmaFieldMapping("TargetUserName", "TargetUserName", requirement: Version2),
            new SigmaFieldMapping("TargetDomainName", "TargetDomainName", requirement: Version2),
            new SigmaFieldMapping("TargetLogonId", "TargetLogonId", requirement: Version2)
        };
    }

    private static Dictionary<string, string> CreateUnavailableProcessCreationFields() {
        const string fileMetadata = "event 4688 does not record file version information";
        const string account =
            "event 4688 records the creating account, and the target account only when it differs; it names the local system account after the computer";
        return new Dictionary<string, string> {
            ["OriginalFileName"] = fileMetadata,
            ["Description"] = fileMetadata,
            ["Product"] = fileMetadata,
            ["Company"] = fileMetadata,
            ["FileVersion"] = fileMetadata,
            ["Hashes"] = "event 4688 does not record file hashes",
            ["Imphash"] = "event 4688 does not record file hashes",
            ["md5"] = "event 4688 does not record file hashes",
            ["sha1"] = "event 4688 does not record file hashes",
            ["sha256"] = "event 4688 does not record file hashes",
            ["ParentCommandLine"] = "event 4688 records the parent's name but not its command line",
            ["CurrentDirectory"] = "event 4688 does not record the working directory",
            ["ParentUser"] = "event 4688 does not record the parent's account",
            ["ParentIntegrityLevel"] = "event 4688 does not record the parent's integrity level",
            ["User"] = account,
            ["LogonId"] = account,
            ["ParentProcessId"] =
                "event 4688 stores it as 'ProcessId', a name EventViewerX uses for the process that wrote the event",
            ["ProcessGuid"] = "only Sysmon assigns process GUIDs",
            ["ParentProcessGuid"] = "only Sysmon assigns process GUIDs",
            ["LogonGuid"] = "only Sysmon records it for process creation"
        };
    }
}
