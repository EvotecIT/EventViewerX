---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# New-EVXProviderPackage
## SYNOPSIS
Builds a package with your own event provider from a JSON definition.

## SYNTAX
### Definition
```powershell
New-EVXProviderPackage [-Definition] <Object> [-OutputPath] <string> [-BaselinePath <string>] [-SigningCertificate <X509Certificate2>] [-CertificateThumbprint <string>] [-Force] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### DefinitionPath
```powershell
New-EVXProviderPackage [-DefinitionPath] <string> [-OutputPath] <string> [-BaselinePath <string>] [-SigningCertificate <X509Certificate2>] [-CertificateThumbprint <string>] [-Force] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Checks the definition, compiles the events and their messages in every language, and writes one .evxprovider file that Install-EVXProviderPackage installs on any computer. The package can be signed, and compared with an earlier version so that existing events stay readable.

No Windows SDK, compiler or generated code is needed.

## EXAMPLES

### EXAMPLE 1
```powershell
New-EVXProviderPackage -DefinitionPath .\CustomProvider.definition.json -OutputPath .\Contoso.evxprovider
```

Creates one file that can be installed on any computer.

## PARAMETERS

### -BaselinePath
Earlier .evxprovider package or definition JSON used to prevent breaking schema changes.

```yaml
Type: String
Parameter Sets: Definition, DefinitionPath
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -CertificateThumbprint
Thumbprint resolved from CurrentUser\My or LocalMachine\My for package signing.

```yaml
Type: String
Parameter Sets: Definition, DefinitionPath
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Definition
The definition as a hashtable or object.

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

### -DefinitionPath
UTF-8 provider definition JSON file.

```yaml
Type: String
Parameter Sets: DefinitionPath
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Force
Replace an existing output package.

```yaml
Type: SwitchParameter
Parameter Sets: Definition, DefinitionPath
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -OutputPath
Destination .evxprovider package path.

```yaml
Type: String
Parameter Sets: Definition, DefinitionPath
Aliases: None
Possible values:

Required: True
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SigningCertificate
RSA certificate with a private key used to sign package identity and file hashes.

```yaml
Type: X509Certificate2
Parameter Sets: Definition, DefinitionPath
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

- `System.Object`

## OUTPUTS

- `EventViewerX.Providers.EventProviderPackageBuildResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md)
- [Install-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md)
- [Uninstall-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md)
- [Test-EVXProviderDefinition](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md)
- [Get-EVXProvider](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md)
- [Custom provider guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md)
