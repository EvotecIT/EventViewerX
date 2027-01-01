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
        @{ Parameters = @{ MailTo = 'a@contoso.com'; MailFrom = 'evx@contoso.com'; Mailozaurr = @{ Port = 465 }; SmtpServer = 'mail.contoso.com' }; Expected = "*SmtpServer isn't used together with Mailozaurr*" }
        @{ Parameters = @{ MailTo = 'a@contoso.com'; MailFrom = 'evx@contoso.com'; Mailozaurr = @{} }; Expected = '*how Mailozaurr should send*' }
        @{ Parameters = @{ MailTo = 'a@contoso.com'; MailFrom = 'evx@contoso.com'; Mailozaurr = @{ Graph = $true; Credential = @{ Id = 1 } } }; Expected = "*value of Credential*can't be saved*" }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; RunAs = 'CONTOSO\admin' }; Expected = '*managed service account*' }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; MailTo = 'a@contoso.com'; MailFrom = 'evx@contoso.com'; SmtpServer = 'mail.contoso.com'; SmtpPort = 465 }; Expected = '*465*Mailozaurr*' }
        @{ Parameters = @{ SaveTo = 'C:\Reports'; MailTo = 'a@contoso.com'; MailFrom = 'evx@contoso.com'; SmtpServer = 'mail.contoso.com'; ReportUrl = 'file:///C:/Reports' }; Expected = "*isn't the web address*" }
    ) {
        $All = $Report.Clone()
        foreach ($Key in $Parameters.Keys) { $All[$Key] = $Parameters[$Key] }
        { Register-EVXReport @All -WhatIf -ErrorAction Stop } | Should -Throw -ExpectedMessage $Expected
    }

    It 'accepts every kind of setting for Mailozaurr and does not show their values' {
        $Settings = @{
            Graph = $true; Port = 465; Server = 'one', 'two'; SecureSocketOptions = [DayOfWeek]::Monday; Credential = { Get-Date }
            Password = ConvertTo-SecureString 'Pester-test-value' -AsPlainText -Force
            ProxyCredential = [pscredential]::new('proxy', (ConvertTo-SecureString 'Pester-test-value' -AsPlainText -Force))
        }
        # Registering needs administrator rights and the module, which the warning says.
        $Output = Register-EVXReport @Report -MailTo 'a@contoso.com' -MailFrom 'evx@contoso.com' -Mailozaurr $Settings -WhatIf -ErrorAction Stop 3>&1
        ($Output | Out-String) | Should -Not -BeLike '*Pester-test-value*'
    }

    It 'refuses to send a password without encryption, and does not repeat it' {
        $Credential = [pscredential]::new('evx', (ConvertTo-SecureString 'Pester-test-value' -AsPlainText -Force))
        $Problem = { Register-EVXReport @Report @Mail -MailCredential $Credential -NoTls -WhatIf -ErrorAction Stop } | Should -Throw -PassThru
        "$Problem" | Should -BeLike '*never sent without encryption*'
        ($Problem | Format-List * -Force | Out-String) | Should -Not -BeLike '*Pester-test-value*'
    }

    It 'does not preview the removal of a report that does not exist' {
        $Output = Unregister-EVXReport -Name 'no such report' -WhatIf -ErrorAction SilentlyContinue -ErrorVariable Problem

        $Output | Should -BeNullOrEmpty
        "$($Problem[0])" | Should -Match "no scheduled report named 'no such report'|as administrator"
    }

    It 'reports a missing report as an error with <_>' -ForEach 'Get-EVXReport', 'Invoke-EVXReport', 'Unregister-EVXReport' {
        & $_ -Name 'no such report' -ErrorAction SilentlyContinue -ErrorVariable Problem
        "$($Problem[0])" | Should -Match "no scheduled report named 'no such report'|as administrator"
    }
}
