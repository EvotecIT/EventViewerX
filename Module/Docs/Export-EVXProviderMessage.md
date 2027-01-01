---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Export-EVXProviderMessage
## SYNOPSIS
Saves the message texts of event providers to a file.

## SYNTAX
### __AllParameterSets
```powershell
Export-EVXProviderMessage [-Name] <string[]> [-Path] <string> [-MachineName <string[]>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-Culture <cultureinfo>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
A saved log has the values of an event, and not its text. The text comes from the program that wrote the event, so on another computer it can be missing or be from another version. This command reads the texts where they are, from one or more computers, into one file. Get-EVXEvent, Show-EVXEvent, Export-EVXEvent and evx take that file and show the messages on any computer, on Linux and macOS too.

The command adds to an existing file. Newer texts of the same computer replace the earlier ones, and computers with the same texts share them. Texts of another computer come through the event log service. Those of older providers, such as MsiInstaller, and codes such as %%2313 are read from its program files, which needs access to its administrative shares with the account that runs PowerShell.

## EXAMPLES

### EXAMPLE 1
```powershell
Export-EVXProviderMessage -Name 'Microsoft-Windows-Security-Auditing', 'Microsoft-Windows-ActiveDirectory*' -MachineName DC01 -Path .\Contoso.evxmessages
```

Creates the file, or adds the providers to it.

### EXAMPLE 2
```powershell
Get-EVXEvent -Path .\Security.evtx -MessageFile .\Contoso.evxmessages
```

Shows the texts of the domain controller for events that have none on this computer.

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

### -Credential
Credentials for the event log service of the computers.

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

### -Culture
Language of the texts, which has to be installed there. By default, Windows chooses it.

```yaml
Type: CultureInfo
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MachineName
Computers that have the providers. Omit for this computer.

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

### -Name
Provider names or wildcard patterns.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: ProviderName
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### -Path
The file to create or to add to. The usual extension is .evxmessages.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `EventViewerX.EventProviderMessages`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXProviderMessage.md)
- [Compare-EVXProviderMessage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXProviderMessage.md)
- [Get-EVXProvider](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md)
- [Update-EVXLogArchive](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Update-EVXLogArchive.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
