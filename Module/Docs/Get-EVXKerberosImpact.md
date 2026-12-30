---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXKerberosImpact
## SYNOPSIS
Shows which accounts and services are affected by the Kerberos RC4 hardening of domain controllers.

## SYNTAX
### Store (Default)
```powershell
Get-EVXKerberosImpact [-FromStore] <string> [-StartTime <DateTime>] [-EndTime <DateTime>] [-MaxEvents <long>] [-MaximumGroups <int>] [-MaximumEvidencePerGroup <int>] [<CommonParameters>]
```

### Report
```powershell
Get-EVXKerberosImpact -Report <Object> [-MaximumGroups <int>] [-MaximumEvidencePerGroup <int>] [<CommonParameters>]
```

## DESCRIPTION
Groups the events of the Key Distribution Center by domain controller, account and service, and keeps apart what will be blocked later, what is already blocked, and insecure defaults that somebody set. Only what was logged can be shown, so an empty result does not prove that a domain is ready.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXKerberosImpact -FromStore C:\Data\events.db -StartTime (Get-Date).AddDays(-7)
```

Reads the last seven days from an event store.

## PARAMETERS

### -EndTime
Inclusive upper event-time boundary for stored history.

```yaml
Type: DateTime
Parameter Sets: Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FromStore
EventStore SQLite database path.

```yaml
Type: String
Parameter Sets: Store
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxEvents
Maximum stored rows examined; zero selects every match.

```yaml
Type: Int64
Parameter Sets: Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumEvidencePerGroup
How many event references to keep for each group.

```yaml
Type: Int32
Parameter Sets: Store, Report
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumGroups
Maximum distinct impact groups retained.

```yaml
Type: Int32
Parameter Sets: Store, Report
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Report
Events from Get-EVXEvent -Type KerberosKdcRc4Audit, or a report that contains them.

```yaml
Type: Object
Parameter Sets: Report
Aliases: InputObject
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -StartTime
Inclusive lower event-time boundary for stored history.

```yaml
Type: DateTime
Parameter Sets: Store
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

- `EventViewerX.Reporting.EventReport`

## OUTPUTS

- `EventViewerX.KerberosRc4ImpactReport`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXKerberosImpact.md)
- [Invoke-EVXDetection](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md)
- [Get-EVXStoredEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
