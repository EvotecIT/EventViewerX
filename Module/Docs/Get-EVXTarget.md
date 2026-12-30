---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXTarget
## SYNOPSIS
Finds the computers to read events from, such as the domain controllers of a domain or forest.

## SYNTAX
### __AllParameterSets
```powershell
Get-EVXTarget [[-ActiveDirectory] <EventTargetDiscoveryScope>] [-Name <string>] [-IncludeTrustedForests] [-Credential <pscredential>] [-TimeoutMs <int>] [-MaximumDomainCount <int>] [-MaximumTargetCount <int>] [<CommonParameters>]
```

## DESCRIPTION
Returns this computer by default. The current domain, the current forest, named domains and forests, and trusted forests are searched only when asked for. A domain that can not be reached is reported, and the others are still returned.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXTarget
```

No Active Directory discovery occurs.

### EXAMPLE 2
```powershell
Get-EVXTarget -ActiveDirectory CurrentForest
```

Returns the domain controllers, and the domains that could not be read.

### EXAMPLE 3
```powershell
Get-EVXTarget -ActiveDirectory Domain -Name ad.example.com -Credential (Get-Credential)
```

The credential is used only for this domain.

## PARAMETERS

### -ActiveDirectory
Where to look for computers. Without it, only this computer.

```yaml
Type: EventTargetDiscoveryScope
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: LocalMachine, CurrentDomain, CurrentForest, Domain, Forest

Required: False
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Credential
Credential used only for a named domain or forest.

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

### -IncludeTrustedForests
Traverses forest trusts only when forest discovery was explicitly selected.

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

### -MaximumDomainCount
Most domains to look at.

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

### -MaximumTargetCount
Most computers to return.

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

### -Name
DNS name required by Domain or Forest scope.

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

### -TimeoutMs
Total discovery budget in milliseconds.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `EventViewerX.EventTargetDiscoveryResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXTarget.md)
- [Test-EVXReadiness](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXReadiness.md)
- [Get-EVXRequirement](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXRequirement.md)
- [Get-EVXKerberosImpact](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXKerberosImpact.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
