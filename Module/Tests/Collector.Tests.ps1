Describe 'Event collector commands' {
    It 'needs a computer or a group' {
        { Install-EVXCollector -Name EVXTest -Type ADUserLogon -WhatIf } | Should -Throw -ExpectedMessage '*-SourceComputer*-SourceGroup*'
    }

    It 'names a computer that has no account' {
        { Install-EVXCollector -Name EVXTest -Type ADUserLogon -SourceComputer 'evx-missing-0' -WhatIf } |
            Should -Throw -ExpectedMessage "*evx-missing-0*"
    }

    It '<Command> reports an unknown subscription and changes nothing' -ForEach @(
        @{ Command = 'Enable-EVXCollectorSubscription' }
        @{ Command = 'Disable-EVXCollectorSubscription' }
        @{ Command = 'Remove-EVXCollectorSubscription' }
        @{ Command = 'Test-EVXCollector' }
    ) {
        $Result = & $Command -Name 'EVX missing subscription' -ErrorAction SilentlyContinue -ErrorVariable Problem
        $Result | Should -BeNullOrEmpty
        "$($Problem[0])" | Should -BeLike "*no subscription named 'EVX missing subscription'*"
    }

    It 'goes on with the next computer after an error' {
        $null = Disable-EVXForwarding -ComputerName 'evx-missing-1.invalid', 'evx-missing-2.invalid' -WhatIf -ErrorAction SilentlyContinue -ErrorVariable Problem
        @($Problem.TargetObject | Select-Object -Unique) | Should -Be @('evx-missing-1.invalid', 'evx-missing-2.invalid')
    }
}
