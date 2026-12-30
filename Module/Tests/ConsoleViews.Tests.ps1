Describe 'console views' {
    BeforeAll {
        $script:Shell = (Get-Process -Id $PID).Path
        $script:Manifest = (Resolve-Path (Join-Path $PSScriptRoot '..\PSEventViewer.psd1')).Path
        $script:LogPath = (Resolve-Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx')).Path
        $script:SignInPath = (Resolve-Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\ForwardedEvents-Literal-Sanitized.evtx')).Path
        $script:Library = Split-Path (Get-Command Get-EVXEvent).ImplementingType.Assembly.Location
    }

    It 'shows a table at the prompt and standard formatting in a pipeline' {
        # Views appear only for commands typed in a real console, so the test types them in one.
        if (-not ('ConsoleMonster.Sessions.SessionRecorder' -as [type])) {
            Add-Type -Path (Join-Path $script:Library 'ConsoleMonster.dll')
        }
        $Startup = Join-Path $TestDrive 'startup.ps1'
        Set-Content -LiteralPath $Startup -Value @"
Import-Module '$script:Manifest' 3>`$null
Remove-Module PSReadLine -ErrorAction SilentlyContinue
`$global:Step = 0
function global:prompt { "STEP `$((++`$global:Step))>" }
Clear-Host
"@
        $Options = [ConsoleMonster.Sessions.SessionRecordingOptions]::new()
        $Options.RecordingPath = Join-Path $TestDrive 'console.cast'
        $Options.Shell = $script:Shell
        $Options.Width = 140
        $Options.Height = 50
        $Options.SessionTimeout = [timespan]::FromMinutes(3)
        $Options.RespondToCursorQueries = $true
        foreach ($Argument in '-NoLogo', '-NoProfile', '-NoExit', '-ExecutionPolicy', 'Bypass', '-File', $Startup) {
            $Options.Arguments.Add($Argument)
        }
        # Build servers set these, and the views stay off when they are present.
        foreach ($Name in 'CI', 'TF_BUILD', 'GITHUB_ACTIONS', 'GITLAB_CI', 'CODEX_CI', 'TERM_PROGRAM', 'CONSOLEMONSTER_DEFAULT_VIEWS') {
            $Options.Environment[$Name] = $null
        }
        $Commands = @(
            "Get-EVXEvent -Path '$script:LogPath' -MaxEvents 3"
            "Get-EVXEvent -Path '$script:LogPath' -MaxEvents 3 | Format-List RecordId"
            "Get-EVXEvent -Type ADUserLogonFailed -Path '$script:SignInPath'"
            'Watch-EVXEvent -LogName System -EventId 65000 -TimeOut 00:00:02'
            '$Seen = Watch-EVXEvent -LogName System -EventId 65000 -TimeOut 00:00:01; "seen $(@($Seen).Count)"'
            'Test-EVXDetectionPack'
            '$Tests = Test-EVXDetectionPack; "tests $($Tests[0].GetType().Name)"'
            'Get-EVXDetectionPack'
            'Start-EVXWatcher -LogName System -EventId 65000 -Name Quiet -Action { }'
            'exit'
        )
        $Session = [ConsoleMonster.Sessions.SessionRecorder]::Start($Options, $null)
        try {
            for ($Index = 0; $Index -lt $Commands.Count; $Index++) {
                $Session.WaitForOutput("STEP $($Index + 1)>", [timespan]::FromMinutes(1))
                $Session.SendInputAfter([timespan]::FromMilliseconds(200), "$($Commands[$Index])`r")
            }
            $Deadline = [datetime]::UtcNow.AddSeconds(30)
            while (-not $Session.HasExited -and [datetime]::UtcNow -lt $Deadline) { Start-Sleep -Milliseconds 100 }
        } finally {
            $Session.Dispose()
        }
        $Text = [ConsoleMonster.Sessions.SessionRecording]::Read($Options.RecordingPath).ToText()
        $Parts = $Text -split 'STEP \d+>'

        $Parts[1] | Should -Match 'Events · 3 events · DESKTOP-ACME7KP'
        $Parts[1] | Should -Match '2020-05-31 .+ 7040 +Service Control Manager'
        $Parts[1] | Should -Not -Match 'MessageRenderStatus'
        $Parts[2] | Should -Match 'RecordId : 4108'
        $Parts[3] | Should -Match 'Reason +Unknown user name or bad password'
        $Parts[3] | Should -Not -Match '(?m)^When +ObjectAffected'
        # The live screen closes and leaves its summary. A variable gets objects and no screen.
        $Parts[4] | Should -Match "No events from $env:COMPUTERNAME since"
        $Parts[5] | Should -Match 'seen 0'
        $Parts[5] | Should -Not -Match 'No events from'
        # The verdict of all results stands above the ones that need attention, here none.
        $Parts[6] | Should -Match 'Pack tests · \d+ tests .+ \d+ passed'
        $Parts[6] | Should -Not -Match 'Boundary'
        $Parts[7] | Should -Match '(?m)^tests EventDetectionFixtureResult'
        $Parts[7] | Should -Not -Match 'passed'
        # A pack has its rules and a watcher its session, so both count as one small record in a view.
        $Parts[8] | Should -Match 'Detection packs? · \d+'
        # The typed command names the watcher too, so only what follows it counts. The table of PowerShell has no title.
        $Watcher = ($Parts[9] -split '-Action \{ \}', 2)[1]
        $Watcher | Should -Match '(?m)^\W*Watcher\b'
        $Watcher | Should -Match 'Quiet'
    }

    It 'prints one line per event when the output is redirected' {
        $Script = @"
`$env:CONSOLEMONSTER_DEFAULT_VIEWS = `$null
Import-Module '$script:Manifest' -ErrorAction Stop 3>`$null
Get-EVXEvent -Path '$script:LogPath' -MaxEvents 3
"@
        $Encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Script))
        $Output = & $script:Shell -NoProfile -NonInteractive -ExecutionPolicy Bypass -OutputFormat Text -EncodedCommand $Encoded | Out-String
        $Output = $Output -replace "$([char] 27)\[[\d;]*m"

        $Lines = @($Output -split '\r?\n' | Where-Object { $_.Trim() })
        $Lines | Should -HaveCount 5
        $Lines[0] | Should -Match '^TimeCreated +Id +LevelDisplayName +MachineName +MessageSubject'
        $Lines[2] | Should -Match '^2020-05-31 \d\d:\d\d:\d\d +7040 +\S+ +DESKTOP-ACME7KP +The start type'
    }

    It 'shows typed records with the columns of their type in a pipeline' {
        $Failed = Get-EVXEvent -Type ADUserLogonFailed -Path $script:SignInPath
        $Other = [EventViewerX.Rules.ActiveDirectory.ADUserLogon]::new($Failed.SourceEvent)

        $Table = $Failed | Out-String -Width 200
        $Mixed = $Failed, $Other | Out-String -Width 200
        $All = $Failed | Format-List * | Out-String -Width 200

        $Table | Should -Match 'When +ObjectAffected +ProcessName +IpAddress +Who +FailureReason +Computer'
        # The time of some cultures does not fit in the column.
        $Table | Should -Match '(?m)^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d '
        # PowerShell uses one table for a result and lists every other type below it.
        $Mixed | Should -Match '(?m)^LogonType +: '
        $Mixed | Should -Not -Match 'MatchPriority'
        $All | Should -Match 'MatchPriority'
    }

    It 'shows the answer of <Command> in a pipeline' -TestCases @(
        @{ Command = 'Get-EVXLog -LogName System'; Expected = '(?m)^System +Enabled +\d+ .+ \d{4}-\d\d-\d\d \d\d:\d\d:\d\d' }
        @{ Command = 'Test-EVXLog -LogName NoSuchLog'; Expected = '(?m)^NoSuchLog +Log not found' }
        @{ Command = 'Get-EVXDetectionPack'; Expected = '(?m)^eventviewerx\.governance +[\d.]+ +\d+ +MIT +Not signed' }
        @{ Command = 'Test-EVXDetectionPack'; Expected = '(?m)^Passed +EVX-' }
        @{ Command = 'Get-EVXDetectionCoverage'; Expected = '(?m)^PackId +: eventviewerx\.governance' }
        @{ Command = 'Get-EVXRequirement -Type ADUserLogonFailed'; Expected = '(?m)^ADUserLogonFailed +Security +Audit Logon \(failure\)' }
        @{ Command = 'Get-EVXAnalysisContract -Kind Finding'; Expected = '(?m)^Finding +1 +https://.+finding\.schema\.json' }
        @{ Command = 'Get-EVXEvent -LogName System -EventId 65000 -Explain'; Expected = '(?m)^Sources +: System \| .+EventID=65000' }
        @{ Command = 'Get-EVXEvent -Type ADUserLogonFailed -Describe'; Expected = '(?m)^Fields +: Status, SubStatus' }
        @{ Command = 'Get-EVXTarget'; Expected = '(?m)^Result +: Complete' }
    ) {
        param($Command, $Expected)

        & ([scriptblock]::Create($Command)) | Out-String -Width 160 | Should -Match $Expected
    }
}
