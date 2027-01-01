---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXReport
## SYNOPSIS
Lists the scheduled reports of this computer with their next and last run.

## SYNTAX
### __AllParameterSets
```powershell
Get-EVXReport [[-Name] <string[]>] [<CommonParameters>]
```

## DESCRIPTION
LastResult, LastError and NotRead say whether the last report was created and which computers were missing in it.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXReport
```

Run PowerShell as administrator, because only administrators can read the setups.

### EXAMPLE 2
```powershell
Get-EVXReport -Name 'AD changes' | Format-List LastRun, LastResult, LastError, NotRead
```

LastError says what went wrong and what to change.

## PARAMETERS

### -Name
Names of the reports. * and ? stand for any text. Without it, all are listed.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `EventViewerX.Reporting.Scheduling.ScheduledReportInfo`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXReport.md)
- [Register-EVXReport](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Register-EVXReport.md)
- [Scheduled reports](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Scheduled-Reports.md)
