---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Clear-EVXLog
## SYNOPSIS
Clears Windows event logs, after a backup if you want one.

## SYNTAX
### __AllParameterSets
```powershell
Clear-EVXLog [-LogName] <string[]> [-MachineName <string[]>] [-BackupPath <string>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-TimeoutMs <int>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Works on this computer and on others, with other credentials if needed. The backup is a normal EVTX file. A log that can not be cleared is reported as an error, and the others are still cleared.

## EXAMPLES

### EXAMPLE 1
```powershell
Clear-EVXLog -LogName Application -BackupPath C:\Backups\Application.evtx
```

Windows writes the backup before clearing the channel.

## PARAMETERS

### -Authentication
Authentication package for the remote session.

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

### -BackupPath
Optional backup EVTX path. This requires exactly one LogName. For another computer it is a path on that computer.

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

### -Credential
Credentials for the remote session.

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
Channel names to clear.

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
Target computers. Omit for the local computer. Logs from Get-EVXLog bring their computer with them.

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

### -TimeoutMs
Maximum time for remote RPC preflight and session establishment.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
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

- `System.String[]`

## OUTPUTS

- `EventViewerX.EventLogClearResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md)
- [Get-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md)
- [New-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md)
- [Set-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md)
- [Remove-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
