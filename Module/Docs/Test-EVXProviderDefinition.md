---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Test-EVXProviderDefinition
## SYNOPSIS
Checks the definition of a custom event provider.

## SYNTAX
### Definition
```powershell
Test-EVXProviderDefinition [-Definition] <Object> [<CommonParameters>]
```

### Path
```powershell
Test-EVXProviderDefinition [-Path] <string> [<CommonParameters>]
```

## DESCRIPTION
Finds mistakes in names, channels, events, fields, translations and Windows limits. Nothing is built or installed. Whether a new version fits an installed one is checked when its package is installed.

## EXAMPLES

### EXAMPLE 1
```powershell
(Test-EVXProviderDefinition -Path .\CustomProvider.definition.json).Issues
```

Lists every error and warning with its place in the file.

## PARAMETERS

### -Definition
Definition object or friendly PowerShell hashtable.

```yaml
Type: Object
Parameter Sets: Definition
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -Path
UTF-8 provider definition JSON file.

```yaml
Type: String
Parameter Sets: Path
Aliases: None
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

- `System.Object`

## OUTPUTS

- `EventViewerX.Providers.EventProviderValidationResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md)
- [New-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md)
- [Install-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md)
- [Uninstall-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md)
- [Get-EVXProvider](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md)
- [Custom provider guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md)
