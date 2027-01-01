Describe 'evx portable host' {
    BeforeAll {
        $cliCandidates = @(
            $env:EVX_CLI_PATH
            (Join-Path $PSScriptRoot '..\..\Sources\EventViewerX.Cli\bin\Release\net10.0\evx.exe')
            (Join-Path $PSScriptRoot '..\..\Sources\EventViewerX.Cli\bin\Debug\net10.0\evx.exe')
        ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
        $script:CliPath = $cliCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (-not $script:CliPath) {
            throw 'Build EventViewerX.Cli for net10.0 or set EVX_CLI_PATH before running CLI tests.'
        }
        $cliDirectory = Split-Path -Parent $script:CliPath
        if (-not ('EventViewerX.EventType' -as [type])) {
            Add-Type -Path (Join-Path $cliDirectory 'EventViewerX.dll')
        }
        if (-not ('EventViewerX.Reporting.EventReportRow' -as [type])) {
            Add-Type -Path (Join-Path $cliDirectory 'EventViewerX.Reporting.dll')
        }
        if (-not ('EventViewerX.Storage.EventStore' -as [type])) {
            Add-Type -Path (Join-Path $cliDirectory 'EventViewerX.Storage.dll')
        }
        $script:FixturePath = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
        $script:TruncatedFixturePath = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples-Truncated.evtx'
        $script:MailProfilesPath = Join-Path $PSScriptRoot '..\..\Tests\Fixtures\MailProfiles.json'
    }

    It 'preserves diagnostic input when the checkpoint is its <Alias> alias' -TestCases @(
        @{ Alias = 'direct' }
        @{ Alias = 'relative' }
        @{ Alias = 'Windows casing' }
        @{ Alias = 'hard link' }
    ) {
        param($Alias)
        if ($Alias -eq 'Windows casing' -and $env:OS -ne 'Windows_NT') {
            Set-ItResult -Skipped -Because 'Windows filesystem casing contract'
            return
        }
        $InputPath = Join-Path -Path $TestDrive -ChildPath 'diagnostic.json'
        [System.IO.File]::WriteAllText($InputPath, "{}`n", (New-Object -TypeName System.Text.UTF8Encoding -ArgumentList $false))
        $OriginalHash = (Get-FileHash -LiteralPath $InputPath -Algorithm SHA256).Hash
        $CheckpointPath = $InputPath
        if ($Alias -eq 'relative') { $CheckpointPath = '.\diagnostic.json' }
        if ($Alias -eq 'Windows casing') { $CheckpointPath = $InputPath.ToUpperInvariant() }
        if ($Alias -eq 'hard link') {
            $CheckpointPath = Join-Path $TestDrive 'diagnostic-alias.json'
            New-Item -ItemType HardLink -Path $CheckpointPath -Target $InputPath | Out-Null
        }
        $PreviousErrorActionPreference = $ErrorActionPreference
        Push-Location -LiteralPath $TestDrive
        try {
            # Windows PowerShell 5.1 surfaces redirected native stderr as error records.
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath diagnostics read --path $InputPath --checkpoint $CheckpointPath 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
            Pop-Location
        }
        $ExitCode | Should -Be 1
        ($Output -join "`n") | Should -Match '--checkpoint cannot write to'
        (Get-FileHash -LiteralPath $InputPath -Algorithm SHA256).Hash | Should -Be $OriginalHash
    }

    It 'resumes diagnostics with a distinct checkpoint without replaying accepted records' {
        $InputPath = Join-Path -Path $TestDrive -ChildPath 'diagnostic.log'
        $CheckpointPath = Join-Path -Path $TestDrive -ChildPath 'checkpoint.json'
        [System.IO.File]::WriteAllText($InputPath, "one`ntwo`n", (New-Object -TypeName System.Text.UTF8Encoding -ArgumentList $false))
        $OriginalHash = (Get-FileHash -LiteralPath $InputPath -Algorithm SHA256).Hash
        $First = & $script:CliPath diagnostics read --path $InputPath --checkpoint $CheckpointPath --max-records 1 | ConvertFrom-Json
        $LASTEXITCODE | Should -Be 0
        $Second = & $script:CliPath diagnostics read --path $InputPath --checkpoint $CheckpointPath --max-records 1 | ConvertFrom-Json
        $LASTEXITCODE | Should -Be 0
        $First.Records | Should -HaveCount 1
        $Second.Records | Should -HaveCount 1
        $First.Records[0].Message | Should -Be 'one'
        $Second.Records[0].Message | Should -Be 'two'
        $Second.Checkpoint.Generation | Should -Be $First.Checkpoint.Generation
        (Get-FileHash -LiteralPath $InputPath -Algorithm SHA256).Hash | Should -Be $OriginalHash
    }

    It 'reports its package version consistently' {
        [array] $VersionOutput = & $script:CliPath --version
        [int] $VersionExitCode = $LASTEXITCODE
        [array] $HelpOutput = & $script:CliPath --help
        [int] $HelpExitCode = $LASTEXITCODE
        [string] $Version = ($VersionOutput -join "`n").Trim()

        $VersionExitCode | Should -Be 0
        $HelpExitCode | Should -Be 0
        $Version | Should -Match '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$'
        ($HelpOutput -join "`n") | Should -Match ([regex]::Escape("EventViewerX $Version"))
    }

    It 'ships the complete built-in type catalog' {
        $Definitions = @(& $script:CliPath types | ForEach-Object { $_ | ConvertFrom-Json })

        $LASTEXITCODE | Should -Be 0
        $Definitions.Count | Should -Be ([Enum]::GetValues([EventViewerX.EventType]).Count)
        @($Definitions | Where-Object { -not $_.IsComposite }).Count | Should -Be 163
        @($Definitions | Where-Object IsComposite).Count | Should -Be 14
        $Definitions.Name | Should -Contain 'GroupPolicyDirectoryAudit'
        $Definitions.Name | Should -Contain 'KerberosKdcRc4Audit'
        $Definitions.Name | Should -Contain 'AuthenticationHealth'
        $Definitions.Name | Should -Contain 'DefenderSecurity'
    }

    It 'queries offline files without PowerShell module startup' {
        $Rows = @(& $script:CliPath query --path $script:FixturePath --max 3 |
                ForEach-Object { $_ | ConvertFrom-Json })

        $LASTEXITCODE | Should -Be 0
        $Rows.Count | Should -Be 3
        $Rows[0].Type | Should -Be 'Generic'
        $Rows[0].SourceLog | Should -Be 'System'
        $Rows[0].Message | Should -Not -BeNullOrEmpty
    }

    It 'emits canonical aliases and normalization evidence in query JSON' {
        $Row = & $script:CliPath query --path $script:FixturePath --max 1 |
            ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Row.ProviderName | Should -Be $Row.Provider
        $Row.TypeName | Should -Be $Row.Type
        $Row._EventViewerX.Normalization | Should -Not -BeNullOrEmpty
    }

    It 'streams stored query JSONL and reports bounded Kerberos evidence' {
        $StorePath = Join-Path $TestDrive 'stream-and-impact.db'
        $null = & $script:CliPath query --path $script:FixturePath --max 3 --write-store $StorePath
        $LASTEXITCODE | Should -Be 0

        $Streamed = @(& $script:CliPath query --store $StorePath --stream --max 2 |
                ForEach-Object { $_ | ConvertFrom-Json })
        $LASTEXITCODE | Should -Be 0
        $Snapshot = @(& $script:CliPath query --store $StorePath --max 2 |
                ForEach-Object { $_ | ConvertFrom-Json })
        $LASTEXITCODE | Should -Be 0
        $Streamed.Count | Should -Be 2
        $Streamed.RecordId | Should -Be $Snapshot.RecordId
        $Streamed[0]._EventViewerX.Normalization | Should -Not -BeNullOrEmpty

        $Impact = & $script:CliPath kerberos-impact --store $StorePath | ConvertFrom-Json
        $LASTEXITCODE | Should -Be 0
        $Impact.EventsObserved | Should -Be 0
        $Impact.SelectedWindowComplete | Should -BeTrue
        $Impact.CoverageStatement | Should -Match 'every domain controller'
    }

    It 'renders HTML and Excel from one query and composes a Mailozaurr delivery' {
        $HtmlPath = Join-Path $TestDrive 'events.html'
        $ExcelPath = Join-Path $TestDrive 'events.xlsx'
        $EmailPath = Join-Path $TestDrive 'events-email.html'
        $Output = @(& $script:CliPath report `
                --path $script:FixturePath `
                --max 3 `
                --html $HtmlPath `
                --excel $ExcelPath `
                --email-html $EmailPath `
                --mail-profile event-smtp `
                --mail-profile-store $script:MailProfilesPath `
                --mail-to operator@example.test `
                --mail-dry-run)

        $LASTEXITCODE | Should -Be 0
        Test-Path -LiteralPath $HtmlPath | Should -BeTrue
        (Get-Content -LiteralPath $HtmlPath -Raw) | Should -Match 'EventViewerX'
        Test-Path -LiteralPath $ExcelPath | Should -BeTrue
        Test-Path -LiteralPath $EmailPath | Should -BeTrue
        $Delivery = $Output[-1] | ConvertFrom-Json
        $Delivery.DryRun | Should -BeTrue
        $Delivery.Delivered | Should -BeFalse
        $Delivery.ProfileId | Should -Be 'event-smtp'
        $Delivery.ProfileKind | Should -Be 'Smtp'
    }

    It 'dry-runs a Mailozaurr <Kind> profile without delivery' -TestCases @(
        @{ Kind = 'event-smtp'; ExpectedKind = 'Smtp' }
        @{ Kind = 'event-graph'; ExpectedKind = 'Graph' }
    ) {
        param([string] $Kind, [string] $ExpectedKind)

        $EmailPath = Join-Path $TestDrive "$Kind.html"

        $Output = @(& $script:CliPath report `
                --path $script:FixturePath `
                --max 1 `
                --email-html $EmailPath `
                --mail-profile $Kind `
                --mail-profile-store $script:MailProfilesPath `
                --mail-to operator@example.test `
                --mail-dry-run)

        $LASTEXITCODE | Should -Be 0
        $Delivery = $Output[-1] | ConvertFrom-Json
        $Delivery.DryRun | Should -BeTrue
        $Delivery.Delivered | Should -BeFalse
        $Delivery.ProfileId | Should -Be $Kind
        $Delivery.ProfileKind | Should -Be $ExpectedKind
    }

    It 'protects the implicit Mailozaurr profile store from report output' {
        $ProfileDirectory = Join-Path $TestDrive 'mail-profiles-report'
        New-Item -ItemType Directory -Path $ProfileDirectory | Out-Null
        $ProfilePath = Join-Path $ProfileDirectory 'profiles.json'
        Copy-Item -LiteralPath $script:MailProfilesPath -Destination $ProfilePath
        $BeforeHash = (Get-FileHash -LiteralPath $ProfilePath -Algorithm SHA256).Hash
        $PreviousProfileDirectory = $env:MAILOZAURR_PROFILE_DIRECTORY
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $env:MAILOZAURR_PROFILE_DIRECTORY = $ProfileDirectory
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath report --path $script:FixturePath `
                    --email-html $ProfilePath --mail-profile event-smtp `
                    --mail-to operator@example.test --mail-dry-run 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $env:MAILOZAURR_PROFILE_DIRECTORY = $PreviousProfileDirectory
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $ExitCode | Should -Be 1
        ($Output | Out-String) | Should -Match '--email-html cannot write to'
        (Get-FileHash -LiteralPath $ProfilePath -Algorithm SHA256).Hash | Should -Be $BeforeHash
    }

    It 'protects the implicit Mailozaurr profile store from watch JSONL output' {
        $ProfileDirectory = Join-Path $TestDrive 'mail-profiles-watch'
        New-Item -ItemType Directory -Path $ProfileDirectory | Out-Null
        $ProfilePath = Join-Path $ProfileDirectory 'profiles.json'
        Copy-Item -LiteralPath $script:MailProfilesPath -Destination $ProfilePath
        $BeforeHash = (Get-FileHash -LiteralPath $ProfilePath -Algorithm SHA256).Hash
        $PreviousProfileDirectory = $env:MAILOZAURR_PROFILE_DIRECTORY
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $env:MAILOZAURR_PROFILE_DIRECTORY = $ProfileDirectory
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath watch --type OSStartup `
                    --jsonl $ProfilePath --mail-profile event-smtp `
                    --mail-to operator@example.test --mail-dry-run --timeout 00:00:01 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $env:MAILOZAURR_PROFILE_DIRECTORY = $PreviousProfileDirectory
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $ExitCode | Should -Be 1
        ($Output | Out-String) | Should -Match '--jsonl cannot write to'
        (Get-FileHash -LiteralPath $ProfilePath -Algorithm SHA256).Hash | Should -Be $BeforeHash
    }

    It 'protects a Mailozaurr profile store reached through a directory link' {
        $ProfileDirectory = Join-Path $TestDrive 'mail-profiles-linked'
        $AliasDirectory = Join-Path $TestDrive 'mail-profiles-alias'
        New-Item -ItemType Directory -Path $ProfileDirectory | Out-Null
        $ProfilePath = Join-Path $ProfileDirectory 'profiles.json'
        Copy-Item -LiteralPath $script:MailProfilesPath -Destination $ProfilePath
        if ($env:OS -eq 'Windows_NT') {
            New-Item -ItemType Junction -Path $AliasDirectory -Target $ProfileDirectory | Out-Null
        } else {
            New-Item -ItemType SymbolicLink -Path $AliasDirectory -Target $ProfileDirectory | Out-Null
        }
        $BeforeHash = (Get-FileHash -LiteralPath $ProfilePath -Algorithm SHA256).Hash
        $PreviousProfileDirectory = $env:MAILOZAURR_PROFILE_DIRECTORY
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $env:MAILOZAURR_PROFILE_DIRECTORY = $ProfileDirectory
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath watch --type OSStartup `
                    --jsonl (Join-Path $AliasDirectory 'profiles.json') `
                    --mail-profile event-smtp --mail-to operator@example.test `
                    --mail-dry-run --timeout 00:00:01 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $env:MAILOZAURR_PROFILE_DIRECTORY = $PreviousProfileDirectory
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $ExitCode | Should -Be 1
        ($Output | Out-String) | Should -Match '--jsonl cannot write to'
        (Get-FileHash -LiteralPath $ProfilePath -Algorithm SHA256).Hash | Should -Be $BeforeHash
    }

    It 'protects the implicit Mailozaurr secret store from watch JSONL output' {
        $SecretDirectory = Join-Path $TestDrive 'mail-secrets-watch'
        New-Item -ItemType Directory -Path $SecretDirectory | Out-Null
        $SecretPath = Join-Path $SecretDirectory 'profile-secrets.json'
        [System.IO.File]::WriteAllText($SecretPath, '{"protected":"synthetic"}')
        $BeforeHash = (Get-FileHash -LiteralPath $SecretPath -Algorithm SHA256).Hash
        $PreviousSecretDirectory = $env:MAILOZAURR_SECRET_DIRECTORY
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $env:MAILOZAURR_SECRET_DIRECTORY = $SecretDirectory
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath watch --type OSStartup `
                    --jsonl $SecretPath --mail-profile event-smtp `
                    --mail-profile-store $script:MailProfilesPath `
                    --mail-to operator@example.test --mail-dry-run --timeout 00:00:01 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $env:MAILOZAURR_SECRET_DIRECTORY = $PreviousSecretDirectory
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $ExitCode | Should -Be 1
        ($Output | Out-String) | Should -Match '--jsonl cannot write to'
        (Get-FileHash -LiteralPath $SecretPath -Algorithm SHA256).Hash | Should -Be $BeforeHash
    }

    It 'protects a Mailozaurr profile store from a hard-linked <Command> output' -TestCases @(
        @{ Command = 'watch' }
        @{ Command = 'report' }
    ) {
        param([string] $Command)
        $ProfileDirectory = Join-Path $TestDrive "mail-profiles-hardlink-$Command"
        New-Item -ItemType Directory -Path $ProfileDirectory | Out-Null
        $ProfilePath = Join-Path $ProfileDirectory 'profiles.json'
        Copy-Item -LiteralPath $script:MailProfilesPath -Destination $ProfilePath
        $AliasPath = Join-Path $TestDrive "mail-profile-alias-$Command.json"
        New-Item -ItemType HardLink -Path $AliasPath -Target $ProfilePath | Out-Null
        $BeforeHash = (Get-FileHash -LiteralPath $ProfilePath -Algorithm SHA256).Hash
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            if ($Command -eq 'watch') {
                $Output = @(& $script:CliPath watch --type OSStartup --jsonl $AliasPath `
                        --mail-profile event-smtp --mail-profile-store $ProfilePath `
                        --mail-to operator@example.test --mail-dry-run --timeout 00:00:01 2>&1)
            } else {
                $Output = @(& $script:CliPath report --path $script:FixturePath --email-html $AliasPath `
                        --mail-profile event-smtp --mail-profile-store $ProfilePath `
                        --mail-to operator@example.test --mail-dry-run 2>&1)
            }
            $ExitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }
        $ExitCode | Should -Be 1
        ($Output | Out-String) | Should -Match 'cannot write to'
        (Get-FileHash -LiteralPath $ProfilePath -Algorithm SHA256).Hash | Should -Be $BeforeHash
    }

    It 'preserves a query input when its summary output is a hard link' {
        $InputPath = Join-Path $TestDrive 'query-hardlink.evtx'
        Copy-Item -LiteralPath $script:FixturePath -Destination $InputPath
        $SummaryPath = Join-Path $TestDrive 'query-summary.json'
        New-Item -ItemType HardLink -Path $SummaryPath -Target $InputPath | Out-Null
        $BeforeHash = (Get-FileHash -LiteralPath $InputPath -Algorithm SHA256).Hash
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath query --path $InputPath --max 1 --summary-file $SummaryPath 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }
        $ExitCode | Should -Be 1
        ($Output | Out-String) | Should -Match '--summary-file cannot write to'
        (Get-FileHash -LiteralPath $InputPath -Algorithm SHA256).Hash | Should -Be $BeforeHash
    }

    It 'writes a query summary to an existing writable <PathKind> file without read-data permission' -TestCases @(
        @{ PathKind = 'ordinary' }
        @{ PathKind = 'extended-length' }
    ) {
        param($PathKind)
        if ($env:OS -ne 'Windows_NT') {
            Set-ItResult -Skipped -Because 'Windows file access contract'
            return
        }
        $Directory = $TestDrive
        if ($PathKind -eq 'extended-length') {
            $Directory = Join-Path $TestDrive ('nested-' + ('x' * 120))
            $Directory = Join-Path $Directory ('nested-' + ('y' * 120))
            [System.IO.Directory]::CreateDirectory($Directory) | Out-Null
        }
        $SummaryPath = Join-Path $Directory 'write-only-summary.json'
        [System.IO.File]::WriteAllText($SummaryPath, 'previous summary')
        $OriginalAcl = Get-Acl -LiteralPath $SummaryPath
        $RestrictedAcl = Get-Acl -LiteralPath $SummaryPath
        $Identity = [System.Security.Principal.WindowsIdentity]::GetCurrent().User
        $Rule = New-Object -TypeName System.Security.AccessControl.FileSystemAccessRule -ArgumentList @(
            $Identity, [System.Security.AccessControl.FileSystemRights]::ReadData,
            [System.Security.AccessControl.AccessControlType]::Deny
        )
        $RestrictedAcl.AddAccessRule($Rule)
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            Set-Acl -LiteralPath $SummaryPath -AclObject $RestrictedAcl
            { [System.IO.File]::ReadAllText($SummaryPath) } | Should -Throw
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath query --path $script:FixturePath --max 1 --summary-file $SummaryPath 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
            Set-Acl -LiteralPath $SummaryPath -AclObject $OriginalAcl
        }
        $ExitCode | Should -Be 0 -Because ($Output | Out-String)
        $Summary = Get-Content -LiteralPath $SummaryPath -Raw | ConvertFrom-Json
        $Summary.SchemaVersion | Should -Be 1
        $Summary.EventCount | Should -Be 1
    }

    It 'holds a pending mail batch when its <Change> changes' -TestCases @(
        @{ Change = 'recipients'; Profile = 'event-smtp'; Recipient = 'other@example.test' }
        @{ Change = 'recipient casing'; Profile = 'event-smtp'; Recipient = 'Original@example.test' }
        @{ Change = 'profile'; Profile = 'event-graph'; Recipient = 'original@example.test' }
    ) {
        param([string] $Change, [string] $Profile, [string] $Recipient)
        $Outbox = Join-Path $TestDrive "outbox-$Change"
        $Batch = Join-Path $Outbox 'pending-batch'
        New-Item -ItemType Directory -Path $Batch -Force | Out-Null
        $Manifest = @{
            SchemaVersion = 2
            BatchId = 'pending-batch'
            EventCount = 1
            Title = 'Synthetic notification'
            PersistedUtc = '2026-10-29T12:00:00Z'
            RequiresExternalTransport = $true
            TransportProfileId = 'event-smtp'
            Recipients = @('original@example.test')
            Checkpoints = @()
        } | ConvertTo-Json -Depth 5
        [System.IO.File]::WriteAllText((Join-Path $Batch 'batch.json'), $Manifest)
        [System.IO.File]::WriteAllText((Join-Path $Batch 'email.html'), '<p>Synthetic</p>')
        [System.IO.File]::WriteAllText((Join-Path $Batch 'email.txt'), 'Synthetic')
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath watch --type OSStartup --outbox $Outbox `
                    --mail-profile $Profile --mail-profile-store $script:MailProfilesPath `
                    --mail-to $Recipient --timeout 00:00:01 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $ExitCode | Should -Be 1
        ($Output | Out-String) | Should -Match 'different mail profile or recipient list'
        (Test-Path -LiteralPath (Join-Path $Batch 'delivery.json')) | Should -BeFalse
    }

    It 'protects the implicit Mailozaurr secret store from report output' {
        $SecretDirectory = Join-Path $TestDrive 'mail-secrets-report'
        New-Item -ItemType Directory -Path $SecretDirectory | Out-Null
        $SecretPath = Join-Path $SecretDirectory 'profile-secrets.json'
        [System.IO.File]::WriteAllText($SecretPath, '{"protected":"synthetic"}')
        $BeforeHash = (Get-FileHash -LiteralPath $SecretPath -Algorithm SHA256).Hash
        $PreviousSecretDirectory = $env:MAILOZAURR_SECRET_DIRECTORY
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $env:MAILOZAURR_SECRET_DIRECTORY = $SecretDirectory
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath report --path $script:FixturePath `
                    --email-html $SecretPath --mail-profile event-smtp `
                    --mail-profile-store $script:MailProfilesPath `
                    --mail-to operator@example.test --mail-dry-run 2>&1)
            $ExitCode = $LASTEXITCODE
        } finally {
            $env:MAILOZAURR_SECRET_DIRECTORY = $PreviousSecretDirectory
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $ExitCode | Should -Be 1
        ($Output | Out-String) | Should -Match '--email-html cannot write to'
        (Get-FileHash -LiteralPath $SecretPath -Algorithm SHA256).Hash | Should -Be $BeforeHash
    }

    It 'rejects the removed HTML drawer placement option' {
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath report --path $script:FixturePath --html (Join-Path $TestDrive 'invalid.html') --drawer-placement Top 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match 'drawer-placement'
    }

    It 'dry-runs detection without opening an event source' {
        $Plan = & $script:CliPath detect --dry-run |
            ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Plan.RuleCount | Should -BeGreaterThan 0
        $Plan.PlanHash | Should -Not -BeNullOrEmpty
    }

    It 'resolves Sigma correlations across repeated file arguments' {
        $BasePath = Join-Path $TestDrive 'cli-correlation-base.yml'
        $CorrelationPath = Join-Path $TestDrive 'cli-correlation.yml'
        @'
title: Failed logon
id: 73737373-7373-4373-8373-737373737373
name: cli_failed_logon
logsource:
  product: windows
  service: security
detection:
  selection:
    EventID: 4625
  condition: selection
'@ | Set-Content -LiteralPath $BasePath -Encoding UTF8
        @'
title: Repeated failed logons
id: 74747474-7474-4474-8474-747474747474
correlation:
  type: event_count
  rules:
    - cli_failed_logon
  group-by:
    - TargetUserName
  timespan: 5m
  condition:
    gte: 2
level: high
'@ | Set-Content -LiteralPath $CorrelationPath -Encoding UTF8

        $Plan = & $script:CliPath detect `
            --sigma $BasePath `
            --sigma $CorrelationPath `
            --dry-run | ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Plan.RuleCount | Should -Be 1
        $Plan.StatefulRuleCount | Should -Be 1
        $Plan.Rules[0].EventIds | Should -Be @(4625)
    }

    It 'rejects an invalid watch flush interval before opening subscriptions' {
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath watch --type OSStartup --outbox (Join-Path $TestDrive 'interval') --interval 00:00:00 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match 'Flush interval must be greater than zero'
    }

    It 'emits canonical versioned finding and trace JSON contracts' {
        $SigmaPath = Join-Path $TestDrive 'canonical-json.yml'
        $FindingPath = Join-Path $TestDrive 'findings.jsonl'
        $TracePath = Join-Path $TestDrive 'traces.jsonl'
        @'
title: Service configuration changed
id: bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 7040
  condition: selection
level: medium
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8

        $null = & $script:CliPath detect `
            --sigma $SigmaPath `
            --path $script:FixturePath `
            --max 0 `
            --jsonl $FindingPath `
            --trace-jsonl $TracePath

        $LASTEXITCODE | Should -Be 0
        $Finding = Get-Content -LiteralPath $FindingPath -TotalCount 1 | ConvertFrom-Json
        $Trace = Get-Content -LiteralPath $TracePath -TotalCount 1 | ConvertFrom-Json
        $Finding.schemaVersion | Should -Be 1
        $Finding.evidenceIdentities.Count | Should -BeGreaterThan 0
        $Finding.PSObject.Properties.Name | Should -Not -Contain 'evidence'
        $Trace.schemaVersion | Should -Be 1
        $Trace.observationIdentity | Should -Not -BeNullOrEmpty
        $Trace.conditions | Should -Not -BeNull
    }

    It 'marks detection incomplete when an explicit event ID excludes the rule selector' {
        $SigmaPath = Join-Path $TestDrive 'selector-coverage.yml'
        @'
title: Service configuration changed
id: 66666666-6666-4666-8666-666666666666
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 7040
  condition: selection
level: medium
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8

        $null = & $script:CliPath detect `
            --sigma $SigmaPath `
            --path $script:FixturePath `
            --event-id 1 `
            --max 10

        $LASTEXITCODE | Should -Be 2
    }

    It 'reads every event when one of the rules names no event ID' {
        $AnyEventPath = Join-Path $TestDrive 'any-event.yml'
        $OneEventPath = Join-Path $TestDrive 'one-event.yml'
        @'
title: Service control manager activity
id: 71717171-7171-4171-8171-717171717171
logsource:
  product: windows
  service: system
detection:
  selection:
    Provider_Name: Service Control Manager
  condition: selection
'@ | Set-Content -LiteralPath $AnyEventPath -Encoding UTF8
        @'
title: Service installed
id: 72727272-7272-4272-8272-727272727272
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 7045
  condition: selection
'@ | Set-Content -LiteralPath $OneEventPath -Encoding UTF8

        $Output = & $script:CliPath detect --path $script:FixturePath `
            --sigma $AnyEventPath --sigma $OneEventPath

        $LASTEXITCODE | Should -Be 0
        [string] $Output | Should -Match '71717171-7171-4171-8171-717171717171'
    }

    It 'marks typed detection incomplete when its source selectors exclude a native rule' {
        $SigmaPath = Join-Path $TestDrive 'typed-selector-coverage.yml'
        @'
title: Windows startup
id: 67676767-6767-4767-8767-676767676767
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 6005
  condition: selection
level: medium
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8

        $null = & $script:CliPath detect `
            --sigma $SigmaPath `
            --type ADUserLogonFailed `
            --path $script:FixturePath `
            --max 0

        $LASTEXITCODE | Should -Be 2
    }

    It 'does not mark recovered checksum diagnostics as incomplete' {
        $SigmaPath = Join-Path $TestDrive 'checksum-coverage.yml'
        $FixtureCopy = Join-Path $TestDrive 'checksum-warning.evtx'
        @'
title: Service configuration changed
id: 68686868-6868-4868-8868-686868686868
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 7040
  condition: selection
level: medium
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8
        [byte[]] $Bytes = [IO.File]::ReadAllBytes($script:FixturePath)
        $Bytes[0x7C] = $Bytes[0x7C] -bxor 0xFF
        [IO.File]::WriteAllBytes($FixtureCopy, $Bytes)

        $null = & $script:CliPath detect `
            --sigma $SigmaPath `
            --path $FixtureCopy `
            --portable-evtx `
            --max 0

        $LASTEXITCODE | Should -Be 0
    }

    It 'renders a detection report when an output consumes the report snapshot' {
        $SigmaPath = Join-Path $TestDrive 'report-detection.yml'
        $HtmlPath = Join-Path $TestDrive 'detection.html'
        @'
title: Service configuration changed
id: 77777777-7777-4777-8777-777777777777
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 7040
  condition: selection
level: medium
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8

        $Output = @(& $script:CliPath detect `
                --sigma $SigmaPath `
                --path $script:FixturePath `
                --max 0 `
                --report-html $HtmlPath)

        $LASTEXITCODE | Should -Be 0
        Test-Path -LiteralPath $HtmlPath | Should -BeTrue
        $Output[-1] | Should -Be ([IO.Path]::GetFullPath($HtmlPath))
    }

    It 'marks generic detection incomplete only when the source limit truncates matching events' {
        $SigmaPath = Join-Path $TestDrive 'source-limit-detection.yml'
        @'
title: Service configuration changed
id: 88888888-8888-4888-8888-888888888888
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 7040
  condition: selection
level: medium
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8

        $null = & $script:CliPath detect `
            --sigma $SigmaPath `
            --path $script:FixturePath `
            --max 1

        $LASTEXITCODE | Should -Be 2
    }

    It 'propagates portable parser warnings into detection coverage' {
        $SigmaPath = Join-Path $TestDrive 'portable-coverage-detection.yml'
        @'
title: Service configuration changed
id: 99999999-9999-4999-8999-999999999999
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 7040
  condition: selection
level: medium
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8

        $null = & $script:CliPath detect `
            --sigma $SigmaPath `
            --path $script:TruncatedFixturePath `
            --portable-evtx `
            --max 0

        $LASTEXITCODE | Should -Be 2
    }

    It 'keeps findings and report names apart and says which rules could not be checked' {
        $Coverage = Join-Path $TestDrive 'declared-coverage.json'
        '{ "schemaVersion": 1, "isDeclared": true, "expectedChannels": ["Security"], "observedChannels": ["Security"] }' |
            Set-Content -LiteralPath $Coverage -Encoding UTF8
        $Html = Join-Path $TestDrive 'declared-coverage.html'

        # Windows PowerShell makes an error record of redirected standard error.
        $PreviousErrorActionPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $Output = @(& $script:CliPath detect --log Application --since 00:00:01 --max 1 --coverage $Coverage --json --report-html $Html 2>$null)
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 2
        Test-Path -LiteralPath $Html | Should -BeTrue
        $Output | Where-Object { $_ -and $_ -notlike '{*' } | Should -BeNullOrEmpty
    }

    It 'counts an event type as checked when its log was read and had no event' {
        $Pack = Join-Path $TestDrive 'quiet-type.json'
        $Rule = [EventViewerX.EventDetectionRuleDefinition]::new()
        $Rule.RuleId = 'test:quiet-type'
        $Rule.Title = 'Restart requested'
        $Rule.EventTypes = [EventViewerX.EventType[]] @([EventViewerX.EventType]::RestartRequested)
        $Definition = [EventViewerX.EventDetectionPack]::Create('test.quiet', '1.0.0', [EventViewerX.EventDetectionRuleDefinition[]] @($Rule))
        [IO.File]::WriteAllText($Pack, $Definition.ToJson())

        $null = & $script:CliPath detect --pack $Pack --log System --since 00:00:01 --json
        $LASTEXITCODE | Should -Be 0

        # SQL Server instances have providers of their own, so a filter for another provider leaves their events out.
        $Rule.EventTypes = [EventViewerX.EventType[]] @([EventViewerX.EventType]::SqlLoginFailed)
        $Definition = [EventViewerX.EventDetectionPack]::Create('test.quiet', '1.0.0', [EventViewerX.EventDetectionRuleDefinition[]] @($Rule))
        [IO.File]::WriteAllText($Pack, $Definition.ToJson())
        $null = & $script:CliPath detect --pack $Pack --log Application --since 00:00:01 --json
        $LASTEXITCODE | Should -Be 0
        $null = & $script:CliPath detect --pack $Pack --log Application --provider Application --since 00:00:01 --json
        $LASTEXITCODE | Should -Be 2
    }

    It 'keeps generic log coverage incomplete when the plan requires other channels' {
        $SigmaPath = Join-Path $TestDrive 'generic-log-coverage.yml'
        @'
title: Service configuration changed
id: aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa
logsource:
  product: windows
  service: system
detection:
  selection:
    EventID: 7040
  condition: selection
level: medium
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8

        $null = & $script:CliPath detect `
            --sigma $SigmaPath `
            --log Application `
            --since 00:00:01 `
            --max 1

        $LASTEXITCODE | Should -Be 2
    }

    It 'accepts process creation rules with the Security log Sigma profile' {
        $SigmaPath = Join-Path $TestDrive 'security-profile.yml'
        @'
title: Encoded PowerShell
id: 41414141-4141-4141-8141-414141414141
logsource:
  product: windows
  category: process_creation
detection:
  selection:
    Image|endswith: '\powershell.exe'
    CommandLine|contains: ' -enc '
  condition: selection
'@ | Set-Content -LiteralPath $SigmaPath -Encoding UTF8

        $Output = & $script:CliPath detect --path $script:FixturePath --sigma $SigmaPath `
            --sigma-profile windows-security --explain
        $LASTEXITCODE | Should -Be 0
        [string] $Output | Should -Match '4688'
    }

    It 'rejects generic event ID and provider selectors on typed detection sources' {
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $EventIdOutput = & $script:CliPath detect `
                --type ADUserLogonFailed `
                --path $script:FixturePath `
                --event-id 4625 2>&1
            $EventIdExitCode = $LASTEXITCODE
            $ProviderOutput = & $script:CliPath detect `
                --type ADUserLogonFailed `
                --path $script:FixturePath `
                --provider Microsoft-Windows-Security-Auditing 2>&1
            $ProviderExitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $EventIdExitCode | Should -Be 1
        $ProviderExitCode | Should -Be 1
        [string] $EventIdOutput | Should -Match '--event-id and --provider are available only for generic'
        [string] $ProviderOutput | Should -Match '--event-id and --provider are available only for generic'
    }

    It 'rejects host targets combined with saved detection paths' {
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $MachineOutput = & $script:CliPath detect `
                --path $script:FixturePath `
                --machine server01 2>&1
            $MachineExitCode = $LASTEXITCODE
            $CollectorOutput = & $script:CliPath detect `
                --path $script:FixturePath `
                --collector wec01 2>&1
            $CollectorExitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $MachineExitCode | Should -Be 1
        $CollectorExitCode | Should -Be 1
        [string] $MachineOutput | Should -Match 'cannot be combined with saved --path'
        [string] $CollectorOutput | Should -Match 'cannot be combined with saved --path'
    }

    It 'rejects ambiguous query sources' {
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query --path $script:FixturePath --log System 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match '--log and --path can''t be combined'
    }

    It 'rejects typed predicates on generic live or offline sources before ingestion' {
        $PredicatePath = Join-Path $TestDrive 'generic-predicate.json'
        $StorePath = Join-Path $TestDrive 'generic-rejected.db'
        @{
            Kind = 'Comparison'
            Field = 'EventId'
            Operator = 'Equal'
            Values = @('7040')
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $PredicatePath -Encoding UTF8
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query `
                --path $script:FixturePath `
                --where $PredicatePath `
                --write-store $StorePath 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match '--where requires --type or --definition'
        Test-Path -LiteralPath $StorePath | Should -BeFalse
    }

    It 'rejects generic event ID selectors on typed sources before ingestion' {
        $StorePath = Join-Path $TestDrive 'typed-event-id-rejected.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query `
                --type ADUserLogonFailed `
                --event-id 4625 `
                --write-store $StorePath 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match '--event-id is available only for generic'
        Test-Path -LiteralPath $StorePath | Should -BeFalse
    }

    It 'rejects explanation combined with event-store ingestion before source access' {
        $PredicatePath = Join-Path $TestDrive 'explain-write-store-predicate.json'
        $StorePath = Join-Path $TestDrive 'explain-write-store-rejected.db'
        @{
            Field = 'EventId'
            Operator = 'Equal'
            Values = @('4625')
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $PredicatePath -Encoding UTF8
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query `
                --type ADUserLogonFailed `
                --where $PredicatePath `
                --explain `
                --write-store $StorePath 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match '--explain cannot be combined with --write-store'
        Test-Path -LiteralPath $StorePath | Should -BeFalse
    }

    It 'rejects contextual explanation before creating persistent state' {
        $ContextPath = Join-Path $TestDrive 'context-explain-rejected.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query `
                --type GroupPolicyDirectoryAudit `
                --path $script:FixturePath `
                --context-store $ContextPath `
                --explain 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match '--explain cannot be combined with --context-store'
        Test-Path -LiteralPath $ContextPath | Should -BeFalse
    }

    It 'rejects mixed direct and collector targets before opening persistent context' {
        $ContextPath = Join-Path $TestDrive 'context-mixed-targets-rejected.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query `
                --type GroupPolicyDirectoryAudit `
                --path $script:FixturePath `
                --context-store $ContextPath `
                --machine source01.ad.evotec.xyz `
                --collector collector01.ad.evotec.xyz 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match '--machine and --collector are mutually exclusive'
        Test-Path -LiteralPath $ContextPath | Should -BeFalse
    }

    It 'validates live measure definitions before opening persistent context' {
        $ContextPath = Join-Path $TestDrive 'context-invalid-measure-rejected.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath measure `
                --type GroupPolicyDirectoryAudit `
                --path $script:FixturePath `
                --context-store $ContextPath `
                --timezone 'Invalid/EventViewerX-Zone' 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match 'time zone|timezone|not found'
        Test-Path -LiteralPath $ContextPath | Should -BeFalse
    }

    It 'refuses <Option> that it would ignore' -TestCases @(
        @{ Option = '--messages'; Arguments = 'query', '--store', 'missing.db', '--messages', 'texts.json'; Expected = 'cannot be combined with --store' }
        @{ Option = '--portable-evtx'; Arguments = 'query', '--store', 'missing.db', '--portable-evtx'; Expected = 'cannot be combined with --store' }
        @{ Option = '--event-id'; Arguments = 'collector', 'install', '--name', 'Test', '--source', 'DC01', '--type', 'ADUserLogon', '--event-id', '1', '--what-if'; Expected = '--event-id is for --log' }
    ) {
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try { $Output = & $script:CliPath @Arguments 2>&1 } finally { $ErrorActionPreference = $PreviousErrorActionPreference }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match $Expected
    }

    It 'writes no report when the CSV file has a wrong name' {
        $Html = Join-Path $TestDrive 'wrong-csv.html'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try { $Output = & $script:CliPath report --path $script:FixturePath --html $Html --csv (Join-Path $TestDrive 'report.txt') 2>&1 } finally { $ErrorActionPreference = $PreviousErrorActionPreference }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match 'must end in .csv'
        Test-Path -LiteralPath $Html | Should -BeFalse
    }

    It 'writes one CSV file for several event types when their data is left out' {
        $Csv = Join-Path $TestDrive 'left-out.csv'
        $null = & $script:CliPath report --path $script:FixturePath --type 'OSStartup,OSCrash' --privacy omit --csv $Csv

        $LASTEXITCODE | Should -Be 0
        Test-Path -LiteralPath $Csv | Should -BeTrue
    }

    It 'rejects live-only controls for stored queries before opening history' {
        $StorePath = Join-Path $TestDrive 'stored-live-options-rejected.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $ResolveDnsOutput = & $script:CliPath query `
                --store $StorePath `
                --resolve-dns 2>&1
            $ResolveDnsExitCode = $LASTEXITCODE
            $ConcurrencyOutput = & $script:CliPath query `
                --store $StorePath `
                --concurrency 4 2>&1
            $ConcurrencyExitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $ResolveDnsExitCode | Should -Be 1
        $ConcurrencyExitCode | Should -Be 1
        [string] $ResolveDnsOutput | Should -Match 'live event-source options'
        [string] $ConcurrencyOutput | Should -Match 'live event-source options'
        Test-Path -LiteralPath $StorePath | Should -BeFalse
    }

    It 'uses managed occurrence grouping before aggregating stored history' {
        $StorePath = Join-Path $TestDrive 'occurrence-measure.db'
        $null = & $script:CliPath query `
            --path $script:FixturePath `
            --oldest `
            --max 4 `
            --write-store $StorePath

        $Result = & $script:CliPath measure `
            --store $StorePath `
            --duplicates Transport `
            --group-by Type | ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Result.ExecutionMode | Should -Be 'Managed'
        $Result.InputRows | Should -Be 4
        $Result.Rows[0].Measures.Count | Should -Be 4
        $Result.Rows[0].Group.Type | Should -Be 'Generic'
    }

    It 'validates occurrence aggregation definitions before explain output or store creation' {
        $StorePath = Join-Path $TestDrive 'invalid-occurrence-explain.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath measure `
                --store $StorePath `
                --duplicates Semantic `
                --explain `
                --measure 'Rate::PerHour:01:00:00' 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match 'unbucketed Rate'
        Test-Path -LiteralPath $StorePath | Should -BeFalse
    }

    It 'validates query occurrence options before opening persistent output' {
        $StorePath = Join-Path $TestDrive 'invalid-query-occurrence.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query `
                --path $script:FixturePath `
                --duplicates NotAMode `
                --write-store $StorePath 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match '--duplicates accepts None, Transport or Semantic'
        Test-Path -LiteralPath $StorePath | Should -BeFalse
    }

    It 'emits an explicit metadata record when occurrence bounds fail closed' {
        $Result = & $script:CliPath query `
            --path $script:FixturePath `
            --oldest `
            --max 4 `
            --duplicates Transport `
            --maximum-occurrence-observations 1 | ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Result.ResultKind | Should -Be 'ResultMetadata'
        $Result.IsComplete | Should -BeFalse
        $Result.Diagnostic | Should -Match 'MaximumObservations'
    }

    It 'writes aggregation completeness evidence into a plain CSV' {
        $CsvPath = Join-Path $TestDrive 'bounded-aggregation.csv'

        $null = & $script:CliPath measure `
            --path $script:FixturePath `
            --max 4 `
            --group-by RecordId `
            --maximum-groups 1 `
            --csv $CsvPath
        $Rows = @(Import-Csv -LiteralPath $CsvPath)

        $LASTEXITCODE | Should -Be 0
        $Rows | Should -HaveCount 1
        $Rows[0].'Result kind' | Should -Be 'ResultMetadata'
        $Rows[0].'Aggregation complete' | Should -Be 'False'
        $Rows[0].Diagnostic | Should -Match 'MaximumGroups'
        $Rows[0].'Input rows' | Should -Be '2'
    }

    It 'rejects occurrence grouping over already-derived stored summaries' {
        $StorePath = Join-Path $TestDrive 'summary-occurrence-rejected.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath report `
                --store $StorePath `
                --summary Day `
                --duplicates Semantic `
                --html (Join-Path $TestDrive 'not-created.html') 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match 'already derived data'
        Test-Path -LiteralPath $StorePath | Should -BeFalse
    }

    It 'rejects mixed stored definition selector families before opening history' {
        $StorePath = Join-Path $TestDrive 'mixed-stored-selectors.db'
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query `
                --store $StorePath `
                --type ADUserLogonFailed `
                --definition-name CustomLogon 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match '--type and --definition-name are mutually exclusive'
        Test-Path -LiteralPath $StorePath | Should -BeFalse
    }

    It 'normalizes built-in predicates before producing an explanation' {
        $PredicatePath = Join-Path $TestDrive 'invalid-built-in-predicate.json'
        @{
            Kind = 'Comparison'
            Field = 'EventId'
            Operator = 'Equal'
            Values = @('not-an-event-id')
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $PredicatePath -Encoding UTF8
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query `
                --type ADUserLogonFailed `
                --where $PredicatePath `
                --explain 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match "not valid for field 'EventId'"
    }

    It 'rejects unknown options instead of silently running an unbounded query' {
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query --path $script:FixturePath --max-evnts 1 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match "no option --max-evnts"
    }

    It 'rejects positional arguments instead of silently treating them as subcommands' {
        $PreviousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $Output = & $script:CliPath query ignored --path $script:FixturePath --max 1 2>&1
        } finally {
            $ErrorActionPreference = $PreviousErrorActionPreference
        }

        $LASTEXITCODE | Should -Be 1
        [string] $Output | Should -Match "Unexpected 'ignored'"
    }

    It 'applies a custom definition to an offline file' {
        $DefinitionPath = Join-Path $TestDrive 'service-change.json'
        $PredicatePath = Join-Path $TestDrive 'service-change-predicate.json'
        @{
            Name = 'ServiceStartTypeChange'
            Sources = @(@{
                    LogName = 'System'
                    EventIds = @(7040)
                    ProviderNames = @('Service Control Manager')
                })
            Fields = @(
                @{
                    Name = 'ProjectedId'
                    ValueKind = 'Int32'
                    Source = 'Metadata'
                    SourceName = 'EventId'
                }
                @{
                    Name = 'ServiceName'
                    Source = 'Data'
                    SourceName = 'param1'
                }
            )
        } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $DefinitionPath -Encoding UTF8
        @{
            Kind = 'Comparison'
            Field = 'ProjectedId'
            Operator = 'Equal'
            Values = @('7040')
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $PredicatePath -Encoding UTF8

        $Rows = @(& $script:CliPath query --definition $DefinitionPath --path $script:FixturePath --max 2 |
                ForEach-Object { $_ | ConvertFrom-Json })
        $Plan = & $script:CliPath query `
            --definition $DefinitionPath `
            --path $script:FixturePath `
            --where $PredicatePath `
            --explain |
            ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Rows.Count | Should -Be 2
        @($Rows.Type | Sort-Object -Unique) | Should -Be @('ServiceStartTypeChange')
        @($Rows.ProjectedId | Sort-Object -Unique) | Should -Be @(7040)
        $Plan.NativeFilter.EventIds | Should -Be 7040
        $Plan.ManagedPredicate | Should -Not -BeNullOrEmpty
    }

    It 'stores an offline report and renders a calendar summary without rereading EVTX' {
        $StorePath = Join-Path $TestDrive 'cli-events.db'
        $HtmlPath = Join-Path $TestDrive 'cli-summary.html'
        $PredicatePath = Join-Path $TestDrive 'cli-event-id-predicate.json'
        @{
            Field = 'EventId'
            Operator = 'Equal'
            Values = @('7040')
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $PredicatePath -Encoding UTF8

        $Rows = @(& $script:CliPath query `
                --path $script:FixturePath `
                --max 4 `
                --write-store $StorePath |
                ForEach-Object { $_ | ConvertFrom-Json })
        $SummaryOutput = @(& $script:CliPath report `
                --store $StorePath `
                --summary Day `
                --html $HtmlPath)
        $Plan = & $script:CliPath query `
            --store $StorePath `
            --where $PredicatePath `
            --explain |
            ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Rows.Count | Should -Be 4
        Test-Path -LiteralPath $StorePath | Should -BeTrue
        Test-Path -LiteralPath $HtmlPath | Should -BeTrue
        (Get-Content -LiteralPath $HtmlPath -Raw) | Should -Match 'Day event summary'
        $SummaryOutput[-1] | Should -Be ([IO.Path]::GetFullPath($HtmlPath))
        @($Plan.Steps | Where-Object Expression -Like 'EventId *').Stage | Should -Contain 'Managed'
    }

    It 'queries stored Group Policy aliases through the enriched schema' {
        $StorePath = Join-Path $TestDrive 'cli-gpo-audit.db'
        $PredicatePath = Join-Path $TestDrive 'cli-gpo-audit-predicate.json'
        $Row = [EventViewerX.Reporting.EventReportRow]::new()
        $Row.TimeCreated = [datetime]::SpecifyKind([datetime]'2026-08-23T10:00:00', [DateTimeKind]::Utc)
        $Row.Type = 'GroupPolicyAudit'
        $Row.EventId = 5136
        $Row.RecordId = 42
        $Row.Provider = 'Microsoft-Windows-Security-Auditing'
        $Row.SourceLog = 'Security'
        $Row.ContainerLog = 'ForwardedEvents'
        $Row.SourceComputer = 'dc1.ad.evotec.xyz'
        $Row.CollectorComputer = 'wec1.ad.evotec.xyz'
        $Values = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
        $Values['Actor'] = 'AD\alice'
        $Values['GroupPolicyNameAtEventTime'] = 'Workstation Baseline'
        $Row.Values = $Values
        $Report = [EventViewerX.Reporting.EventReportEngine]::CreateStored(
            [EventViewerX.Reporting.EventReportRow[]]@($Row),
            [EventViewerX.Reporting.EventReportSectionSchema[]]@(
                [EventViewerX.Reporting.EventReportSectionSchema]::FromGroupPolicyAudit()))
        $null = [EventViewerX.Storage.EventStore]::new($StorePath).WriteAsync($Report).GetAwaiter().GetResult()
        @{
            Field = 'Actor'
            Operator = 'Equal'
            Values = @('AD\alice')
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $PredicatePath -Encoding UTF8

        $Rows = @(& $script:CliPath query `
                --store $StorePath `
                --type GroupPolicyDirectoryAudit `
                --where $PredicatePath |
                ForEach-Object { $_ | ConvertFrom-Json })

        $LASTEXITCODE | Should -Be 0
        $Rows.Count | Should -Be 1
        $Rows[0].GroupPolicyNameAtEventTime | Should -Be 'Workstation Baseline'
    }

    It 'normalizes stored custom predicates with their definition metadata' {
        $DefinitionPath = Join-Path $TestDrive 'stored-alias-definition.json'
        $PredicatePath = Join-Path $TestDrive 'stored-alias-predicate.json'
        $StorePath = Join-Path $TestDrive 'stored-alias-events.db'
        @{
            Name = 'StoredAliasDefinition'
            Sources = @(@{
                    LogName = 'System'
                    EventIds = @(7040)
                    ProviderNames = @('Service Control Manager')
                })
            Fields = @(@{
                    Name = 'ServiceLabel'
                    Aliases = @('ProviderName')
                    Source = 'Data'
                    SourceName = 'param4'
                })
        } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $DefinitionPath -Encoding UTF8
        @{
            Kind = 'Comparison'
            Field = 'ProviderName'
            Operator = 'Equal'
            Values = @('BITS')
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $PredicatePath -Encoding UTF8

        $null = @(& $script:CliPath query `
                --definition $DefinitionPath `
                --path $script:FixturePath `
                --max 10 `
                --write-store $StorePath)
        $Rows = @(& $script:CliPath query `
                --store $StorePath `
                --definition $DefinitionPath `
                --where $PredicatePath `
                --oldest |
                ForEach-Object { $_ | ConvertFrom-Json })
        $Plan = & $script:CliPath query `
            --store $StorePath `
            --definition $DefinitionPath `
            --where $PredicatePath `
            --explain |
            ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Rows | Should -Not -BeNullOrEmpty
        @($Rows.ServiceLabel | Sort-Object -Unique) | Should -Be @('BITS')
        $Plan.Steps.Expression | Should -Contain 'ServiceLabel Equal BITS'
        $Plan.Steps.Stage | Should -Contain 'Managed'
    }

    It 'renders empty stored custom CSV with the supplied definition schema' {
        $DefinitionPath = Join-Path $TestDrive 'empty-stored-definition.json'
        $StorePath = Join-Path $TestDrive 'empty-stored-events.db'
        $CsvPath = Join-Path $TestDrive 'empty-stored-events.csv'
        @{
            Name = 'EmptyStoredAudit'
            Sources = @(@{
                    LogName = 'System'
                    EventIds = @(7040)
                    ProviderNames = @('Service Control Manager')
                })
            Fields = @(
                @{
                    Name = 'ServiceName'
                    Source = 'Data'
                    SourceName = 'param4'
                }
                @{
                    Name = 'ProjectedId'
                    ValueKind = 'Int32'
                    Source = 'Metadata'
                    SourceName = 'EventId'
                }
            )
        } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $DefinitionPath -Encoding UTF8

        [EventViewerX.Storage.EventStore]::new($StorePath).Initialize()
        $Output = @(& $script:CliPath report `
                --store $StorePath `
                --definition $DefinitionPath `
                --csv $CsvPath)

        $LASTEXITCODE | Should -Be 0
        $Output[-1] | Should -Be ([IO.Path]::GetFullPath($CsvPath))
        Test-Path -LiteralPath $CsvPath | Should -BeTrue
        (Get-Content -LiteralPath $CsvPath -TotalCount 1) | Should -Match 'Service Name'
        (Get-Content -LiteralPath $CsvPath -TotalCount 1) | Should -Match 'Projected ID'
    }

    It 'preserves declared custom fields that shadow native metadata in live and stored JSON' {
        $DefinitionPath = Join-Path $TestDrive 'shadowing-definition.json'
        $StorePath = Join-Path $TestDrive 'shadowing-events.db'
        @{
            Name = 'CliShadowingDefinition'
            Sources = @(@{
                    LogName = 'System'
                    EventIds = @(7040)
                    ProviderNames = @('Service Control Manager')
                })
            Fields = @(
                @{
                    Name = 'EventId'
                    Source = 'Constant'
                    SourceName = 'domain-event-id'
                }
                @{
                    Name = 'Provider'
                    Source = 'Constant'
                    SourceName = 'domain-provider'
                }
                @{
                    Name = 'Normalization'
                    Source = 'Constant'
                    SourceName = 'domain-normalization'
                }
            )
        } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $DefinitionPath -Encoding UTF8

        $LiveRows = @(& $script:CliPath query `
                --definition $DefinitionPath `
                --path $script:FixturePath `
                --max 1 `
                --write-store $StorePath |
                ForEach-Object { $_ | ConvertFrom-Json })
        $StoredRows = @(& $script:CliPath query `
                --store $StorePath `
                --definition $DefinitionPath `
                --max 1 |
                ForEach-Object { $_ | ConvertFrom-Json })

        $LASTEXITCODE | Should -Be 0
        $LiveRows | Should -HaveCount 1
        $StoredRows | Should -HaveCount 1
        $LiveRows[0].EventId | Should -Be 'domain-event-id'
        $LiveRows[0].Provider | Should -Be 'domain-provider'
        $LiveRows[0].Normalization | Should -Be 'domain-normalization'
        $LiveRows[0]._EventViewerX.Normalization | Should -Not -BeNullOrEmpty
        $StoredRows[0].EventId | Should -Be 'domain-event-id'
        $StoredRows[0].Provider | Should -Be 'domain-provider'
        $StoredRows[0].Normalization | Should -Be 'domain-normalization'
        $StoredRows[0]._EventViewerX.Normalization | Should -Not -BeNullOrEmpty
    }

    It 'removes an already absent collector subscription idempotently' {
        $Name = 'EVX-Cli-Absent-' + [guid]::NewGuid().ToString('N')
        $Result = & $script:CliPath collector remove --name $Name |
            ConvertFrom-Json

        $LASTEXITCODE | Should -Be 0
        $Result.SubscriptionName | Should -Be $Name
        $Result.Success | Should -BeTrue
        $Result.Changed | Should -BeFalse
        $Result.Before | Should -BeNullOrEmpty
        $Result.After | Should -BeNullOrEmpty
    }
}
