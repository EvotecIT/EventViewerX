# Scheduled reports

One command sends an event report every morning. It works on any 64-bit Windows
computer that can reach the event logs and a mail server, such as a management
server. Domain controllers need nothing installed.

## Set up a report

Open PowerShell as administrator. The report runs with high rights, so the
module has to be installed for the whole computer, where only administrators can
change it:

```powershell
Install-Module PSEventViewer -Scope AllUsers
```

Then register the report:

```powershell
Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges, ADUserLockouts -Daily 06:00 `
    -MailTo admins@contoso.com -MailFrom evx@contoso.com -SmtpServer mail.contoso.com -SaveTo D:\Reports
```

Windows creates a test report right away, in the same way as it will every
morning. When it arrives, the report is scheduled. When something is wrong, the
command says what to change and doesn't schedule it.

`-Type` and `-Preset` take the same names as `Get-EVXEvent`; press Tab to see
them. When the events come from domain controllers, all of them are read, and new
ones are found by themselves. Otherwise the report reads this computer. Name
others with `-MachineName`, or a Windows Event Collector with `-Collector`. For a
weekly report, use `-Weekly Monday -At 07:30` instead of `-Daily`.

## What arrives

- An email with what needs attention, the changes, and how many events there
  were. `-Title`, `-Intro` and `-Logo` make it yours, and `-Attach Html, Excel`
  adds the full report.
- With `-SaveTo`, the full report as a new file each time. `-Format Html, Excel`
  chooses the types, and `-KeepDays 90` deletes this report's files after 90 days.
  The file names have the date, the time and a short code, so no report replaces
  another one.

Each report has the events since the previous one, also when the computer was
off in between. An email also comes when there is nothing to report, so a missing
email means a problem. The email names computers that couldn't be read, and the
next report catches up with them. It also says when a log was cleared or overwrote
events before they could be read.

If only the email fails, the next one has its events too. The saved reports don't
repeat them. When the mail server refuses one address for now, for example because
its mailbox is busy, the next report sends that address its own email with what it
missed. An address that the server refuses for good doesn't get that report;
`Get-EVXReport` names both.

Events come twice only in rare cases: when a log was cleared while it was read, and
when a report was delivered but the computer couldn't write that down. In both cases,
`Get-EVXReport` or the note in the report says so.

## Change, test and remove it

```powershell
Get-EVXReport                                   # next run, last result, what couldn't be read
Invoke-EVXReport -Name 'AD changes' -Test       # last 24 hours, the next report stays as it is
Invoke-EVXReport -Name 'AD changes'             # the next report, now
Unregister-EVXReport -Name 'AD changes'         # saved reports stay
```

To change a report, run `Register-EVXReport` with the same name and all
parameters again. If the test of the new setup fails, the earlier one goes on.

`Invoke-EVXReport` uses your account. Only `Register-EVXReport` tests with the
account of the schedule.

## Logs that are too small

A busy domain controller can overwrite its Security log within hours. A daily report
then misses events. The test says so: *The log Security on DC01 goes back only
7 hours*. You can solve it in one of two ways:

- Make the log larger with the Group Policy setting *Specify the maximum log file
  size (KB)* under Administrative Templates, Windows Components, Event Log Service,
  Security. To cover a day, multiply the size by 24 and divide it by the hours in the
  message, and add some room.
- [Forward the events](Forwarding.md) to a collector and add `-Collector` with
  its name. This is better for many domain controllers, because the events are then
  copied within minutes and the report reads only one computer.

## Mail server

The connection is encrypted with STARTTLS. For a server that doesn't offer it, add
`-NoTls`. If the server wants a password, use
`-SmtpPort 587 -MailCredential (Get-Credential)`. The password is encrypted for
this computer, only administrators and the account of the report can read the
file, and it is never sent without encryption.

Port 465 and modern authentication for Microsoft 365 aren't supported here. Send
those with [Mailozaurr](First-Run.md#send-the-report-with-mailozaurr).

## Open the report from the email

If a web server shows the folder, the email can have a button for the full report:

```powershell
Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges -Daily 06:00 `
    -MailTo admins@contoso.com -MailFrom evx@contoso.com -SmtpServer mail.contoso.com `
    -SaveTo D:\Reports -KeepDays 90 -ReportUrl https://reports.contoso.com/events
```

In IIS, add a virtual directory `events` for `D:\Reports` to a site with HTTPS.
Under Authentication, disable Anonymous Authentication and enable Windows
Authentication. The reports contain account names, so give only the people who
should see them read access to `D:\Reports`, and remove the Users group from it.

## Rights on domain controllers

The report runs as Local System, which other computers see as the account of this
computer, such as `CONTOSO\SRV01$`. Add that account to the group Event Log Readers
of the domain, and restart the computer so that it gets the new group. That group
is enough to read the Security log.

To use a group managed service account instead, add it to Event Log Readers, allow
this computer to use it, and add `-RunAs 'CONTOSO\evx$'`. It also needs the right
to log on as a batch job on this computer and to write to the folder of the reports.

The Windows firewall of each domain controller has to allow Remote Event Log
Management. [Onboarding](Onboarding.md) has the audit policies that create the
events.

## When nothing arrives

1. `Get-EVXReport -Name 'AD changes'` shows the last run with its result, its error
   and what couldn't be read. The error says what to change.
2. If the schedule is `Not scheduled`, the test failed. Solve the problem and run the
   same `Register-EVXReport` command again.
3. If the report succeeded, the mail server accepted the email. Look in the junk
   folder and in the log of the mail server.
4. If the report never ran, look at its task in Task Scheduler, in the folder
   `EventViewerX`. The computer has to be on; a missed report is created when it
   starts again.
