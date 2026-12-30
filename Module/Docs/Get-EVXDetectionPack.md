---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXDetectionPack
## SYNOPSIS
Lists the built-in detection packs and their rules.

## SYNTAX
### __AllParameterSets
```powershell
Get-EVXDetectionPack [[-PackId] <string[]>] [<CommonParameters>]
```

## DESCRIPTION
Each pack shows its version, content hash, license, the origin of its rules and their MITRE ATT&CK techniques.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXDetectionPack
```

Returns the native EventViewerX detection packs without loading Storage or Reporting.

### EXAMPLE 2
```powershell
Get-EVXDetectionPack -PackId '*authentication*'
```

Uses PowerShell wildcard matching against stable pack identifiers.

## PARAMETERS

### -PackId
Optional stable pack identifier wildcard.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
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

- `EventViewerX.EventDetectionPack`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md)
- [Invoke-EVXDetection](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md)
- [Test-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md)
- [Compare-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md)
- [Get-EVXDetectionCoverage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionCoverage.md)
- [Sigma compatibility](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md)
