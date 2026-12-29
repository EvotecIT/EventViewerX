Describe 'Logs found by a pattern' {
    It 'reads the others when one of the logs cannot be read' {
        $Events = @(Get-EVXEvent -LogName 'Syste?', 'EVX-Missing-Log' -MaxEvents 2 -ErrorAction SilentlyContinue -ErrorVariable Problem)
        $Events.Count | Should -Be 2
        $Events.LogName | Select-Object -Unique | Should -Be 'System'
        "$Problem" | Should -BeLike '*EVX-Missing-Log*'
    }

    It 'lists all logs without a name' {
        (Get-EVXLog -WarningAction SilentlyContinue -ErrorAction SilentlyContinue).LogName | Should -Contain 'System'
    }
}
