---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXAnalysisContract
## SYNOPSIS
Returns the JSON schemas of findings, coverage and other analysis results.

## SYNTAX
### __AllParameterSets
```powershell
Get-EVXAnalysisContract [[-Kind] <EventAnalysisContractKind[]>] [<CommonParameters>]
```

## DESCRIPTION
Use them to validate exported JSON in other tools. Schemas follow JSON Schema draft 2020-12 and carry a version.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXAnalysisContract -Kind Finding | Select-Object -ExpandProperty JsonSchema
```

Use the schema to validate downstream JSON integrations.

## PARAMETERS

### -Kind
Which schemas to return. Without it, all of them.

```yaml
Type: EventAnalysisContractKind[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Observation, Finding, Coverage, Plan, Pack, RuleTrace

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

- `EventViewerX.EventAnalysisContractDescriptor`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXAnalysisContract.md)
- [Invoke-EVXDetection](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md)
- [Get-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md)
- [Test-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md)
- [Compare-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md)
- [Sigma compatibility](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md)
