---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXDiagnostic
## SYNOPSIS
Reads diagnostic log files, or explains an error code.

## SYNTAX
### Log (Default)
```powershell
Get-EVXDiagnostic [-Path] <string> [-Checkpoint <EventDiagnosticCheckpoint>] [-Options <EventDiagnosticReadOptions>] [<CommonParameters>]
```

### Code
```powershell
Get-EVXDiagnostic -Code <string> [-Kind <EventDiagnosticCodeKind>] [<CommonParameters>]
```

## DESCRIPTION
Reads text logs such as those of Configuration Manager and Intune in parts, and returns a position from which the next call continues. With -Code it explains an error number; -Kind tells what sort of number it is, because the same value means different things in different places. Nothing on the computer is changed.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXDiagnostic -Code 0x80070005 -Kind HResult
```

Returns the name and the meaning of the code.

### EXAMPLE 2
```powershell
Get-EVXDiagnostic -Path .\IntuneManagementExtension.log
```

Returns one result with the entries in Records, each with time, component and severity. A large file comes in parts: when HasMore is true, pass the Checkpoint of the result to the next call. When the Offset and Generation of the returned Checkpoint are the same as those you passed, the last entry isn't complete yet: wait, or allow a larger batch.

## PARAMETERS

### -Checkpoint
Previous batch restart position.

```yaml
Type: EventDiagnosticCheckpoint
Parameter Sets: Log
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Code
Signed decimal, unsigned decimal, or 0x-prefixed hexadecimal number.

```yaml
Type: String
Parameter Sets: Code
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Kind
Emitting API family. Unknown preserves the number without guessing an outcome.

```yaml
Type: EventDiagnosticCodeKind
Parameter Sets: Code
Aliases: None
Possible values: Unknown, Win32, HResult, WindowsInstaller, ProcessExit

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Options
Limits for one batch, the time zone of the program that wrote the log, and whether the file is complete.

```yaml
Type: EventDiagnosticReadOptions
Parameter Sets: Log
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
Log file to read, using UTF-8 or BOM-marked UTF-16.

```yaml
Type: String
Parameter Sets: Log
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

- `None`

## OUTPUTS

- `EventViewerX.EventDiagnosticReadResult`
- `EventViewerX.EventDiagnosticCode`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDiagnostic.md)
- [Get-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)
