---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Install-EVXProviderPackage
## SYNOPSIS
Installs or updates a custom event provider from a package file.

## SYNTAX
### __AllParameterSets
```powershell
Install-EVXProviderPackage [-Path] <string> [-TrustMode <EventProviderPackageTrustMode>] [-TrustedSignerThumbprint <string[]>] [-AllowDowngrade] [-AllowSameVersionReplacement] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Checks the hashes and the signature of the package before anything is changed, then registers the provider with Windows and checks that it works. When that fails, the previous version is put back.

The computer needs no Windows SDK, compiler or build tools.

## EXAMPLES

### EXAMPLE 1
```powershell
Install-EVXProviderPackage -Path .\Contoso.evxprovider -WhatIf
```

Shows the provider, its version and who signed the package.

### EXAMPLE 2
```powershell
Install-EVXProviderPackage -Path .\Contoso.evxprovider -TrustMode RequireTrustedSignature -TrustedSignerThumbprint $thumbprint
```

Refuses packages without a valid signature of that certificate.

## PARAMETERS

### -AllowDowngrade
Allow a compatible lower package version to replace the active version.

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

### -AllowSameVersionReplacement
Replaces an installed package that has the same version but other content. A new version number is the better way.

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

### -Path
Portable .evxprovider package path.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: FullName, OutputPath, PackagePath
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### -TrustedSignerThumbprint
Optional exact signer-thumbprint allowlist for RequireTrustedSignature. When supplied, certificates that do not match a pin are rejected even when Windows trusts their chain.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TrustMode
Package trust policy. The default, AllowUnsigned, accepts packages without a signature. RequireTrustedSignature requires an exact configured signer thumbprint when pins are supplied; otherwise it requires a Windows-trusted certificate with the Code Signing EKU.

```yaml
Type: EventProviderPackageTrustMode
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: AllowUnsigned, RequireSignature, RequireTrustedSignature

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

- `EventViewerX.Providers.EventProviderPackageInstallResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md)
- [New-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md)
- [Uninstall-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md)
- [Test-EVXProviderDefinition](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md)
- [Get-EVXProvider](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXProvider.md)
- [Custom provider guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md)
