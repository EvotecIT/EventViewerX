Describe 'Provider message files' {
    BeforeAll {
        $Log = Join-Path $PSScriptRoot '../../Tests/Logs/NamedFilterExamples.evtx'
        $File = Join-Path $TestDrive 'texts.evxmessages'
        $Saved = Export-EVXProviderMessage -Name 'Service Control Manager' -Path $File
    }

    It 'saves the texts of a provider' {
        $File | Should -Exist
        $Saved.ProviderName | Should -Be 'Service Control Manager'
        $Saved.Events.Count | Should -BeGreaterThan 0
    }

    It 'shows messages with the portable reader only when it has the file' {
        $Without = Get-EVXEvent -Path $Log -PortableEvtx -ProviderName 'Service Control Manager' -MaxEvents 1
        $With = Get-EVXEvent -Path $Log -PortableEvtx -ProviderName 'Service Control Manager' -MaxEvents 1 -MessageFile $File
        $Without.Message | Should -BeNullOrEmpty
        $With.Message | Should -Not -BeNullOrEmpty
    }

    It 'finds no differences between a file and itself' {
        Compare-EVXProviderMessage -Previous $File -Current $File | Should -BeNullOrEmpty
    }

    It 'writes nothing with WhatIf' {
        $Other = Join-Path $TestDrive 'other.evxmessages'
        Export-EVXProviderMessage -Name 'Service Control Manager' -Path $Other -WhatIf
        $Other | Should -Not -Exist
    }
}
