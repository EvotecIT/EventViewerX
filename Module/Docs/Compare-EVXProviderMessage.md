---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Compare-EVXProviderMessage
## SYNOPSIS
Shows which event texts are new, gone or different between two message files.

## SYNTAX
### __AllParameterSets
```powershell
Compare-EVXProviderMessage [-Previous] <string> [-Current] <string> [-PreviousComputer <string>] [-CurrentComputer <string>] [<CommonParameters>]
```

## DESCRIPTION
Compares files from Export-EVXProviderMessage, for example from before and after a Windows update, or two computers in one file. Only providers that are in both are compared.

## EXAMPLES

### EXAMPLE 1
```powershell
Compare-EVXProviderMessage -Previous .\before.evxmessages -Current .\after.evxmessages
```

Lists the added, removed and changed events with their texts.

### EXAMPLE 2
```powershell
Compare-EVXProviderMessage .\Contoso.evxmessages .\Contoso.evxmessages -PreviousComputer DC01 -CurrentComputer DC02
```

Shows events that only one of them has.

## PARAMETERS

### -Current
The later file.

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

### -CurrentComputer
Computer whose texts are used from the later file. By default, the newest ones.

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

### -Previous
The earlier file.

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

### -PreviousComputer
Computer whose texts are used from the earlier file. By default, the newest ones.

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

- `None`

## OUTPUTS

- `EventViewerX.EventMessageChange`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXProviderMessage.md)
- [Export-EVXProviderMessage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXProviderMessage.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
