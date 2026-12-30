# Operational detection packs

EventViewerX groups reusable detections into versioned packs instead of adding
a PowerShell command for every administrative scenario. A pack owns rule IDs,
versions, hashes, provenance, source coverage, executable fixtures, and tuning.
The PowerShell module and CLI remain thin surfaces over the same core plan.

The source currently includes five packs:

| Pack ID | Operational focus |
| --- | --- |
| `eventviewerx.eventing-integrity` | Log clear/full, audit-policy change, crash-on-audit-fail recovery, and time changes. |
| `eventviewerx.identity-privilege` | Privileged group membership, SID history, account lifecycle, user rights, privilege use, deletion, and lockout bursts. |
| `eventviewerx.authentication-modernization` | NTLMv1, failed-logon correlation, password spraying, weak Kerberos, LDAP signing, SMB1, Kerberos policy, and RC4 enforcement risk. |
| `eventviewerx.governance` | Group Policy, Certificate Services, BitLocker suspension, and recovery-material changes. |
| `eventviewerx.endpoint-protection` | Defender, scheduled tasks, firewall rules, network drivers/promiscuous mode, and removable devices. |
| `eventviewerx.server-roles` | Damaged SQL Server databases, failed SQL Server backups and password guessing, replication and SYSVOL that stopped, lost cluster quorum, deleted or paused virtual machines |

## Admin workflow

```powershell
# Inventory immutable content and source requirements.
$packs = Get-EVXDetectionPack
$packs | Select-Object PackId, Version, ContentHash
Get-EVXDetectionCoverage

# Validate positive, negative, boundary, and known-benign fixtures.
Test-EVXDetectionPack

# Prove that the target fleet can supply the required channels and policies.
Test-EVXReadiness -Scenario AuthenticationMonitoring -ActiveDirectory CurrentForest

# Run all built-in packs, or pass selected versioned packs explicitly.
Get-EVXEvent -Type ActiveDirectoryAuthentication -TimePeriod Last24Hours |
    Invoke-EVXDetection

$selected = Get-EVXDetectionPack -PackId `
    'eventviewerx.authentication-modernization', 'eventviewerx.eventing-integrity'
Get-EVXEvent -Type ActiveDirectoryAuthentication -TimePeriod Last24Hours |
    Invoke-EVXDetection -Pack $selected
```

## Password spraying

`EVX-AUTH-0011` reports one source that fails to sign in to 10 or more different
accounts within 10 minutes (ATT&CK T1110.003). `EVX-AUTH-0002` counts failures
of one account, so it cannot see a spray that tries each account only a few times.

- It reads failed logons (4625), Kerberos pre-authentication failures (4771) and
  Kerberos ticket requests for accounts that don't exist (4768), and counts an
  account once across all of them. Failed NTLM checks on domain
  controllers (4776) are not included.
- Kerberos failures don't name the domain, so the rule compares account names
  only. `CORP\alex` and `LAB\alex` count as one account. The HTML report counts
  them separately when the events name the domain.
- Only wrong names and passwords and disabled or locked accounts count. Expired
  passwords, clock differences, missing logon rights and computer accounts don't.
  For 4625, the sub status decides. The status counts only without one.
- The source is the address. If it is missing, `-` or the computer itself, the
  rule uses the workstation name, which the client can choose freely. Failures
  with neither are left out.
- After a finding, the rule is quiet about the same source for one hour. The
  finding holds the first 10 accounts. The HTML report counts all of them and
  lists lockouts and later sign-ins from the source.

A shared address can look the same: NAT and VPN gateways, proxies, jump hosts and
Remote Desktop servers, or servers that sign people in for others, such as
Exchange, AD FS and RADIUS. Suppress a known one, or raise the limit:

```csharp
EventDetectionTuning tuning = new EventDetectionTuningBuilder()
    .Suppress("EVX-AUTH-0011",
        EventPredicate.Compare("SignInSource", EventPredicateOperator.Equal, "10.20.4.5"),
        "Exchange server")
    .OverrideThreshold("EVX-AUTH-0011", 20)
    .Build();
```

Tuning changes detection only. The HTML report of events keeps the limit of 10
accounts in 10 minutes. Slower sprays need a rule of your own with a longer
`Window`. Set `Cooldown` on a distinct-value rule to get one finding for a long
burst instead of many.

Tuning suppresses or adjusts known behavior without rewriting pack identity.
Coverage remains part of the result, so an empty finding set is not reported as
complete when required telemetry is absent. External Sigma rules can be wrapped
in an integrity-protected pack with an explicit ID/version after compilation;
they still execute in the same bounded engine.

Add a new pack only when a coherent operational owner, source contract, and
fixture set exist. Add a new rule to an existing pack when the owner and
coverage contract are unchanged. Do not create a new cmdlet merely to expose a
new rule or scenario.
