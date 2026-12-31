---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Invoke-EVXReport
## SYNOPSIS
Creates a scheduled report now.

## SYNTAX
### __AllParameterSets
```powershell
Invoke-EVXReport [-Name] <string> [-Test] [<CommonParameters>]
```

## DESCRIPTION
Does what the schedule does: the report has the events since the previous one, and the next one continues after it. With Test, it has the events of the last 24 hours, the subject starts with "Test", and the next scheduled report stays as it would have been.

The report is created with your account and not with the account of the schedule. To test that one too, run Register-EVXReport again.

## EXAMPLES

### EXAMPLE 1
```powershell
Invoke-EVXReport -Name 'AD changes' -Test
```

Sends and saves a test report and returns what was read.

### EXAMPLE 2
```powershell
Invoke-EVXReport -Name 'AD changes'
```

Useful after a mail server was unavailable: the report has all events since the last one that arrived.

## PARAMETERS

### -Name
Name of the report.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -Test
Reports the last 24 hours, marks the email as a test, and leaves the next scheduled report alone.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String`

## OUTPUTS

- `EventViewerX.Reporting.Scheduling.ScheduledReportRunResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXReport.md)
- [Get-EVXReport](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXReport.md)
- [Scheduled reports](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Scheduled-Reports.md)
