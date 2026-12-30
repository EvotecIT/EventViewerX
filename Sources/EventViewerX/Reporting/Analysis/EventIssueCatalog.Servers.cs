using EventViewerX.Rules;
using EventViewerX.Rules.ActiveDirectory;
using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

internal static partial class EventIssueCatalog {
    private const string CertificateAuthorityArea = "Certification authority";
    private const string SqlArea = "SQL Server";
    private const string HyperVArea = "Hyper-V";
    private const string ClusterArea = "Failover cluster";
    private const string SqlServer = "MSSQLSERVER";
    private const string CertificateAuthority = "Microsoft-Windows-CertificationAuthority";
    private const string HyperVWorker = "Microsoft-Windows-Hyper-V-Worker";
    private const string HyperVManagement = "Microsoft-Windows-Hyper-V-VMMS";
    private const string Clustering = "Microsoft-Windows-FailoverClustering";

    private static readonly int[] LapsBlockedChanges = { 10031, 10040 };

    /// <summary>Named SQL Server instances write the same events under their own provider names.</summary>
    private static string ProviderFamily(string provider) =>
        provider.StartsWith("MSSQL$", StringComparison.OrdinalIgnoreCase) ? SqlServer : provider;

    private static IEnumerable<EventIssueDefinition> TierZeroRules() {
        foreach ((string id, string verb, int[] eventIds) in new[] {
            ("trust-created", "was created", new[] { 4706 }), ("trust-removed", "was removed", new[] { 4707 }), ("trust-changed", "was changed", new[] { 4716, 4865, 4866, 4867 })
        }) {
            yield return Change(id, DirectoryArea, Security, eventIds, (events, text) => {
                text.Title = $"The trust with {events.Subject ?? "another domain"} {verb}";
                text.Severity = EventDetectionSeverity.High;
                text.Impact = "A trust decides who from another domain can sign in here.";
                text.Fact("By", Actors(events));
                text.Fact("SID filtering", events.Summary(new[] { "SidFiltering", "SidFilteringEnabled" }));
                text.Step("Confirm the change was planned, and check the direction and SID filtering of the trust.");
            }).GroupBy("TrustedDomain", "ForestRoot", "DomainName");
        }

        yield return Change("domain-policy", DirectoryArea, Security, new[] { 4739 }, (events, text) => {
            bool signIn = events.Summary(SignInPolicyFields) != null;
            text.Title = $"The {(signIn ? "password or lockout" : "domain")} policy of {events.Subject ?? "the domain"} was changed";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = signIn ? "It applies to every account without a password policy of its own." : "It applies to the whole domain.";
            text.Fact("By", Actors(events));
            text.Fact("Minimum password length", events.Summary(new[] { "MinPasswordLength" }));
            text.Fact("Lockout threshold", events.Summary(new[] { "LockoutThreshold" }));
            text.Fact("Computers that a person may join", events.Summary(new[] { "MachineAccountQuota" }));
            text.Fact("Functional level", events.Summary(new[] { "FunctionalLevel", "DomainBehaviorVersion" }));
            text.Step("Compare the current policy with the one you expect.");
        }).GroupBy("Domain", "DomainName");

        yield return Change("dsrm-password", DirectoryArea, Security, new[] { 4794 }, (events, text) => {
            text.Title = events.Rows.Any(static row => IsSuccess(Field(row, "Status")) == true)
                ? $"Somebody set the recovery password of a domain controller{events.OnComputers}"
                : $"Somebody set or tried to set the recovery password of a domain controller{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "This password opens the domain controller even when Active Directory is stopped.";
            text.Fact("By", Actors(events));
            text.Fact("From", events.Summary(new[] { "Workstation" }));
            text.Step("Confirm that an administrator did this on purpose. If not, treat the domain controller as compromised.");
        }).When(static row => !HasError(row, "Status"));

        yield return Problem("dsrm-password-refused", DirectoryArea, Security, new[] { 4794 }, (events, text) => {
            text.Title = $"Somebody tried to set the recovery password of a domain controller {events.Times}{events.OnComputers}, and it failed";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "The password didn't change. It opens the domain controller even when Active Directory is stopped.";
            text.Fact("By", Actors(events));
            text.Fact("From", events.Summary(new[] { "Workstation" }));
            text.Fact("Error", events.Summary(new[] { "Status" }));
            text.Step("Ask the account named here why it tried. If nobody can explain it, look at what else the account did.");
        }).When(static row => HasError(row, "Status"));

        yield return Change("sid-history", DirectoryArea, Security, new[] { 4765 }, (events, text) => {
            text.Title = "SID history was added to an account";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "SID history gives an account the rights of another one without any group membership.";
            text.Fact("By", Actors(events));
            text.Fact("Account", events.Summary(new[] { "AccountAffected", "TargetUserName" }));
            text.Step("Outside of a domain migration, find out who did this and remove the entry.");
        });

        yield return Problem("sid-history-refused", DirectoryArea, Security, new[] { 4766 }, (events, text) => {
            text.Title = $"Somebody tried to add SID history to an account {events.Times}, and Windows refused it";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "SID history gives an account the rights of another one, so attackers use it to become an administrator.";
            text.Fact("By", Actors(events));
            text.Fact("Account", events.Summary(new[] { "AccountAffected", "TargetUserName" }));
            text.Step("Outside of a domain migration, find out who did this and what else the account did.");
        });

        foreach ((string id, string what, int[] eventIds) in new[] {
            ("certification-authority-auditing", "Auditing of a certification authority was changed", new[] { 4885 }),
            ("certification-authority-records", "Records of a certification authority were deleted", new[] { 4896 }),
            ("certification-authority-permissions", "Permissions of a certification authority were changed", new[] { 4882 }),
            ("certification-authority", "Settings of a certification authority were changed", new[] { 4890, 4891, 4892 })
        }) {
            yield return Change(id, CertificateAuthorityArea, Security, eventIds, (events, text) => {
                text.Title = what + events.OnComputers;
                text.Severity = EventDetectionSeverity.High;
                text.Impact = "Who controls the certification authority can issue certificates that sign in as anyone.";
                text.Fact("By", Actors(events));
                text.Fact("Setting", events.Summary(new[] { "Setting", "Entry", "PropertyName" }, maximum: 6));
                text.Step("Confirm the change was planned.");
            });
        }

        yield return Change("certificate-template", CertificateAuthorityArea, Security, new[] { 4899, 4900 }, (events, text) => {
            text.Title = $"Certificate template {events.Subject ?? "with no recorded name"} was changed";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "A template that lets people choose the name in a certificate can give them another person's rights.";
            text.Step("Check who may enrol, and whether the requester can supply the subject name.");
            text.Step("These events don't name the account. Look for directory change 5136 on the template at the same time.");
        }).GroupBy("Template", "TemplateInternalName");
    }

    private static IEnumerable<EventIssueDefinition> RoleRules() {
        yield return Problem("replication-rolled-back", DirectoryArea, DirectoryService, new[] { 2095 }, (events, text) => {
            text.Title = $"A domain controller was restored from an old copy{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Critical;
            text.Impact = "Changes made on it since then never reach the other domain controllers, and new accounts can get the same identifiers twice.";
            text.LikelyCause = "A virtual machine snapshot or disk image was applied instead of a supported restore.";
            text.Fact("Domain controller", events.Summary(ReplicationPartner));
            text.Step("Take the domain controller off the network, then demote and rebuild it.");
        }).Also(Replication, 2095);

        yield return Problem("directory-backup", DirectoryArea, DirectoryService, new[] { 2089 }, (events, text) => {
            text.Title = $"Active Directory hasn't been backed up{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Without a recent system state backup, a deleted or damaged directory can't be restored.";
            text.Fact("Partition", events.Summary(new[] { "Partition", "NoNameA0" }));
            text.Step("Back up the system state of at least two domain controllers of each domain.");
        }).Also(Replication, 2089);

        yield return Problem("managed-password-refused", DirectoryArea, DirectoryService, new[] { 2947 }, (events, text) => {
            text.Title = $"Somebody was refused the password of {events.Subject ?? "a managed service account"} {events.Times}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "A server that needs this account can't start its service, or somebody tried to read a password that isn't theirs.";
            text.Fact("Account", events.Summary(new[] { "CallerSid", "NoNameA1" }));
            text.Fact("From", events.Summary(static row => Field(row, "ClientAddress")
                ?? (Field(row, "NoNameA2") is { } endpoint ? ADLdapBindingDetails.ParseEndpoint(endpoint).ip : null)));
            text.Step("If the server should use the account, add it to the accounts that may retrieve the password. If not, find out what ran there.");
        }).GroupBy("ServiceAccount", "NoNameA0").NameBy(LeafName);

        foreach (bool denied in new[] { true, false }) {
            yield return Problem(denied ? "refused-secure-channel" : "weak-secure-channel", DirectoryArea, Netlogon, denied ? new[] { 5827, 5828, 5841 } : new[] { 5829, 5830, 5831, 5838, 5839, 5840 }, (events, text) => {
                text.Title = denied
                    ? $"Domain controllers refused computers with an outdated connection {events.Times}"
                    : $"Domain controllers accepted computers with an outdated connection {events.Times}";
                text.Severity = EventDetectionSeverity.Medium;
                text.Impact = denied ? "Domain sign-ins on these computers fail." : "Such a connection can be taken over, and an update can end it.";
                text.Fact("Computers", events.Summary(static row => Field(row, "AccountName", NetlogonWeakConnection.AccountField(row.EventId))));
                text.Step("Update or replace the computers in the evidence, including appliances and Linux servers that joined the domain.");
            });
        }

        foreach (bool stopped in new[] { true, false }) {
            yield return Problem(stopped ? "certification-authority-stopped" : "revocation-list-failed", CertificateAuthorityArea, CertificateAuthority, stopped ? new[] { 58, 100 } : new[] { 65, 66, 74, 75, 130 }, (events, text) => {
                text.Title = stopped
                    ? $"A certification authority can't issue certificates{events.OnComputers}"
                    : $"A certification authority couldn't publish its revocation list {events.Times}{events.OnComputers}";
                text.Severity = EventDetectionSeverity.High;
                text.Impact = stopped ? "Requests and renewals fail." : "When the published list runs out, certificates of this authority stop working, smart card sign-ins included.";
                text.Fact("Location", events.Summary(new[] { "Location", "URL" }));
                text.Fact("Error", events.Summary(new[] { "Error", "ErrorMessageText", "ErrorCode" }));
                text.Step(stopped ? "Check the validity of the authority's own certificate and access to its key."
                    : "Check that the authority's computer account can write to the location, then run certutil -crl.");
            });
        }

        yield return Problem("laps-failed", "LAPS", "Microsoft-Windows-LAPS", Rules.LapsFailures.Except(LapsBlockedChanges).ToArray(), (events, text) => {
            text.Title = $"Windows LAPS couldn't manage a password {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "The local administrator password stays the same, or the one in the directory is out of date.";
            text.LikelyCause = events.Only(10012).Count > 0 ? "The directory schema wasn't extended for Windows LAPS."
                : events.Only(10065, 10066).Count > 0 ? "The computer may not write its own password to the directory." : string.Empty;
            text.Fact("Error", events.Summary(new[] { "ErrorCode" }));
            text.Step("Run Get-LapsDiagnostics on one of the computers.");
            text.Step("Check the rights that Set-LapsADComputerSelfPermission gives on the organizational unit.");
        });

        yield return Problem("laps-change-blocked", "LAPS", "Microsoft-Windows-LAPS", LapsBlockedChanges, (events, text) => {
            text.Title = $"Windows LAPS stopped somebody from changing a password that it manages {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Low;
            text.Impact = "The managed password didn't change, so the one in the directory is still right.";
            text.Fact("Account", events.Summary(new[] { "AccountName", "Data1" }));
            text.Step("Find the person or script that sets this password, and let Reset-LapsPassword change it instead.");
        });

        yield return Problem("memory-exhausted", "Memory", "Microsoft-Windows-Resource-Exhaustion-Detector", new[] { 2004 }, (events, text) => {
            text.Title = $"Windows ran out of memory {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Programs and services fail in ways that look unrelated.";
            text.Fact("Largest program", events.Summary(new[] { "LargestProcess", "ProcessInfo/Process_1/Name", "Process_1_Name" }));
            text.Step("Look at the memory use of the program named here, and at the size of the page file.");
        });

        yield return Problem("temporary-profile", "User profiles", "Microsoft-Windows-User Profiles Service", new[] { 1511, 1515, 1518 }, (events, text) => {
            // 1515 only says that Windows kept the old profile under another name.
            bool temporary = events.Only(1511, 1518).Count > 0;
            text.Title = temporary ? $"Somebody got a temporary profile {events.Times}{events.OnComputers}"
                : $"Windows set a user profile aside {events.Times}{events.OnComputers}";
            text.Severity = temporary ? EventDetectionSeverity.Medium : EventDetectionSeverity.Low;
            text.Impact = temporary ? "Their files and settings seem to be gone, and what they save is deleted when they sign out."
                : "Windows couldn't load the profile and tries it again at the next sign-in.";
            text.LikelyCause = "The profile was in use or damaged during sign-in, or an old copy of it is still registered.";
            text.Step(@"Look for entries ending in .bak under HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList.");
        });

        yield return Problem("scheduled-task-failed", "Scheduled tasks", "Microsoft-Windows-TaskScheduler", new[] { 101, 103, 202, 203 }, (events, text) => {
            text.Title = $"Scheduled task {events.Subject ?? "with no recorded name"} failed {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "Whatever the task does didn't happen.";
            text.Fact("Result", events.Summary(new[] { "ResultCode" }));
            text.Step("Run the task by hand and check the account it runs as.");
        }).GroupBy("TaskName");

        yield return Problem("scheduled-task-result", "Scheduled tasks", "Microsoft-Windows-TaskScheduler", new[] { 201 }, (events, text) => {
            text.Title = $"Scheduled task {events.Subject ?? "with no recorded name"} ended with an error code {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Low;
            text.Impact = "The program ran, but it may not have done its work. Some programs use such codes for results that are fine.";
            text.Fact("Result", events.Summary(new[] { "ResultCode" }));
            text.Fact("Program", events.Summary(new[] { "ActionName" }));
            text.Step("Look up the code in the documentation of the program, or run the task by hand.");
        }).GroupBy("TaskName").When(static row => HasError(row, "ResultCode"));

        yield return Problem("sql-damaged", SqlArea, SqlServer, new[] { 823, 824, 825, 832, 3414, 9001 }, (events, text) => {
            text.Title = $"SQL Server reported damaged or unreadable data {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Critical;
            text.Impact = "Data may be lost, and backups made since then can contain the damage.";
            text.LikelyCause = "Almost always the storage below SQL Server: disk, controller, driver or a storage outage.";
            text.Step("Don't restart SQL Server or detach the database. Run DBCC CHECKDB and keep the last good backups.");
            text.Step("Check the disks and the System log at the same time.");
        });

        yield return Problem("sql-check-errors", SqlArea, SqlServer, new[] { 8957 }, (events, text) => {
            text.Title = $"A check of SQL Server database {events.Subject ?? "with no recorded name"} found errors{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Critical;
            text.Impact = "Parts of the database are damaged, and backups made since then can contain the damage.";
            text.Fact("Errors", events.Summary(new[] { "ErrorsFound", "NoNameA7" }));
            text.Step("Keep the last good backups, and restore from one instead of repairing with data loss.");
            text.Step("Check the storage below SQL Server.");
        }).GroupBy("Database", "NoNameA2").When(static row => HasError(row, "ErrorsFound", "NoNameA7"));

        yield return Problem("sql-backup-failed", SqlArea, SqlServer, new[] { 3041, 18204, 18210 }, (events, text) => {
            text.Title = $"SQL Server backups failed {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "A restore would lose everything since the last good backup, and transaction logs keep growing.";
            text.Fact("Error", events.Only(18204, 18210).Summary(new[] { "Error", "NoNameA3" }));
            text.Step("Check free space and permissions at the backup location, then back up again.");
        });

        yield return Problem("sql-full", SqlArea, SqlServer, new[] { 1101, 1105, 9002 }, (events, text) => {
            text.Title = $"A SQL Server database is full{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Applications can't write to it.";
            text.Fact("Log can't be reused because of", events.Only(9002).Summary(new[] { "Reason", "NoNameA1" }));
            if (events.Only(9002).Count > 0) { text.Step("Back up the transaction log, or end what keeps it from being reused."); }
            if (events.Only(1101, 1105).Count > 0) { text.Step("Free disk space, or let the database files grow."); }
        });

        yield return Problem("sql-sign-in", SqlArea, SqlServer, new[] { 18452, 18456, 18470, 18486, 18487, 18488 }, (events, text) => {
            text.Title = $"Sign-ins to SQL Server failed {events.Times}{events.OnComputers}";
            text.Severity = events.Count >= 50 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = "An application may be down, or somebody is guessing passwords.";
            text.Fact("Logins", events.Summary(static row => Field(row, "AccountName") ?? (row.EventId == 18452 ? null : Field(row, "NoNameA0"))));
            text.Fact("From", events.Summary(new[] { "ClientAddress" }));
            text.Step("Find the application behind the address and correct its login.");
        });

        foreach (bool start in new[] { true, false }) {
            yield return Problem(start ? "vm-not-started" : "vm-failed", HyperVArea, HyperVWorker, start ? new[] { 3122, 3450, 12030 } : new[] { 18524, 18539, 18560, 18590, 18602, 18604, 18606, 18610, 18617 }, (events, text) => {
                text.Title = $"Virtual machine {events.Subject ?? "with no recorded name"} {(start ? "didn't start" : "crashed or was stopped by an error")} {events.Times}";
                text.Severity = EventDetectionSeverity.High;
                text.Impact = "Whatever runs in the virtual machine isn't available.";
                text.LikelyCause = events.Only(3122).Count > 0 ? "The host doesn't have enough free memory." : string.Empty;
                text.Fact("Error", events.Summary(new[] { "ErrorCode", "VmErrorCode0", "VmErrorCode" }));
                text.Step(start ? "Read the error and check free memory and disk space on the host." : "Look for a crash dump inside the virtual machine.");
            }).GroupBy("VmName");
        }

        yield return Problem("vm-operation-failed", HyperVArea, HyperVManagement, new[] { 15130 }, (events, text) => {
            text.Title = $"Virtual machine {events.Subject ?? "with no recorded name"} didn't start {events.Times}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Whatever runs in the virtual machine isn't available.";
            text.Step("Read the error on the host, and check its free memory and disk space.");
        }).GroupBy("VmName");

        yield return Problem("vm-migration", HyperVArea, HyperVManagement, new[] { 21008, 21024, 21026 }, (events, text) => {
            text.Title = $"Virtual machine {events.Subject ?? "with no recorded name"} couldn't be moved to another host {events.Times}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "It stays where it is, so work that needs the host empty can't go on.";
            text.Fact("Host", events.Summary(static row => Field(row, "PartnerHost") ?? (row.EventId is 21024 or 21026 ? Field(row, "Parameter0") : null)));
            text.Fact("Error", events.Summary(new[] { "ErrorCode", "ErrorMessage" }));
            text.Step("Read the error on both hosts. Check their processor compatibility, delegation settings and network.");
        }).GroupBy("VmName");

        yield return Problem("vm-checkpoint", HyperVArea, HyperVManagement, new[] { 18012, 19100 }, (events, text) => {
            text.Title = $"Hyper-V couldn't finish a checkpoint of {events.Subject ?? "a virtual machine"} {events.Times}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Checkpoint disks keep growing until they are merged, and a full disk stops every virtual machine on it.";
            text.Step("Check free space on the host and look for old checkpoints, also ones that backups left behind.");
        }).GroupBy("VmName");

        foreach ((string id, int eventId) in new[] { ("vm-paused", 16060), ("vm-disk", 16050) }) {
            yield return Problem(id, HyperVArea, HyperVManagement, new[] { eventId }, (events, text) => {
                string name = events.Subject ?? "with no recorded name";
                text.Title = eventId == 16060 ? $"Virtual machine {name} was paused because the disk is full"
                    : $"Virtual machine {name} is about to run out of disk space";
                text.Severity = eventId == 16060 ? EventDetectionSeverity.Critical : EventDetectionSeverity.High;
                text.Impact = "Checkpoint disks keep growing until they are merged, and a full disk stops every virtual machine on it.";
                text.Fact("Volume", events.Summary(new[] { "Volume", "Parameter0" }));
                text.Step("Check free space on the host and look for old checkpoints, also ones that backups left behind.");
            }).GroupBy("VmName");
        }

        foreach (bool suspended in new[] { true, false }) {
            yield return Problem(suspended ? "vm-replica-suspended" : "vm-replica", HyperVArea, HyperVManagement, suspended ? new[] { 32086, 32088 } : new[] { 32022, 32026, 32315, 32544, 32552, 33676, 33680 }, (events, text) => {
                text.Title = $"Replication of virtual machine {events.Subject ?? "with no recorded name"} {(suspended ? "is suspended" : "failed " + events.Times)}";
                text.Severity = suspended ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
                text.Impact = "After a failover, the copy would miss everything since the last good replication.";
                text.Fact("Error", events.Summary(new[] { "Error", "ErrorMessage" }));
                text.Step(suspended ? "Correct the failure, then resume the replication." : "Check the connection to the Replica server and its free disk space.");
            }).GroupBy("VmName");
        }

        foreach (bool quorum in new[] { true, false }) {
            yield return Problem(quorum ? "cluster-quorum" : "cluster-node", ClusterArea, Clustering, quorum ? new[] { 1177 } : new[] { 1135, 1561, 1653, 1672, 1673 }, (events, text) => {
                text.Title = quorum ? $"A failover cluster lost its quorum{events.OnComputers}" : $"A node dropped out of a failover cluster or couldn't join it {events.Times}";
                text.Severity = quorum ? EventDetectionSeverity.Critical : EventDetectionSeverity.High;
                text.Impact = quorum ? "All roles of the cluster stopped." : "Its roles moved to other nodes, and one more failure can stop the cluster.";
                text.Fact("Node", events.Summary(new[] { "Node", "NodeName" }));
                text.Step("Check the network between the nodes and the witness at that time.");
            });
        }

        yield return Problem("cluster-witness", ClusterArea, Clustering, new[] { 1564, 1573 }, (events, text) => {
            bool notStarted = events.Only(1573).Count > 0;
            text.Title = $"The witness of a failover cluster wasn't available {events.Times}{events.OnComputers}";
            text.Severity = notStarted ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = notStarted ? "A node couldn't start the cluster without it." : "Without its witness, the cluster can stop when it loses another node.";
            text.Fact("Witness", events.Summary(new[] { "Witness", "ShareName" }));
            text.Fact("Node", events.Summary(new[] { "Node", "NodeName" }));
            text.Step("Check that the witness is online and that the cluster's computer account can write to it.");
        });

        yield return Problem("cluster-resource", ClusterArea, Clustering, new[] { 1069, 1146, 1205, 1230, 1254 }, (events, text) => {
            text.Title = $"Resources of a failover cluster failed {events.Times}{events.OnComputers}";
            text.Severity = events.Only(1205, 1254).Count > 0 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = events.Only(1254).Count > 0 ? "The cluster stopped trying, so the role stays down until somebody starts it." : "The role was interrupted while the cluster recovered it.";
            text.Fact("Resource", events.Summary(new[] { "Resource", "ResourceName" }));
            text.Fact("Role", events.Summary(new[] { "Role", "ResourceGroup" }));
            text.Step("Look for the resource's own errors just before the first failure.");
        });

        foreach (bool lost in new[] { true, false }) {
            yield return Problem(lost ? "cluster-storage-lost" : "cluster-storage", ClusterArea, Clustering, lost ? new[] { 1792, 5142 } : new[] { 5120, 5121 }, (events, text) => {
                text.Title = $"Storage of a failover cluster {(lost ? "is unavailable" : "was interrupted or slow")} {events.Times}{events.OnComputers}";
                text.Severity = lost ? EventDetectionSeverity.Critical : EventDetectionSeverity.High;
                text.Impact = lost ? "Virtual machines and databases on it fail." : "Virtual machines on it can freeze for seconds.";
                text.Fact("Volume", events.Summary(new[] { "Volume", "VolumeName", "Resource", "ResourceName" }));
                text.Step("Check the paths from each node to the storage and the storage system itself.");
            });
        }

        yield return Problem("cluster-network", ClusterArea, Clustering, new[] { 1126, 1127, 1129, 1130 }, (events, text) => {
            text.Title = $"A network of a failover cluster failed {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "The nodes have fewer ways to reach each other, and losing the last one ends in a failover.";
            text.Fact("Network", events.Summary(new[] { "Network", "NetworkName" }));
            text.Fact("Node", events.Summary(new[] { "Node", "NodeName" }));
            text.Step("Check the network adapters and switches of the network named here.");
        });
    }

    private static readonly string[] SignInPolicyFields = { "MinPasswordLength", "PasswordHistoryLength", "MinPasswordAge", "MaxPasswordAge", "PasswordProperties", "LockoutThreshold", "LockoutDuration", "LockoutObservationWindow" };

    /// <summary>Whether a decimal or hexadecimal code says that something went wrong.</summary>
    private static bool HasError(EventReportRow row, params string[] fields) => RuleHelpers.ParseCode(Field(row, fields)) > 0;

    /// <summary>The domain controller a replication event is about, from a typed or a raw record.</summary>
    private static string? ReplicationPartner(EventReportRow row) => Field(row, "Partner")
        ?? (ADReplicationProblem.PartnerField(row.EventId) is { } field ? Field(row, field) : null);
}
