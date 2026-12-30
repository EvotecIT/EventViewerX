---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Uninstall-EVXProviderPackage
## SYNOPSIS
Removes a custom event provider that EventViewerX installed.

## SYNTAX
### __AllParameterSets
```powershell
Uninstall-EVXProviderPackage [-ProviderName] <string> [-RemoveFiles] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Its files are kept, so that old events stay readable and the provider can be installed again. Use RemoveFiles when that history is no longer needed.

## EXAMPLES

### EXAMPLE 1
```powershell
Uninstall-EVXProviderPackage -ProviderName Contoso-Orders
```

The provider can no longer write events. Saved ones keep their messages.

## PARAMETERS

### -ProviderName
Name of an EventViewerX-managed provider.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: Name
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### -RemoveFiles
Delete retained packages and schemas after unregistering. Old EVTX messages may no longer render on this machine.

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

- `EventViewerX.Providers.EventProviderPackageUninstallResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md)
- [New-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md)
- [Install-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md)
- [Test-EVXProviderDefinition](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md)
- [Get-EVXProvider](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md)
- [Custom provider guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md)
