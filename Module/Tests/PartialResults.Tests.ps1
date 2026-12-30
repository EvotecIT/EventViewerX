Describe 'Partial results' {
    BeforeAll {
        $Saved = Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'
    }

    It 'reads the other sources when one of several is missing' {
        $Logs = @(Get-EVXEvent -LogName System, NoSuchLog -MaxEvents 2 -ErrorAction SilentlyContinue -ErrorVariable LogErrors)
        $Files = @(Get-EVXEvent -Path (Join-Path $TestDrive 'missing.evtx'), $Saved -MaxEvents 2 -ErrorAction SilentlyContinue -ErrorVariable FileErrors)

        $Logs | Should -HaveCount 2
        $Files | Should -HaveCount 2
        "$LogErrors" | Should -BeLike '*NoSuchLog*'
        "$FileErrors" | Should -BeLike '*missing.evtx*'
        { Get-EVXEvent -Path (Join-Path $TestDrive 'missing.evtx') -ErrorAction Stop } | Should -Throw '*missing.evtx*'
    }

    It 'warns when the limit of checked events ends <Name>' -ForEach @(
        @{ Name = 'a search'; Query = @{ MessageRegex = 'no such text' } }
        @{ Name = 'a typed query'; Query = @{ Type = 'ServiceStartTypeChanged' } }
    ) {
        $null = Get-EVXEvent -Path $Saved @Query -MaxEventsScanned 5 -WarningVariable Warnings -WarningAction SilentlyContinue
        "$Warnings" | Should -BeLike '*limit of 5 checked events*'

        $null = Get-EVXEvent -Path $Saved @Query -WarningVariable Warnings -WarningAction SilentlyContinue
        $Warnings | Should -BeNullOrEmpty
    }

    It 'does not call a report of piped events complete' {
        $Report = Get-EVXEvent -Path $Saved -MaxEvents 2 | Show-EVXEvent -PassThru -HtmlPath (Join-Path $TestDrive 'piped.html') | Select-Object -Last 1

        $Report.CompletenessDiagnostic | Should -BeLike '*passed to the report*'
        $Html = Get-Content (Join-Path $TestDrive 'piped.html') -Raw
        $Html | Should -Not -BeLike '*Every source was read*'
        $Html | Should -Not -BeLike '*Nothing was left out*'
    }

    It 'says which limit ended the search of a store' {
        $Store = Join-Path $TestDrive 'limits.db'
        $null = Get-EVXEvent -Path $Saved -MaxEvents 5 | Show-EVXEvent -StorePath $Store -PassThru -HtmlPath (Join-Path $TestDrive 'limits.html')

        $null = Show-EVXEvent -FromStore $Store -MaxEvents 1 -MaxEventsScanned 1000 -PassThru -HtmlPath (Join-Path $TestDrive 'one.html') -WarningVariable Warnings -WarningAction SilentlyContinue
        "$Warnings" | Should -Not -BeLike '*checked events*'
        $null = Show-EVXEvent -FromStore $Store -Where { $_.Message -match 'no.such' } -MaxEventsScanned 2 -PassThru -HtmlPath (Join-Path $TestDrive 'two.html') -WarningVariable Warnings -WarningAction SilentlyContinue
        "$Warnings" | Should -BeLike '*limit of 2 checked events*'
    }

    It 'never creates a missing file as its state file' {
        $Missing = Join-Path $TestDrive 'state.evtx'
        { Get-EVXEvent -Path $Saved, $Missing -RecordIdFile $Missing -MaxEvents 1 -ErrorAction SilentlyContinue } | Should -Throw
        $Missing | Should -Not -Exist
    }

    It 'reports every computer on which no provider matches' {
        $Computers = 'localhost', $env:COMPUTERNAME
        Get-EVXEvent -LogName System -ProviderName 'NoSuchProvider-*' -MachineName $Computers -MaxEvents 1 -ErrorAction SilentlyContinue -ErrorVariable Problems | Should -BeNullOrEmpty
        $Problems.Count | Should -BeGreaterOrEqual 1
        { Get-EVXEvent -LogName System -ProviderName 'NoSuchProvider-*' -MaxEvents 1 -ErrorAction Stop } | Should -Throw '*NoSuchProvider*'
    }

    It 'narrows the events of a log to a provider' {
        $Newest = Get-EVXEvent -LogName System -MaxEvents 1
        (Get-EVXEvent -LogName System -ProviderName $Newest.ProviderName -MaxEvents 1).RecordId | Should -BeGreaterOrEqual $Newest.RecordId
        { Get-EVXEvent -LogName System -ProviderName X -Filter (New-EVXFilter -EventId 1) -ErrorAction Stop } | Should -Throw '*ProviderName*'
    }

    It 'names the portable reader for a damaged file' {
        { Get-EVXEvent -Path (Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples-Truncated.evtx') -ErrorAction Stop } | Should -Throw
        "$($Error[0])" | Should -BeLike '*PortableEvtx*'
    }

    It 'says that a file is already there' {
        $Output = Join-Path $TestDrive 'there.csv'
        Set-Content -Path $Output -Value 'x'
        { Export-EVXEvent -Path $Saved -OutputPath $Output } | Should -Throw '*already exists*'
        $Error[0].CategoryInfo.Category | Should -Be 'ResourceExists'
    }
}
