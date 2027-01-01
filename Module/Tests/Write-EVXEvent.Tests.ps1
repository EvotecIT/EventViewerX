Describe 'Write-EVXEvent classic writer' {
    It 'keeps the Write-EVXEntry Source migration syntax' {
        $Source = "EVXMigration$([guid]::NewGuid().ToString('N'))"

        {
            Write-EVXEntry `
                -LogName Application `
                -Source $Source `
                -EventId 1000 `
                -Message 'Migration preview' `
                -WhatIf
        } | Should -Not -Throw
        [EventViewerX.ClassicEventLogManager]::SourceExists(
            $Source,
            'Application') | Should -BeFalse
    }

    It 'throws terminating error with -ErrorAction Stop when write fails' {
        {
            Write-EVXEvent -LogName Application -ProviderName TestProvider `
                -Message 'Test message' -Id 1000 -Category 40000 -ErrorAction Stop
        } | Should -Throw
    }

    It 'writes a nonterminating ErrorRecord that honors ErrorVariable' {
        $CapturedErrors = @()
        Write-EVXEvent -LogName Application -ProviderName TestProvider `
            -Message 'Test message' -Id 1000 -Category 40000 `
            -ErrorAction SilentlyContinue -ErrorVariable +CapturedErrors

        $CapturedErrors.Count | Should -Be 1
        $CapturedErrors[0].FullyQualifiedErrorId |
            Should -Match 'EVXClassicEventWriteFailed'
    }

    It 'does not register a missing source during an ordinary write' {
        $Source = "EVXMissing$([guid]::NewGuid().ToString('N'))"

        {
            Write-EVXEvent `
                -LogName Application `
                -ProviderName $Source `
                -Message 'No implicit registration' `
                -Id 1000 `
                -ErrorAction Stop
        } | Should -Throw '*not registered*'
        [EventViewerX.ClassicEventLogManager]::SourceExists(
            $Source,
            'Application') | Should -BeFalse
    }

    It 'rejects an event with <Case> before it registers a source' -TestCases @(
        @{ Case = 'a wrong category'; Arguments = @{ Message = 'Invalid'; Category = 40000 }; Expected = '*Category must be*' }
        @{ Case = 'a long message'; Arguments = @{ Message = 'x' * 32767 }; Expected = '*32766 characters*' }
        @{ Case = 'a null character'; Arguments = @{ Message = "cut`0here" }; Expected = '*null character*' }
    ) {
        $Source = "EVXInvalid$([guid]::NewGuid().ToString('N'))"

        {
            Write-EVXEvent `
                -LogName Application `
                -ProviderName $Source `
                -Id 1000 `
                -CreateSource `
                -ErrorAction Stop `
                @Arguments
        } | Should -Throw $Expected
        [EventViewerX.ClassicEventLogManager]::SourceExists(
            $Source,
            'Application') | Should -BeFalse
    }

    It 'does not write or register under WhatIf' {
        $Source = "EVXWhatIf$([guid]::NewGuid().ToString('N'))"

        Write-EVXEvent `
            -LogName Application `
            -ProviderName $Source `
            -Message 'Preview only' `
            -Id 1000 `
            -CreateSource `
            -WhatIf

        [EventViewerX.ClassicEventLogManager]::SourceExists(
            $Source,
            'Application') | Should -BeFalse
    }
}

Describe 'Write-EVXEvent manifest provider writer' {
    It 'exports a thin schema-aware manifest writer' {
        $Command = Get-Command Write-EVXEvent

        $Command.CommandType | Should -Be 'Cmdlet'
        $Command.Parameters.Keys | Should -Contain 'ProviderName'
        $Command.Parameters.Keys | Should -Contain 'Id'
        $Command.Parameters.Keys | Should -Contain 'Version'
        $Command.Parameters.Keys | Should -Contain 'Payload'
        $Command.Parameters.Keys | Should -Contain 'WhatIf'
    }

    It 'validates payload count before writing' {
        {
            Write-EVXEvent `
                -ProviderName Microsoft-Windows-PowerShell `
                -Id 4100 `
                -Payload @('only-one') `
                -Confirm:$false `
                -ErrorAction Stop
        } | Should -Throw '*expects 3 payload value*'
    }

    It 'writes a registered event that both engines read identically' {
        $Marker = 'EVX-' + [guid]::NewGuid().ToString('N')
        $StartTime = (Get-Date).AddSeconds(-1)

        $Result = Write-EVXEvent `
            -ProviderName Microsoft-Windows-PowerShell `
            -Id 4100 `
            -Payload @('Context', $Marker, 'Payload') `
            -Confirm:$false `
            -ErrorAction Stop

        $EVXEvent = $null
        $WinEvent = $null
        $EVXFilter = New-EVXFilter `
            -ProviderName Microsoft-Windows-PowerShell `
            -EventId 4100 `
            -StartTime $StartTime
        foreach ($Attempt in 1..10) {
            $EVXEvent = Get-EVXEvent `
                -LogName Microsoft-Windows-PowerShell/Operational `
                -Filter $EVXFilter `
                -ReadMode Full `
                -MaxEvents 20 |
                Where-Object { $_.Data.Values -contains $Marker } |
                Select-Object -First 1
            $WinEvent = Get-WinEvent `
                -FilterHashtable @{
                    LogName = 'Microsoft-Windows-PowerShell/Operational'
                    ProviderName = 'Microsoft-Windows-PowerShell'
                    Id = 4100
                    StartTime = $StartTime
                } `
                -MaxEvents 20 `
                -ErrorAction SilentlyContinue |
                Where-Object { $_.Properties.Value -contains $Marker } |
                Select-Object -First 1
            if ($EVXEvent -and $WinEvent) {
                break
            }
            Start-Sleep -Milliseconds 100
        }

        $Result.Success | Should -BeTrue
        $Result.NativeStatus | Should -Be 0
        $Result.Definition.LogName |
            Should -Be 'Microsoft-Windows-PowerShell/Operational'
        $Result.Definition.PayloadFields.Name |
            Should -Be @('ContextInfo', 'UserData', 'Payload')
        $EVXEvent | Should -Not -BeNullOrEmpty
        $WinEvent | Should -Not -BeNullOrEmpty
        $EVXEvent.Data.Values |
            Should -Be $WinEvent.Properties.Value
    }
}

Describe 'Write-EVXEvent read-back from disposable logs' {
    BeforeDiscovery {
        $Principal = [Security.Principal.WindowsPrincipal]::new(
            [Security.Principal.WindowsIdentity]::GetCurrent())
        $IsElevated = $Principal.IsInRole(
            [Security.Principal.WindowsBuiltInRole]::Administrator)
    }

    It 'records piped strings and objects through one classic source' -Skip:(-not $IsElevated) {
        $LogName = 'EVX' + [guid]::NewGuid().ToString('N') + 'Piped'
        try {
            New-EVXLog -LogName $LogName -ProviderName $LogName -Confirm:$false | Out-Null

            'first', 'second' |
                Write-EVXEvent -LogName $LogName -ProviderName $LogName -Id 10 -ErrorAction Stop
            @(
                [pscustomobject]@{ Message = 'third'; Id = 11; EntryType = 'Error'; AdditionalFields = @('a', 'b') }
                [pscustomobject]@{ Message = 'fourth'; Id = 12 }
            ) | Write-EVXEvent -LogName $LogName -ProviderName $LogName -ErrorAction Stop

            $Events = @(Get-WinEvent -LogName $LogName -Oldest)
            $Events.Id | Should -Be @(10, 10, 11, 12)
            $Events.ForEach({ $_.Properties[0].Value }) |
                Should -Be @('first', 'second', 'third', 'fourth')
            $Events[2].Properties.Value | Should -Be @('third', 'a', 'b')
            # Values of one object do not carry over to the next.
            $Events.Level | Should -Be @(4, 4, 2, 4)
            $Events[3].Properties.Count | Should -Be 1
        } finally {
            if ([EventViewerX.ClassicEventLogManager]::LogExists($LogName)) {
                Remove-EVXLog -LogName $LogName -Confirm:$false | Out-Null
            }
        }
    }

    It 'stores cmdlet output with its original value' -Skip:(-not $IsElevated) {
        $ProviderName = 'EVX' + [guid]::NewGuid().ToString('N')
        $PackagePath = Join-Path $TestDrive "$ProviderName.evxprovider"
        $Installed = $false
        try {
            New-EVXProviderPackage -OutputPath $PackagePath -Confirm:$false -ErrorAction Stop -Definition @{
                ProviderName = $ProviderName
                ProviderGuid = [guid]::NewGuid()
                Version      = '1.0.0'
                Events       = @{
                    Name   = 'Stored'
                    Id     = 1
                    Fields = [ordered] @{
                        When   = 'DateTime'
                        Exists = 'Boolean'
                        Number = 'UInt32'
                        Bytes  = @{ Type = 'Binary'; Length = '3' }
                    }
                }
            } | Out-Null
            Install-EVXProviderPackage -Path $PackagePath -Confirm:$false -ErrorAction Stop | Out-Null
            $Installed = $true

            $Now = Get-Date
            $Data = @{
                When   = $Now
                Exists = Test-Path -LiteralPath $TestDrive
                Number = Write-Output 5
                Bytes  = @([byte] 1, [byte] 2, [byte] 3)
            }
            Write-EVXEvent -ProviderName $ProviderName -EventName Stored -Data $Data -ErrorAction Stop | Out-Null
            $Data | Write-EVXEvent -ProviderName $ProviderName -EventName Stored -ErrorAction Stop | Out-Null
            Write-EVXEvent -ProviderName $ProviderName -Id 1 -ErrorAction Stop `
                -Payload $Data.When, $Data.Exists, $Data.Number, $Data.Bytes | Out-Null

            foreach ($Attempt in 1..50) {
                $Events = @(Get-WinEvent -LogName "$ProviderName/Operational" -ErrorAction SilentlyContinue)
                if ($Events.Count -ge 3) { break }
                Start-Sleep -Milliseconds 100
            }
            $Events.Count | Should -Be 3
            foreach ($Record in $Events) {
                $Record.Properties[0].Value.ToUniversalTime().Ticks | Should -Be $Now.ToUniversalTime().Ticks
                $Record.Properties[1].Value | Should -BeTrue
                $Record.Properties[2].Value | Should -Be 5
                $Record.Properties[3].Value | Should -Be @(1, 2, 3)
            }
        } finally {
            if ($Installed) {
                Uninstall-EVXProviderPackage -ProviderName $ProviderName -RemoveFiles -Confirm:$false | Out-Null
            }
        }
    }

    It 'returns activity identifiers and warns once when the channel is disabled' -Skip:(-not $IsElevated) {
        $ProviderName = 'EVX' + [guid]::NewGuid().ToString('N')
        $PackagePath = Join-Path $TestDrive "$ProviderName.evxprovider"
        $Installed = $false
        try {
            New-EVXProviderPackage -OutputPath $PackagePath -Confirm:$false -ErrorAction Stop -Definition @{
                ProviderName = $ProviderName
                ProviderGuid = [guid]::NewGuid()
                Version      = '1.0.0'
                Channels     = @(
                    @{ Id = 'Operational'; Name = "$ProviderName/Operational"; Type = 'Operational'; Enabled = $true }
                    @{ Id = 'Disabled'; Name = "$ProviderName/Disabled"; Type = 'Operational'; Enabled = $false }
                )
                Events       = @(
                    @{ Name = 'Recorded'; Id = 1; Channel = 'Operational'; Message = '{Name}'; Fields = @{ Name = 'String' } }
                    @{ Name = 'Lost'; Id = 2; Channel = 'Disabled'; Message = '{Name}'; Fields = @{ Name = 'String' } }
                )
            } | Out-Null
            Install-EVXProviderPackage -Path $PackagePath -Confirm:$false -ErrorAction Stop | Out-Null
            $Installed = $true

            $Activity = [guid]::NewGuid()
            $Related = [guid]::NewGuid()
            $Result = Write-EVXEvent -ProviderName $ProviderName -EventName Recorded -Data @{ Name = 'one' } `
                -ActivityId $Activity -RelatedActivityId $Related -WarningVariable RecordedWarning -ErrorAction Stop
            $Result.HasListener | Should -BeTrue
            $RecordedWarning | Should -BeNullOrEmpty
            Write-EVXEvent -ProviderName $ProviderName -Id 1 -Payload 'two' `
                -ActivityId $Activity -RelatedActivityId $Related -ErrorAction Stop | Out-Null

            foreach ($Attempt in 1..50) {
                $Events = @(Get-EVXEvent -LogName "$ProviderName/Operational" -ReadMode Full -ErrorAction SilentlyContinue)
                if ($Events.Count -ge 2) { break }
                Start-Sleep -Milliseconds 100
            }
            $Events.Count | Should -Be 2
            $Events.ActivityId | Should -Be @($Activity, $Activity)
            $Events.RelatedActivityId | Should -Be @($Related, $Related)

            $Lost = @{ Name = 'a' }, @{ Name = 'b' } |
                Write-EVXEvent -ProviderName $ProviderName -EventName Lost `
                    -WarningVariable LostWarning -WarningAction SilentlyContinue -ErrorAction Stop
            $Lost.Success | Should -Be @($true, $true)
            $Lost.HasListener | Should -Be @($false, $false)
            @($LostWarning).Count | Should -Be 1
            [string] $LostWarning[0] | Should -BeLike "*$ProviderName/Disabled*"

            # A stopping warning still leaves the result of the accepted write.
            $Accepted = $null
            try {
                Write-EVXEvent -ProviderName $ProviderName -EventName Lost -Data @{ Name = 'c' } `
                    -OutVariable Accepted -WarningAction Stop | Out-Null
                $Stopped = $false
            } catch {
                $Stopped = $true
            }
            $Stopped | Should -BeTrue
            @($Accepted).Count | Should -Be 1
            $Accepted[0].Success | Should -BeTrue
        } finally {
            if ($Installed) {
                Uninstall-EVXProviderPackage -ProviderName $ProviderName -RemoveFiles -Confirm:$false | Out-Null
            }
        }
    }
}
