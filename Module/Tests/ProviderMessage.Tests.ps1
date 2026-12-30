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

    It 'does not write over the file that it reads the messages from' {
        $Hash = (Get-FileHash -LiteralPath $File).Hash
        { Export-EVXEvent -Path $Log -MessageFile $File -OutputPath $File -Force -ErrorAction Stop } | Should -Throw '*MessageFile*'
        { Show-EVXEvent -Path $Log -MessageFile $File -HtmlPath $File -ErrorAction Stop } | Should -Throw '*MessageFile*'
        { Get-EVXEvent -Path $Log -MessageFile $File -RecordIdFile $File -ErrorAction Stop } | Should -Throw '*MessageFile*'
        (Get-FileHash -LiteralPath $File).Hash | Should -Be $Hash
    }

    It 'reads piped files with their messages, and refuses events that already have theirs' {
        $Report = [IO.FileInfo] $Log | Show-EVXEvent -MessageFile $File -PassThru
        $Report.Rows.Count | Should -BeGreaterThan 0
        { Get-EVXEvent -Path $Log -MaxEvents 1 | Show-EVXEvent -MessageFile $File -PassThru } | Should -Throw '*already have their messages*'
    }

    It 'writes nothing with WhatIf' {
        $Other = Join-Path $TestDrive 'other.evxmessages'
        Export-EVXProviderMessage -Name 'Service Control Manager' -Path $Other -WhatIf
        $Other | Should -Not -Exist
    }
}
