---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Invoke-EVXDetection
## SYNOPSIS
Looks for suspicious activity in events, with built-in rules, your own rules or Sigma rules.

## SYNTAX
### __AllParameterSets
```powershell
Invoke-EVXDetection [-InputObject <Object>] [-FromStore <string>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-Rule <IEventDetectionRule[]>] [-Pack <EventDetectionPack[]>] [-IncludeBuiltIn] [-Tuning <EventDetectionTuning>] [-Coverage <EventDetectionCoverage>] [-Explain] [-Trace] [-ReportKind <EventDecisionReportKind>] [-MaximumObservations <long>] [-MaximumCandidates <long>] [-MaximumGroups <int>] [-MaximumStateObservations <int>] [-MaximumStateBytes <long>] [-Stream] [-CheckpointIn <string>] [-CheckpointOut <string>] [-SourceIdentity <string>] [-RetentionIdentity <string>] [-AbsenceWindow <EventDetectionAbsenceWindow>] [<CommonParameters>]
```

## DESCRIPTION
Returns findings that say what was found, how serious it is, which events prove it and which rule found it. Some rules look at a single event, others at many together, such as one address that fails to sign in to many accounts.

Pipe events from Get-EVXEvent, or read them from an event store with FromStore. A store is optional.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXEvent -Type ActiveDirectoryAuthentication -TimePeriod Last24Hours -Oldest | Invoke-EVXDetection
```

Checks the sign-ins of the last day with all built-in rules and returns the findings.

### EXAMPLE 2
```powershell
Invoke-EVXDetection -FromStore C:\Data\events.db -StartTime (Get-Date).AddHours(-1)
```

Returns the findings of the last hour. Earlier events in the store are read too, because some rules need what happened before.

### EXAMPLE 3
```powershell
$tuning = [EventViewerX.EventDetectionTuningBuilder]::new().Disable('EVX-AUTH-0003').Build(); Get-EVXEvent -Type ActiveDirectoryAuthentication -Oldest | Invoke-EVXDetection -Tuning $tuning
```

Disables a rule without changing the versioned pack content.

### EXAMPLE 4
```powershell
Invoke-EVXDetection -Explain
```

Shows which events each rule reads and what it needs, without reading any.

## PARAMETERS

### -AbsenceWindow
Time range that was read completely, for rules that report a missing event.

```yaml
Type: EventDetectionAbsenceWindow
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -CheckpointIn
Optional checkpoint to resume. Requires Stream, SourceIdentity, and RetentionIdentity.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -CheckpointOut
New checkpoint file written after successful streaming input and due AbsenceWindow decisions. Later triggers remain pending. Existing files are never replaced.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Coverage
Expected and successfully collected source scope attached to every finding.

```yaml
Type: EventDetectionCoverage
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EndTime
UTC or local upper boundary for the events.

```yaml
Type: DateTime
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Explain
Returns the effective compiled plan without evaluating input.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FromStore
Optional EventStore database used as the historical source instead of pipeline input.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IncludeBuiltIn
Uses the built-in packs too when Rule or Pack is given.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -InputObject
Event from Get-EVXEvent to check.

```yaml
Type: Object
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -MaximumCandidates
Maximum stored candidate rows inspected before exact evaluation.

```yaml
Type: Int64
Parameter Sets: __AllParameterSets
Aliases: MaxEventsScanned
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumGroups
Maximum active correlation groups.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumObservations
Maximum observations evaluated. Zero is unlimited.

```yaml
Type: Int64
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumStateBytes
Maximum estimated correlation-state bytes.

```yaml
Type: Int64
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumStateObservations
Maximum observations retained across correlation state.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Pack
Packs to use, such as imported Sigma rules. Without Rule and Pack, the built-in packs are used. Empty lists alone are an error unless IncludeBuiltIn is set.

```yaml
Type: EventDetectionPack[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ReportKind
Returns one decision-oriented report snapshot instead of individual findings.

```yaml
Type: EventDecisionReportKind
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: CollectionCoverage, EventingIntegrity, AuthenticationPosture, IdentityLifecycle, PrivilegedAccess, GroupPolicyGovernance, CertificateServicesGovernance, ExecutionAndPersistence, DetectionHealth, UnknownEventAndSchemaDrift, IncidentTimeline

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RetentionIdentity
Source generation that changes after retention, replacement, or historical correction.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Rule
Your own rules. Without Rule and Pack, the built-in packs are used. Empty lists alone are an error unless IncludeBuiltIn is set.

```yaml
Type: IEventDetectionRule[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SourceIdentity
Name of the source and the query, by which a saved position is recognized.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -StartTime
UTC or local lower boundary for findings. Rules that count or connect events still use the earlier ones.

```yaml
Type: DateTime
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Stream
Evaluates ordered pipeline input incrementally without retaining and sorting the whole investigation. Do not combine with FromStore, Trace, Explain, or ReportKind.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Trace
Returns a per-observation rule decision trace instead of findings.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Tuning
Environment-specific disables, severity changes, thresholds, and suppressions.

```yaml
Type: EventDetectionTuning
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.Object`

## OUTPUTS

- `EventViewerX.EventDetectionFinding`
- `EventViewerX.EventDetectionPlanExplanation`
- `EventViewerX.EventDecisionReportSnapshot`
- `EventViewerX.EventDetectionRuleTrace`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md)
- [Get-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md)
- [Test-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md)
- [Compare-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md)
- [Get-EVXDetectionCoverage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionCoverage.md)
- [Sigma compatibility](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md)
