# Sigma compatibility

EventViewerX compiles supported Sigma YAML into the same immutable native
detection plan used by built-in rules. It does not embed a second detection
engine. A rule with unsupported syntax or unsafe source assumptions does not
run, and its diagnostic says why.

## Rule sets with unsupported rules

Point `evx detect --sigma` or `Import-EVXSigmaRule -Path` at a file, a wildcard
or a folder, which is read with its subfolders. Rules that EventViewerX supports
run. The others are skipped and reported:

```powershell
evx detect --log Security --sigma .\Rules --sigma-profile windows-security `
    --jsonl .\Findings.jsonl --sigma-skipped-jsonl .\Skipped.jsonl
```

- Each skipped rule is written to the error stream with its file, title or ID,
  diagnostic code and reason, followed by a total such as `741 of 2,410 Sigma
  rules can run. Skipped: 1,669 unsupported, 0 malformed.`
- `--sigma-skipped-jsonl` writes the same list to a file, one JSON object per
  line: `path`, `title`, `id`, `code`, `reason` and `malformed`.
- The total is added to the detection coverage, so every finding and report
  carries it. The exit code is then 2, which means that the result is
  incomplete, also when there are no findings. `--explain` and `--dry-run`
  return 2 as well.
- The command fails when no Sigma rule can run. `--sigma-require-all` also fails
  when any rule is skipped.

`malformed` marks files that are not valid Sigma YAML. A malformed file does not
affect the rules in other files. If it held a correlation, the rules that the
correlation names run on their own, because the file cannot be read. Repair the
file or use `--sigma-require-all`.

A correlation is skipped when it needs a skipped rule (`EVXSIGMA210`). A rule
that a correlation names does not run on its own, because it would report every
single event that the correlation only counts. It does run when at least one of
its correlations sets `generate: true`, also when that correlation is skipped.
When all correlations that name a rule are skipped and none sets
`generate: true`, the rule is skipped too (`EVXSIGMA211`).

`Import-EVXSigmaRule` works the same way: it warns about each skipped rule and
fails when none can run, or with `-RequireAll` when any is skipped.
`Invoke-EVXDetection` receives only the imported rules and fails when there are
none. To keep the total in its findings, use the result of `Test-EVXSigmaRule`. In
this example every rule in the folder reads the Security log. Declare and read
other logs that your rules need:

```powershell
$sigma = Test-EVXSigmaRule -Path .\SecurityRules -TelemetryProfile WindowsSecurity
$sigma.SkippedRules | Format-Table Title, Code, Reason

# The Security log is expected and read. Add the total when rules were skipped.
$coverage = [EventViewerX.EventDetectionCoverage]::FromJson('{
    "schemaVersion": 1, "isDeclared": true,
    "expectedChannels": ["Security"], "observedChannels": ["Security"]
}')
if ($sigma.SkippedRules.Count -gt 0) {
    $coverage = $coverage.WithFailures([string[]]$sigma.Summary)
}
Get-EVXEvent -LogName Security -ReadMode StructuredDataAndMessage -Oldest |
    Invoke-EVXDetection -Rule $sigma.Rules -Coverage $coverage
```

In C#, `SigmaCompilationResult` has the same `SkippedRules` and `Summary`.
`CompilePlan()` and `CompilePack` still require every rule.
`CompilePlan(tuning, requireAll: false)` runs the supported ones.

## Value modifiers

`contains`, `startswith`, `endswith`, `re`, `cidr` and `exists` compare a value.
`all` and `cased` can accompany them. Two modifiers change the value first:

- `windash` accepts a hyphen, slash, en dash, em dash or horizontal bar in front
  of an option, so ` -enc` also finds ` /enc`. A dash inside a word is compared
  as it is. Use it with `contains`, `startswith`, `endswith` or an exact value.
- `base64offset|contains` finds the value inside Base64 text, whatever stands in
  front of it. The value is encoded as UTF-8. A value with a wildcard, or one too
  short to find at every position, is refused (`EVXSIGMA129`).

Other combinations are refused with `EVXSIGMA121` and other modifiers with
`EVXSIGMA122`.

## Keywords

A search without a field looks for the text in the rendered message and in every
value of the event data. `*` and `?` are wildcards, and a backslash in front of
them makes them plain characters. One keyword of a list is enough, unless the
list belongs to `'|all'`:

```yaml
detection:
  keywords:
    '|all':
      - 'mimikatz'
      - 'sekurlsa*passwords'
  condition: keywords
```

Such a rule needs the message of every event that its log source selects, which
makes a remote read slower.

## Three compilation modes

`Strict` is the default. A rule must provide selectors EventViewerX can compile
without guessing, such as an explicit Windows channel, provider, service, or
event ID. This mode is the right default for mixed fleets and evidence that
must be portable between telemetry configurations.

`WindowsSecurity` is for computers that collect the Security log but not
Sysmon. It runs `process_creation` rules on Security event 4688 and refuses
rules that need anything the event does not hold. A rule that names another
event ID keeps its strict behavior. See [Security log profile](#security-log-profile).

`WindowsSysmonAndPowerShell` is an explicit, versioned telemetry profile. It
maps well-known Sigma categories to exact Microsoft-Windows-Sysmon/Operational
or Microsoft-Windows-PowerShell/Operational selectors. Selecting it asserts
that those channels are enabled, retained, and collected. An explicit EventID
in a rule remains authoritative. A conflicting service or product is rejected.

The Sysmon and PowerShell profile identity is:

- profile ID: `windows-sysmon-powershell`
- contract version: `1.0.1`
- Sysmon categories: process, network, driver/image load, remote thread, raw
  access, process access, file, registry, pipe, WMI, DNS, tampering, and Sysmon
  status/error categories with exact documented event IDs
- PowerShell categories: module logging event 4103 and script block logging
  event 4104

High-risk ambiguous categories such as generic file access/change/rename and
legacy PowerShell classic-log categories are not guessed by this profile.

```powershell
# Lossless strict validation remains the default.
Test-EVXSigmaRule -Path .\Rules\*.yml

# Opt in only when this telemetry contract matches the target fleet.
$result = Test-EVXSigmaRule -Path .\Rules\*.yml `
    -TelemetryProfile WindowsSysmonAndPowerShell

$rules = Import-EVXSigmaRule -Path .\Rules\*.yml `
    -TelemetryProfile WindowsSysmonAndPowerShell
```

The CLI exposes the same choice:

```powershell
evx detect --path .\Security.evtx --sigma .\Rules\*.yml `
    --sigma-profile windows-sysmon-powershell --explain
```

`--sigma-profile windows-security` selects the Security log profile.

## Security log profile

The profile ID is `windows-security` and its contract version is `1.0.0`. It
adds one category to strict mode: `process_creation`, read from Security event
4688 of the Microsoft-Windows-Security-Auditing provider.

| Sigma field | Event 4688 field | Available from |
| --- | --- | --- |
| `Image` | `NewProcessName` | every supported Windows version |
| `ProcessId` | `NewProcessId` | every supported Windows version; decimal and hexadecimal IDs are compared as the same number. A rule that names event ID 4688 must use `NewProcessId`, because the event's own `ProcessId` is the creator process |
| `CommandLine` | `CommandLine` | Windows 8.1 and Windows Server 2012 R2, with the command line policy enabled |
| `ParentImage` | `ParentProcessName` | Windows 10 and Windows Server 2016 |
| `IntegrityLevel` | `MandatoryLabel` | Windows 10 and Windows Server 2016; level names are compared with their S-1-16 labels |

Rules can also use the event's own field names, such as `NewProcessName` or
`SubjectUserSid`.

### Rules it refuses

- `EVXSIGMA025`: the rule reads something event 4688 does not record. Examples
  are hashes, `OriginalFileName` and other file version details, the parent
  command line, the working directory and the parent's account. The rule is
  refused even when the field is only one of several alternatives, because the
  remaining part would detect less than its author intended. The message names
  every such field.
- `EVXSIGMA026`: the rule compares part of a process ID or integrity level. The
  event writes these values differently, so only exact values can be compared.
- `EVXSIGMA027`: the rule looks for an empty field. Windows also leaves the
  command line empty when its policy is off, so the two cases look the same.

`User` is refused as well. Event 4688 records the account that created the
process, adds the target account only when it differs, and names the local
system account after the computer. Rules that look for `NT AUTHORITY` would not
match.

### Events with missing fields

A rule matches only when the recorded fields prove the match. For example,
`selection and not filter` does not match an event without a command line when
the filter depends on that command line. Without this, every such event would
pass the exclusion and be reported.

Correlations follow the same rule. An event whose `group-by` or counted field is
empty does not join a group or add to a count.

### What to enable

1. **Audit Process Creation** (Success), under Advanced Audit Policy
   Configuration > Detailed Tracking.
2. **Include command line in process creation events**, under Administrative
   Templates > System > Audit Process Creation. Command lines can contain
   passwords, so review who can read the Security log first.

The readiness check covers both:

```powershell
Test-EVXReadiness -Type ProcessCreation
```

In C#, `SigmaLogSourceProfile.WindowsSecurity.RequiredEventTypes` returns the
event types to pass to `EventReadinessEngine`.

### Categories it leaves out

- Registry categories could use event 4657, but Windows writes it only for keys
  that have their own auditing entry. An audit policy alone does not enable it.
- `network_connection` could use event 5156, but that event stores a device path
  such as `\device\harddiskvolume3\...` instead of a drive letter, and has no
  host name or command line.
- The profile does not map image loads, DNS queries, named pipes, remote threads
  or file creation.

## Pinned SigmaHQ audit

The reproducible audit uses the SigmaHQ `sigma` repository at exact commit
`2e8fd89f82d9104c1b30321a307254ddeea17de2`. The audit executable verifies the
40-character commit and rejects tracked modifications within the selected
scope. Its scan set comes from Git's tracked, materialized files in that scope,
so a real sparse checkout is supported while ignored, untracked, or
skip-worktree files cannot alter the result. All selected files form one
compilation unit so correlations can resolve rules defined in other files,
while diagnostics remain attributed to their source files. The audit emits
distinct JSON and Markdown report files and rejects aliased output paths and
unknown command-line options.

For the 2,410 Windows rules at that commit:

| Mode | Supported | Unsupported | Compatibility |
| --- | ---: | ---: | ---: |
| Strict | 256 | 2,154 | 10.62% |
| Windows Security 1.0.0 | 741 | 1,669 | 30.75% |
| Windows Sysmon and PowerShell 1.0.0 | 2,306 | 104 | 95.68% |

With the Windows Security profile, 629 of the 741 rules read only the Security
log: 144 that strict mode already supports and 485 of the 1,185
`process_creation` rules. The other 112 select other channels, mostly System and
Application, or no channel, exactly as in strict mode. Of the 1,669 unsupported
rules, 886 belong to categories the profile does not map, 698 need fields event
4688 does not hold, 74 name a service without an exact channel mapping, and 11
use unsupported constructs. The audit report lists compiled rules by channel.

The 104 rules left by the Sysmon and PowerShell profile are not silently
approximated: 74 name a service without a safe exact mapping, 19 belong to
intentionally unmapped categories, and 11 use unsupported constructs.

Run the audit from a pinned, clean sparse checkout whose corpus root contains
the materialized `windows` directory:

```powershell
dotnet run --project .\Sources\EventViewerX.SigmaAudit\EventViewerX.SigmaAudit.csproj `
    -c Release -- `
    --corpus C:\Temp\sigma\rules `
    --commit 2e8fd89f82d9104c1b30321a307254ddeea17de2 `
    --scope windows `
    --profile windows-sysmon-powershell `
    --output-json .\Artifacts\sigma-windows.json `
    --output-markdown .\Artifacts\sigma-windows.md
```

Compatibility is a corpus-at-commit measurement, not a promise that every
future SigmaHQ rule will compile. Pin the corpus, keep the generated report,
and review diagnostics whenever the corpus or profile version changes.
