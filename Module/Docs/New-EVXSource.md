---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# New-EVXSource
## SYNOPSIS
Registers an event source for a classic event log.

## SYNTAX
### __AllParameterSets
```powershell
New-EVXSource [-SourceName] <string[]> [-LogName] <string> [-MachineName <string[]>] [-MessageResourceFile <string>] [-ParameterResourceFile <string>] [-CategoryResourceFile <string>] [-CategoryCount <int>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Message, parameter and category files can be given too. The command says whether it created the source or found it already there.

## EXAMPLES

### EXAMPLE 1
```powershell
New-EVXSource -SourceName MyApp -LogName Application
```

Needs administrator rights once. Afterwards Write-EVXEvent can use the source without them.

## PARAMETERS

### -CategoryCount
Number of categories in CategoryResourceFile.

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

### -CategoryResourceFile
Optional provider category resource DLL.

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

### -LogName
Classic log that owns the source.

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
Accept pipeline input: False
Accept wildcard characters: False
```

### -MessageResourceFile
Optional provider message resource DLL.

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

### -ParameterResourceFile
Optional provider parameter resource DLL.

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

### -SourceName
Names of the sources to register.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: Source, Provider, ProviderName
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `System.Boolean`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXSource.md)
- [Get-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md)
- [New-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md)
- [Set-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md)
- [Clear-EVXLog](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
