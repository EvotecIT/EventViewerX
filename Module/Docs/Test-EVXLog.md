---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Test-EVXLog
## SYNOPSIS
Checks whether an event log can be read, and how current it is.

## SYNTAX
### __AllParameterSets
```powershell
Test-EVXLog [-LogName] <string[]> [-MachineName <string[]>] [-XPath <string>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-TimeoutMs <int>] [-MaxEventsToScan <int>] [<CommonParameters>]
```

## DESCRIPTION
Reads the newest matching event without its details, within a fixed time, and can return the settings of the log too. Use it to test remote access and permissions before a large query.

## EXAMPLES

### EXAMPLE 1
```powershell
Test-EVXLog -LogName System
```

Returns whether the log can be read, how long it took, the number of events and the time of the newest one.

### EXAMPLE 2
```powershell
Test-EVXLog -LogName Security -MachineName DC1 -XPath '*[System[EventID=4624]]' -TimeoutMs 5000
```

Bounds session setup and event reading while distinguishing access, timeout, query, and no-event outcomes.

## PARAMETERS

### -Authentication
Authentication package for remote Event Log sessions.

```yaml
Type: EventLogAuthentication
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Default, Negotiate, Kerberos, Ntlm

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Credential
Credentials for remote Event Log sessions.

```yaml
Type: PSCredential
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LogName
Channels to probe.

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

### -MaxEventsToScan
Maximum records inspected before reporting LimitReached.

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

### -TimeoutMs
Total probe budget in milliseconds.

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

### -XPath
Optional native XPath expression used to select the newest matching event.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `EventViewerX.EventLogProbeResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXLog.md)
- [Get-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md)
- [New-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md)
- [Set-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md)
- [Clear-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
