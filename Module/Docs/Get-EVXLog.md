---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXLog
## SYNOPSIS
Lists event logs with their size, record count and settings.

## SYNTAX
### Channel (Default)
```powershell
Get-EVXLog [[-LogName] <string[]>] [-MachineName <string[]>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-AsResult] [-TimeoutMs <int>] [-IncludeEventTimes] [-Force] [<CommonParameters>]
```

### Path
```powershell
Get-EVXLog [-Path] <string[]> [<CommonParameters>]
```

## DESCRIPTION
Works on this computer and on others, by exact name or with wildcards.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXLog -LogName Security
```

Shows details for the Security log on the local computer.

### EXAMPLE 2
```powershell
Get-EVXLog -LogName Application,System -MachineName SRV01
```

Retrieves Application and System log info from SRV01.

### EXAMPLE 3
```powershell
Get-EVXLog -LogName "Microsoft-Windows-*"
```

Lists all Microsoft-Windows prefixed logs.

## PARAMETERS

### -AsResult
Returns a result for every log, also for missing and unreadable ones, instead of an error.

```yaml
Type: SwitchParameter
Parameter Sets: Channel
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Authentication
Authentication package for remote channel enumeration.

```yaml
Type: EventLogAuthentication
Parameter Sets: Channel
Aliases: None
Possible values: Default, Negotiate, Kerberos, Ntlm

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Credential
Credentials for remote channel enumeration.

```yaml
Type: PSCredential
Parameter Sets: Channel
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Force
Includes analytic and debug channels when LogName contains wildcards.

```yaml
Type: SwitchParameter
Parameter Sets: Channel
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IncludeEventTimes
Reads the oldest and newest event timestamps using the same session. This adds two indexed reads per log.

```yaml
Type: SwitchParameter
Parameter Sets: Channel
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LogName
Name of the log to retrieve. Wildcards supported. Without a name, the command returns every log except analytic and debug logs, which need -Force.

```yaml
Type: String[]
Parameter Sets: Channel
Aliases: None
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MachineName
Target machines to query.

```yaml
Type: String[]
Parameter Sets: Channel
Aliases: ComputerName, Cn, ServerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
Offline EVTX files whose native archive metadata should be read.

```yaml
Type: String[]
Parameter Sets: Path
Aliases: FilePath, PSPath
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -TimeoutMs
Session-open timeout in milliseconds.

```yaml
Type: Int32
Parameter Sets: Channel
Aliases: SessionTimeoutMs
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

- `EventViewerX.EventLogDetails`
- `EventViewerX.EventLogDetailsResult`
- `EventViewerX.EventLogFileInformation`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md)
- [New-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md)
- [Set-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md)
- [Clear-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md)
- [Remove-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
