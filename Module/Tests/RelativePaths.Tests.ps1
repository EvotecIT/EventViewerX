Describe 'Relative paths' {
    BeforeAll {
        # The process keeps its own folder when the location changes, so the two differ here.
        $script:Folder = Join-Path $TestDrive 'logs[1]'
        $null = [System.IO.Directory]::CreateDirectory($script:Folder)
        [System.IO.File]::Copy((Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'), (Join-Path $script:Folder 'sample.evtx'))
        [System.IO.File]::Copy((Join-Path $PSScriptRoot '..\..\Tests\Logs\NamedFilterExamples.evtx'), (Join-Path $TestDrive 'drive.evtx'))
    }

    BeforeEach { Push-Location -LiteralPath $script:Folder }

    AfterEach { Pop-Location }

    It 'reads a file from the current location' {
        (Get-EVXEvent -Path .\sample.evtx -MaxEvents 1).RecordId | Should -Be 4108
        (Get-EVXEvent -FilterHashtable @{ Path = 'sample.evtx' } -MaxEvents 1).RecordId | Should -Be 4108
    }

    It 'writes a report and an export to the current location' {
        Get-EVXEvent -Path sample.evtx -MaxEvents 2 | Show-EVXEvent -HtmlPath .\report.html
        $null = Export-EVXEvent -Path sample.evtx -OutputPath .\export.evtx

        [System.IO.File]::Exists((Join-Path $script:Folder 'report.html')) | Should -BeTrue
        [System.IO.File]::Exists((Join-Path $script:Folder 'export.evtx')) | Should -BeTrue
    }

    It 'reads a file from a PowerShell drive while another provider is current' {
        Set-Location Env:

        (Get-EVXEvent -Path 'TestDrive:\drive.evtx' -MaxEvents 1).RecordId | Should -Be 4108
        (Get-EVXEvent -Path sample.evtx -MaxEvents 1).RecordId | Should -Be 4108
    }

    It 'takes root paths, forward slashes and names with percent signs like PowerShell' {
        $Rooted = (Join-Path $script:Folder 'sample.evtx').Substring(2)

        $null = Export-EVXEvent -Path sample.evtx -MaxEvents 1 -OutputPath '%evx-no-such-variable%.jsonl'
        [System.IO.File]::Exists((Join-Path $script:Folder '%evx-no-such-variable%.jsonl')) | Should -BeTrue
        (Get-EVXEvent -Path $Rooted -MaxEvents 1).RecordId | Should -Be 4108
        (Get-EVXEvent -Path ((Join-Path $script:Folder 'x\..\sample.evtx') -replace '\\', '/') -MaxEvents 1).RecordId | Should -Be 4108
    }

    It 'takes brackets, spaces and lists as they are written' {
        $null = Export-EVXEvent -Path sample.evtx -OutputPath 'export[2].evtx'
        [System.IO.File]::Copy((Join-Path $script:Folder 'sample.evtx'), (Join-Path $script:Folder ' spaced.evtx'))
        [System.IO.File]::Copy((Join-Path $script:Folder 'sample.evtx'), (Join-Path $script:Folder 'copy[2].evtx'))
        [System.IO.File]::Copy((Join-Path $script:Folder 'sample.evtx'), (Join-Path $script:Folder 'copy2.evtx'))

        [System.IO.File]::Exists((Join-Path $script:Folder 'export[2].evtx')) | Should -BeTrue
        (Get-EVXEvent -Path 'copy[2].evtx' -MaxEvents 1).GatheredFrom | Should -Be (Join-Path $script:Folder 'copy[2].evtx')
        @(Get-EVXLog -Path ([System.Collections.Generic.List[string]] @('sample.evtx', ' spaced.evtx'))).Count | Should -Be 2
    }
}
