Describe 'scheduled report commands' {
    BeforeAll {
        # Only -WhatIf and refused parameters are used, so nothing is registered or sent.
        $Mail = @{ MailTo = 'admins@contoso.com'; MailFrom = 'evx@contoso.com'; SmtpServer = 'mail.contoso.com' }
        $Report = @{ Name = 'Pester report'; Type = 'ADUserLockouts'; Daily = '06:00' }
    }

    It 'changes nothing with WhatIf and does not wait for a mail server' {
        $Output = Register-EVXReport @Report @Mail -SaveTo $TestDrive -WhatIf -WarningAction SilentlyContinue
        $Output | Should -BeNullOrEmpty
        Get-ChildItem $TestDrive | Should -BeNullOrEmpty
        Get-ScheduledTask -TaskPath '\EventViewerX\' -TaskName 'Pester report*' -ErrorAction SilentlyContinue | Should -BeNullOrEmpty
    }

    It 'explains <Expected>' -ForEach @(
        @{ Parameters = @{}; Expected = '*email address, to a folder*' }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; Daily = 6 }; Expected = '*such as 06:00*' }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; Name = '..\other' }; Expected = "*can't be the name of a report*" }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; Attach = 'Html' }; Expected = '*Attach*MailTo*' }
        @{ Parameters = @{ MailTo = 'admins@contoso.com' }; Expected = '*MailFrom*SmtpServer*' }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; RunAs = 'CONTOSO\admin' }; Expected = '*managed service account*' }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; MailTo = 'a@contoso.com'; MailFrom = 'evx@contoso.com'; SmtpServer = 'mail.contoso.com'; SmtpPort = 465 }; Expected = '*465*Mailozaurr*' }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; MailTo = 'a@contoso.com'; MailFrom = 'evx@contoso.com'; SmtpServer = 'mail.contoso.com'; ReportUrl = 'file:///C:/Reports' }; Expected = "*isn't the web address*" }
    ) {
        $All = $Report.Clone()
        foreach ($Key in $Parameters.Keys) { $All[$Key] = $Parameters[$Key] }
        { Register-EVXReport @All -WhatIf -ErrorAction Stop } | Should -Throw -ExpectedMessage $Expected
    }

    It 'refuses to send a password without encryption, and does not repeat it' {
        $Credential = [pscredential]::new('evx', (ConvertTo-SecureString 'Pester-test-value' -AsPlainText -Force))
        $Problem = { Register-EVXReport @Report @Mail -MailCredential $Credential -NoTls -WhatIf -ErrorAction Stop } | Should -Throw -PassThru
        "$Problem" | Should -BeLike '*never sent without encryption*'
        ($Problem | Format-List * -Force | Out-String) | Should -Not -BeLike '*Pester-test-value*'
    }

    It 'reports a missing report as an error with <_>' -ForEach 'Get-EVXReport', 'Invoke-EVXReport', 'Unregister-EVXReport' {
        & $_ -Name 'no such report' -ErrorAction SilentlyContinue -ErrorVariable Problem
        "$($Problem[0])" | Should -Match "no scheduled report named 'no such report'|as administrator"
    }
}
