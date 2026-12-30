---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Test-EVXSigmaRule
## SYNOPSIS
Checks whether Sigma rules can run in EventViewerX.

## SYNTAX
### __AllParameterSets
```powershell
Test-EVXSigmaRule [-Path] <string[]> [-TelemetryProfile <string>] [<CommonParameters>]
```

## DESCRIPTION
Returns the rules that work and a reason for each one that does not. Nothing is skipped silently, and no rule is run.

## EXAMPLES

### EXAMPLE 1
```powershell
Test-EVXSigmaRule -Path .\rules\suspicious-logon.yml
```

Returns the compiled rules, diagnostics, and IsSupported status.

### EXAMPLE 2
```powershell
(Test-EVXSigmaRule -Path .\rules -TelemetryProfile WindowsSecurity).SkippedRules | Export-Csv .\skipped.csv -NoTypeInformation
```

SkippedRules holds the file, title, ID and reason of each skipped rule. Rules holds the ones that can run.

## PARAMETERS

### -Path
One or more Sigma YAML files to validate. A folder is read with its subfolders.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: FullName
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: True
```

### -TelemetryProfile
Explicit telemetry assumptions used for category-only Sigma log sources.
Strict is lossless and rejects categories without exact native selectors.
WindowsSecurity runs process creation rules on Security event 4688 and rejects rules that need fields the event does not hold.
WindowsSysmonAndPowerShell reads Sysmon and PowerShell operational events.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: Strict, WindowsSecurity, WindowsSysmonAndPowerShell

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `EventViewerX.Sigma.SigmaCompilationResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXSigmaRule.md)
- [Invoke-EVXDetection](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md)
- [Get-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md)
- [Test-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md)
- [Compare-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md)
- [Sigma compatibility](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md)
