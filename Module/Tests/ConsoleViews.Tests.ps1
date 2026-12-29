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
        $Parts = $Text -split 'STEP \d>'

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
    }

    It 'keeps the standard formatting when the output is redirected' {
        $Script = @"
`$env:CONSOLEMONSTER_DEFAULT_VIEWS = `$null
Import-Module '$script:Manifest' -ErrorAction Stop 3>`$null
Get-EVXEvent -Path '$script:LogPath' -MaxEvents 1
"@
        $Encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Script))
        $Output = & $script:Shell -NoProfile -NonInteractive -ExecutionPolicy Bypass -OutputFormat Text -EncodedCommand $Encoded | Out-String
        $Output = $Output -replace "$([char] 27)\[[\d;]*m"

        $Output | Should -Match '(?m)^RecordId\s+: 4108'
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
}
