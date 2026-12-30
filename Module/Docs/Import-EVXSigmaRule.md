---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Import-EVXSigmaRule
## SYNOPSIS
Loads Sigma rules, so that Invoke-EVXDetection can run them.

## SYNTAX
### Rule (Default)
```powershell
Import-EVXSigmaRule [-Path] <string[]> [-TelemetryProfile <string>] [-RequireAll] [<CommonParameters>]
```

### Pack
```powershell
Import-EVXSigmaRule [-Path] <string[]> -AsPack -PackId <string> -Version <string> [-TelemetryProfile <string>] [-RequireAll] [<CommonParameters>]
```

## DESCRIPTION
Imported rules run in the same engine as the built-in ones.

Rules that EventViewerX does not support, and malformed files, are skipped with a warning that names the file, the rule and the reason. The import fails when no rule can run. Use RequireAll to fail when any rule is skipped, and Test-EVXSigmaRule to get the skipped rules as objects.

## EXAMPLES

### EXAMPLE 1
```powershell
$rules = Import-EVXSigmaRule -Path .\rules\*.yml; Get-EVXEvent -LogName Security -ReadMode StructuredDataAndMessage | Invoke-EVXDetection -Rule $rules
```

Compiles each file once and evaluates it with the shared EventViewerX detection engine.

### EXAMPLE 2
```powershell
Import-EVXSigmaRule -Path .\rules -TelemetryProfile WindowsSecurity -RequireAll
```

Reads the folder with its subfolders and fails when any rule is unsupported or any file is malformed.

### EXAMPLE 3
```powershell
Import-EVXSigmaRule -Path .\rule.yml -AsPack -PackId contoso.windows -Version 1.0.0
```

Wraps supported Sigma rules in an integrity-protected native pack.

## PARAMETERS

### -AsPack
Returns one versioned EventViewerX pack instead of individual rules.

```yaml
Type: SwitchParameter
Parameter Sets: Pack
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -PackId
Stable pack identifier used with AsPack.

```yaml
Type: String
Parameter Sets: Pack
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
One or more Sigma YAML files to import. A folder is read with its subfolders.

```yaml
Type: String[]
Parameter Sets: Rule, Pack
Aliases: FullName
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: True
```

### -RequireAll
Fails when any rule is unsupported or any file is malformed, instead of skipping it with a warning.

```yaml
Type: SwitchParameter
Parameter Sets: Rule, Pack
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TelemetryProfile
Explicit telemetry assumptions used for category-only Sigma log sources.
Strict is lossless and rejects categories without exact native selectors.
WindowsSecurity runs process creation rules on Security event 4688 and rejects rules that need fields the event does not hold.
WindowsSysmonAndPowerShell reads Sysmon and PowerShell operational events.

```yaml
Type: String
Parameter Sets: Rule, Pack
Aliases: None
Possible values: Strict, WindowsSecurity, WindowsSysmonAndPowerShell

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Version
Version of the pack that AsPack returns.

```yaml
Type: String
Parameter Sets: Pack
Aliases: None
Possible values:

Required: True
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

- `EventViewerX.IEventDetectionRule`
- `EventViewerX.EventDetectionPack`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Import-EVXSigmaRule.md)
- [Invoke-EVXDetection](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md)
- [Get-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md)
- [Test-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md)
- [Compare-EVXDetectionPack](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md)
- [Sigma compatibility](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md)
