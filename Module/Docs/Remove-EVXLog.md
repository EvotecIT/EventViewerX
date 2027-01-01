---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Remove-EVXLog
## SYNOPSIS
Removes a custom event log.

## SYNTAX
### __AllParameterSets
```powershell
Remove-EVXLog [-LogName] <string[]> [-MachineName <string[]>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Works on this computer and on others. The log and its events are gone without a question, so use -WhatIf to see what would happen, or -Confirm to be asked. Application, System, Security, Setup, ForwardedEvents, HardwareEvents and Windows PowerShell belong to Windows and are refused.

## EXAMPLES

### EXAMPLE 1
```powershell
Remove-EVXLog -LogName MyApp
```

Deletes the MyApp log from the local computer.

### EXAMPLE 2
```powershell
Remove-EVXLog -LogName MyApp -MachineName SRV01
```

Deletes the log on SRV01.

### EXAMPLE 3
```powershell
Remove-EVXLog -LogName MyApp -Confirm
```

Asks for confirmation prior to deletion.

## PARAMETERS

### -LogName
Names of the logs to remove.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### -MachineName
Target computers. Omit for the local computer.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: ComputerName, Cn, ServerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `System.Boolean`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md)
- [Get-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md)
- [New-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md)
- [Set-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md)
- [Clear-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
