---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Test-EVXCollector
## SYNOPSIS
Checks whether computers send their events to this collector, and says what is wrong when they do not.

Returns a row for each computer of the subscription, with its last event, its events per hour, the problem and what to do about it. On a busy collector, the newest 50,000 events are projected to an hour, and a computer that is not among them has no numbers. The collector has its own row when it has a problem, or when its log keeps events for less than a day. Get-EVXForwarding shows the same from the side of the computers. Nothing is changed.

## SYNTAX
### __AllParameterSets
```powershell
Test-EVXCollector [[-Name] <string[]>] [<CommonParameters>]
```

## DESCRIPTION
Checks whether computers send their events to this collector, and says what is wrong when they do not.

Returns a row for each computer of the subscription, with its last event, its events per hour, the problem and what to do about it. On a busy collector, the newest 50,000 events are projected to an hour, and a computer that is not among them has no numbers. The collector has its own row when it has a problem, or when its log keeps events for less than a day. Get-EVXForwarding shows the same from the side of the computers. Nothing is changed.

## EXAMPLES

### EXAMPLE 1
```powershell
Test-EVXCollector
```


### EXAMPLE 2
```powershell
Test-EVXCollector -Name DomainControllers | Where-Object State -ne Working | Format-List
```


## PARAMETERS

### -Name
Names of the subscriptions. Without them, all are checked.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: SubscriptionName
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `EventViewerX.EventForwardingCheckResult`

## RELATED LINKS

- None
