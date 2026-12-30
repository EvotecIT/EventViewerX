---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Invoke-EVXInvestigation
## SYNOPSIS
Runs a saved investigation again.

## SYNTAX
### Events (Default)
```powershell
Invoke-EVXInvestigation [-Session] <EventInvestigationSession> [-AllowDifferentEngine] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### Endpoint
```powershell
Invoke-EVXInvestigation [-Session] <EventInvestigationSession> -Endpoint [-AllowDifferentEngine] [-HtmlPath <string>] [-IncludeSensitiveEvidence] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Uses the events and rules that Export-EVXInvestigation saved, and leaves them unchanged. Compare the result with the saved findings to see whether they appear again.

## EXAMPLES

### EXAMPLE 1
```powershell
Open-EVXInvestigation -Path .\Case-001 | Invoke-EVXInvestigation
```

Uses the saved events and rules, so the result does not depend on this computer.

## PARAMETERS

### -AllowDifferentEngine
Allows comparative replay with a different engine build and marks resulting coverage incomplete.

```yaml
Type: SwitchParameter
Parameter Sets: Events, Endpoint
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Endpoint
Replays captured endpoint evidence. The default replays native Windows-event detection.

```yaml
Type: SwitchParameter
Parameter Sets: Endpoint
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -HtmlPath
HTML report to create, outside the folder of the investigation. An existing file is not replaced.

```yaml
Type: String
Parameter Sets: Endpoint
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IncludeSensitiveEvidence
Includes raw messages and DSRegCmd fields in the presentation export. The report remains sensitive even when raw evidence is omitted.

```yaml
Type: SwitchParameter
Parameter Sets: Endpoint
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Session
Session returned by Open-EVXInvestigation or Export-EVXInvestigation.

```yaml
Type: EventInvestigationSession
Parameter Sets: Events, Endpoint
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `EventViewerX.EventInvestigationSession`

## OUTPUTS

- `EventViewerX.EventDetectionExecutionResult`
- `EventViewerX.EventEndpointAnalysis`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXInvestigation.md)
- [Export-EVXInvestigation](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXInvestigation.md)
- [Open-EVXInvestigation](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Open-EVXInvestigation.md)
- [Investigations guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Investigations.md)
