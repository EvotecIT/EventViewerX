---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# New-EVXLog
## SYNOPSIS
Creates an event log, with its size and retention if you want.

## SYNTAX
### __AllParameterSets
```powershell
New-EVXLog [-LogName] <string> [[-ProviderName] <string>] [-MachineName <string[]>] [-MaximumKilobytes <Int64>] [-OverflowAction <OverflowAction>] [-RetentionDays <Int32>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Creates only what is missing, and reports what was changed. If the log exists already, a size or overflow action that you give is applied to it.

## EXAMPLES

### EXAMPLE 1
```powershell
New-EVXLog -LogName MyApp -ProviderName MyApp
```

Creates a new log and provider for application events.

### EXAMPLE 2
```powershell
New-EVXLog -LogName MyApp -MaximumKilobytes 102400 -OverflowAction OverwriteAsNeeded
```

Limits the log to 100 MB and overwrites the oldest events when it is full.

### EXAMPLE 3
```powershell
New-EVXLog -LogName MyApp -ProviderName MyApp -MachineName SRV01
```

Creates the log on SRV01.

## PARAMETERS

### -LogName
Name of the log to create.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MachineName
Target computers. Omit for the local computer. You need access to the registry and the Event Log service of each one, even for
an existing log.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: ComputerName, Cn, ServerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumKilobytes
Maximum log size in kilobytes. The Event Log service raises anything below 1028 KB to that size.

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

### -OverflowAction
Overflow behavior when the log is full. Windows no longer overwrites events by age: with OverwriteOlder and
DoNotOverwrite a full log refuses new events until it is cleared, unless automatic backup is on for that log.

```yaml
Type: OverflowAction
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: OverwriteAsNeeded, OverwriteOlder, DoNotOverwrite

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProviderName
Name of the provider associated with the log.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: Source, Provider
Possible values:

Required: False
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RetentionDays
Minimum days to retain events when using OverwriteOlder policy. Windows stores the value but does not use it to
overwrite older events.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `EventViewerX.ClassicEventLogEnsureResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md)
- [Get-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md)
- [Set-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md)
- [Clear-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md)
- [Remove-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
