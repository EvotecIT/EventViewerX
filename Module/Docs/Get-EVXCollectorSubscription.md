---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXCollectorSubscription
## SYNOPSIS
Lists the event subscriptions of a Windows Event Collector.

## SYNTAX
### Subscriptions (Default)
```powershell
Get-EVXCollectorSubscription [[-Name] <string[]>] [-MachineName <string[]>] [-EnabledOnly] [-IncludeRuntimeStatus] [-IncludeSourceAuthorization] [<CommonParameters>]
```

### Readiness
```powershell
Get-EVXCollectorSubscription -Readiness [<CommonParameters>]
```

## DESCRIPTION
Shows the settings, the query and the state of each subscription, on this computer or on another one. Remote access uses the Windows identity of the caller. Use Test-EVXCollector to see whether the computers really send events.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXCollectorSubscription -EnabledOnly
```

Returns only enabled subscriptions from the local collector.

### EXAMPLE 2
```powershell
Get-EVXCollectorSubscription -Name '*Domain Controllers*' -MachineName WEC01
```

Reads the subscriptions through the Remote Registry service, with the identity of the current user.

### EXAMPLE 3
```powershell
Get-EVXCollectorSubscription -Readiness
```

Reports the WEC service, WinRM listener, ForwardedEvents channel, elevation, and actionable readiness issues.

### EXAMPLE 4
```powershell
Get-EVXCollectorSubscription -Name 'Domain controller authentication' -IncludeRuntimeStatus
```

Adds processed-event counters, source heartbeat timestamps, and native Windows errors to the local snapshot.

### EXAMPLE 5
```powershell
Get-EVXCollectorSubscription -Name 'Domain controller authentication' -IncludeSourceAuthorization
```

Reads the local collector's authoritative subscription XML and adds the domain-computer DACL and raw certificate subject policy. This does not calculate effective authorization.

## PARAMETERS

### -EnabledOnly
Returns only enabled subscriptions.

```yaml
Type: SwitchParameter
Parameter Sets: Subscriptions
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IncludeRuntimeStatus
Includes current per-source runtime state and Windows error details. Runtime status is local-only.

```yaml
Type: SwitchParameter
Parameter Sets: Subscriptions
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IncludeSourceAuthorization
Reads domain-computer and non-domain certificate source authorization from the local collector's authoritative subscription configuration.

```yaml
Type: SwitchParameter
Parameter Sets: Subscriptions
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MachineName
Collector computers. Omit for the local computer.

```yaml
Type: String[]
Parameter Sets: Subscriptions
Aliases: ComputerName, Cn, ServerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -Name
Subscription names or wildcard patterns.

```yaml
Type: String[]
Parameter Sets: Subscriptions
Aliases: None
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Readiness
Returns local WEC, WinRM listener, and ForwardedEvents readiness instead of subscription inventory.

```yaml
Type: SwitchParameter
Parameter Sets: Readiness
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

- `EventViewerX.CollectorSubscriptionSnapshot`
- `EventViewerX.CollectorReadinessStatus`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXCollectorSubscription.md)
- [New-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXCollectorSubscription.md)
- [Set-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXCollectorSubscription.md)
- [Enable-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXCollectorSubscription.md)
- [Disable-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Disable-EVXCollectorSubscription.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)
