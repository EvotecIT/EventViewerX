---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Export-EVXInvestigation
## SYNOPSIS
Saves the events, rules and results of an investigation together, so it can be checked and repeated later.

## SYNTAX
### Events (Default)
```powershell
Export-EVXInvestigation [-Path] <string> -InputObject <Object> -Manifest <EventInvestigationManifest> -Plan <EventDetectionPlan> [-InputPath <string[]>] [-Coverage <EventDetectionCoverage>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### Endpoint
```powershell
Export-EVXInvestigation [-Path] <string> -EndpointCapture <EventEndpointCapture> [-InputObject <Object>] [-Manifest <EventInvestigationManifest>] [-Plan <EventDetectionPlan>] [-Coverage <EventDetectionCoverage>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Writes a copy of the input, the events that were evaluated, the rules in use and the findings to a new directory, with a manifest that lists every file and its checksum. The manifest also names the time range that was read, including the time before the incident that correlation rules need. Existing files are never overwritten.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXEvent -Path .\Security.evtx -Oldest -ReadMode StructuredDataAndMessage | Export-EVXInvestigation -Path .\Case-001 -Manifest $manifest -Plan $plan -InputPath .\Security.evtx
```

The manifest names the time range and the query. The guide "Investigations" shows how to create it and the plan.

## PARAMETERS

### -Coverage
Expected and observed collection coverage.

```yaml
Type: EventDetectionCoverage
Parameter Sets: Events, Endpoint
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EndpointCapture
Endpoint capture descriptors, intended join state, and finite evidence bounds. Originals are copied before parsing; commands are never executed.

```yaml
Type: EventEndpointCapture
Parameter Sets: Endpoint
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -InputObject
Event from Get-EVXEvent, or observation, to save.

```yaml
Type: Object
Parameter Sets: Events, Endpoint
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -InputPath
Original input files to copy and hash inside the session.

```yaml
Type: String[]
Parameter Sets: Events
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Manifest
Source receipts, query identity, time range, parser versions, and execution limits.

```yaml
Type: EventInvestigationManifest
Parameter Sets: Events, Endpoint
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
New investigation directory.

```yaml
Type: String
Parameter Sets: Events, Endpoint
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Plan
Effective detection plan to retain and evaluate.

```yaml
Type: EventDetectionPlan
Parameter Sets: Events, Endpoint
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

- `EventViewerX.EventInvestigationSession`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXInvestigation.md)
- [Open-EVXInvestigation](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Open-EVXInvestigation.md)
- [Invoke-EVXInvestigation](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXInvestigation.md)
- [Investigations guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Investigations.md)
