---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Write-EVXEvent
## SYNOPSIS
Writes events to a classic event log, or as events of a registered provider.

## SYNTAX
### ByIdPayload (Default)
```powershell
Write-EVXEvent [-ProviderName] <string> [-Id] <int> [[-Payload] <Object[]>] [-Version <Byte>] [-ActivityId <Guid>] [-RelatedActivityId <Guid>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### ByIdData
```powershell
Write-EVXEvent [-ProviderName] <string> [-Id] <int> [-Data] <IDictionary> [-Version <Byte>] [-ActivityId <Guid>] [-RelatedActivityId <Guid>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### ByNameData
```powershell
Write-EVXEvent [-ProviderName] <string> [-EventName] <string> [-Data] <IDictionary> [-Version <Byte>] [-ActivityId <Guid>] [-RelatedActivityId <Guid>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### Classic
```powershell
Write-EVXEvent [-LogName] <string> [-ProviderName] <string> [-Id] <int> [-Message] <string> [-MachineName <string>] [-EventLogEntryType <EventLogEntryType>] [-Category <int>] [-AdditionalFields <string[]>] [-CreateSource] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Classic events need a registered source, see New-EVXSource. For events of a provider, the values are checked against its definition before anything is written; they can be given by position, by name or as an object. Classic messages and -Data values can be piped, and all piped events use one connection.

## EXAMPLES

### EXAMPLE 1
```powershell
PS> Write-EVXEvent -ProviderName Contoso.Scanner -EventName ScanCompleted -Data @{ FindingCount = 7; ComputerName = $env:COMPUTERNAME }
```

Maps values to the manifest's canonical order by field name and writes the event.

### EXAMPLE 2
```powershell
PS> Get-Content .\import.log | Write-EVXEvent -LogName Application -ProviderName Contoso-App -Id 1000
```

Checks the source and opens the log once, then writes one event per line.

### EXAMPLE 3
```powershell
PS> $activity = New-Guid; Write-EVXEvent -ProviderName Contoso.Scanner -EventName ScanCompleted -Data @{ FindingCount = 7; ComputerName = $env:COMPUTERNAME } -ActivityId $activity
```

Get-EVXEvent returns the same value in the ActivityId property.

### EXAMPLE 4
```powershell
PS> Write-EVXEvent -ProviderName Microsoft-Windows-PowerShell -Id 45090 -Payload Workflow, Running
```

Uses the positional compatibility surface for an existing Windows provider.

## PARAMETERS

### -ActivityId
Activity identifier stored with a manifest event. When omitted, Windows uses the calling thread's current activity.

```yaml
Type: Guid
Parameter Sets: ByIdPayload, ByIdData, ByNameData
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -AdditionalFields
Additional replacement strings stored with the classic entry.

```yaml
Type: String[]
Parameter Sets: Classic
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -Category
Classic event category.

```yaml
Type: Int32
Parameter Sets: Classic
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -CreateSource
Registers a missing classic source before writing. Registration normally requires elevation.

```yaml
Type: SwitchParameter
Parameter Sets: Classic
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Data
Hashtable of values keyed by manifest field name. Key order is ignored. Accepts pipeline input for efficient repeated writes with one cached native registration.

```yaml
Type: IDictionary
Parameter Sets: ByIdData, ByNameData
Aliases: None
Possible values:

Required: True
Position: 2
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -EventLogEntryType
Classic event entry severity.

```yaml
Type: EventLogEntryType
Parameter Sets: Classic
Aliases: EntryType
Possible values: Error, Warning, Information, SuccessAudit, FailureAudit

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -EventName
Friendly event name from an EventViewerX-managed provider package.

```yaml
Type: String
Parameter Sets: ByNameData
Aliases: None
Possible values:

Required: True
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Id
Event identifier declared by the provider manifest.

```yaml
Type: Int32
Parameter Sets: ByIdPayload, ByIdData, Classic
Aliases: EventId
Possible values:

Required: True
Position: 1
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -LogName
Classic event log receiving the entry.

```yaml
Type: String
Parameter Sets: Classic
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MachineName
Remote computer receiving the classic entry. Omit for the local computer.

```yaml
Type: String
Parameter Sets: Classic
Aliases: ComputerName, Cn, ServerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Message
Message written to the classic event source. Accepts strings from the pipeline, or objects with Message, Id, EntryType, Category and AdditionalFields properties, and reuses one log connection.

```yaml
Type: String
Parameter Sets: Classic
Aliases: None
Possible values:

Required: True
Position: 3
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### -Payload
Ordered values for the compatibility surface. Prefer Data for custom providers.

```yaml
Type: Object[]
Parameter Sets: ByIdPayload
Aliases: None
Possible values:

Required: False
Position: 2
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProviderName
Name of a registered local manifest event provider.

```yaml
Type: String
Parameter Sets: ByIdPayload, ByIdData, ByNameData, Classic
Aliases: Source, Provider
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RelatedActivityId
Identifier of the activity that started this one, stored with a manifest event.

```yaml
Type: Guid
Parameter Sets: ByIdPayload, ByIdData, ByNameData
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Version
Event version. Required when the selected identity has multiple schema versions.

```yaml
Type: Byte
Parameter Sets: ByIdPayload, ByIdData, ByNameData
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

- `System.Collections.IDictionary`

## OUTPUTS

- `EventViewerX.ManifestEventWriteResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Write-EVXEvent.md)
- [New-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md)
- [Install-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md)
- [Uninstall-EVXProviderPackage](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md)
- [Test-EVXProviderDefinition](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md)
- [Custom provider guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md)
