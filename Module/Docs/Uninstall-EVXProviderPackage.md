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
Windows can no longer show the messages of its old events afterwards; their fields stay readable. To keep the messages, run Export-EVXProviderMessage before and read with -MessageFile. The package files are kept, so that the provider can be installed again, unless you use RemoveFiles.

## EXAMPLES

### EXAMPLE 1
```powershell
$Saved = Export-EVXProviderMessage -Name Contoso-Orders -Path .\Contoso-Orders.evxmessages; if ($Saved) { Uninstall-EVXProviderPackage -ProviderName Contoso-Orders }
```

The provider can no longer write events. Get-EVXEvent shows the messages of old ones with -MessageFile .\Contoso-Orders.evxmessages.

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
Delete the kept package files too. The provider can then be installed again only from its original package.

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
