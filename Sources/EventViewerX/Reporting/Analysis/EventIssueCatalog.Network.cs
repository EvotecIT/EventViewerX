namespace EventViewerX.Reporting;

internal static partial class EventIssueCatalog {
    private const string NetworkArea = "Network";
    private const string CertificateArea = "Certificates";
    private const string AutoEnrollment = "Microsoft-Windows-CertificateServicesClient-AutoEnrollment";
    private const string Netlogon = "NETLOGON";

    private static IEnumerable<EventIssueDefinition> NetworkRules() {
        yield return Problem("dns-timeout", NetworkArea, "Microsoft-Windows-DNS-Client", new[] { 1014 }, (events, text) => {
            text.Title = $"DNS servers didn't answer {events.Times}{events.OnComputers}";
            text.Severity = events.Count >= 20 || events.Computers.Count >= 5 ? EventDetectionSeverity.Medium : EventDetectionSeverity.Low;
            text.Impact = "Sign-ins, shares and websites are slow or fail while names can't be resolved.";
            text.LikelyCause = events.Computers.Count > 1
                ? "None of the configured DNS servers replied in time. Several computers are affected, which points to the servers or the network."
                : "None of the configured DNS servers replied in time. Only one computer is affected, which points to its own connection.";
            text.Fact("Names", events.Summary(new[] { "QueryName" }));
            text.Step("Check that the DNS servers configured on these computers are the right ones and can be reached.");
        }).Also("Microsoft-Windows-DNS Client Events", 1014);

        yield return Problem("time-sync", NetworkArea, "Microsoft-Windows-Time-Service", new[] { 24, 29, 36, 47, 50, 129, 134 }, (events, text) => {
            text.Title = $"The clock couldn't be synchronized {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "Kerberos sign-in stops working once a clock is more than five minutes off, and log times can't be compared.";
            text.LikelyCause = "The time source didn't answer, couldn't be found, or differs too much from the computer's clock.";
            text.Step("Run w32tm /query /status on an affected computer to see its time source and last successful update.");
            text.Step("Check that UDP port 123 is open to the time source, and that domain members follow the domain.");
        });

        yield return Problem("group-policy", "Group Policy", "Microsoft-Windows-GroupPolicy",
            new[] { 1006, 1030, 1053, 1054, 1055, 1058, 1129 }, (events, text) => {
                text.Title = $"Group Policy couldn't be applied {events.Times}{events.OnComputers}";
                text.Severity = events.Computers.Count >= 5 || events.Count >= 10 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
                text.Impact = "New or changed settings, including security settings, don't reach these computers.";
                int[] ids = events.Rows.Select(static row => row.EventId).Distinct().ToArray();
                text.LikelyCause = ids.Length > 1 ? "More than one step failed, which points to the connection with the domain controllers." : ids[0] switch {
                    1058 => "The policy files in SYSVOL couldn't be read: a share, DNS or replication problem.",
                    1129 or 1054 => "No domain controller could be reached when the policy was processed.",
                    1006 => "The sign-in to the directory failed, often after an account's password changed.",
                    1053 or 1055 => "The user's or computer's name couldn't be resolved, usually because of DNS or replication.",
                    _ => string.Empty
                };
                text.Fact("Policy file", events.Summary(new[] { "FilePath" }, maximum: 2));
                text.Fact("Error", events.Summary(new[] { "ErrorDescription", "ErrorCode" }));
                text.Step("Run gpupdate /force on an affected computer and read the error.");
                text.Step(@"Open \\<domain>\SYSVOL from that computer to test DNS, access and replication at once.");
            });

        yield return Problem("domain-trust", NetworkArea, Netlogon, new[] { 3210 }, (events, text) => {
            text.Title = $"The trust with the domain is broken{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Domain accounts can't sign in to these computers, apart from cached sign-ins.";
            text.LikelyCause = "The computer account's password no longer matches the domain, often after restoring an old snapshot.";
            text.Step("Run Test-ComputerSecureChannel -Repair on the computer with a domain account that may reset it.");
        });

        yield return Problem("no-domain-controller", NetworkArea, Netlogon, new[] { 5719 }, (events, text) => {
            text.Title = $"No domain controller could be reached {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "Sign-ins and access to shares may fail or be slow at these times.";
            text.LikelyCause = "The network wasn't ready yet or a domain controller was down. It is common just after a computer starts.";
            text.Step("Check whether it also happens while the computer is running; only then is it more than a slow start.");
            text.Step("Run nltest /dsgetdc:<domain> on an affected computer.");
        });

        yield return Problem("tls-failure", NetworkArea, "Schannel", new[] { 36870, 36871, 36874, 36882, 36884, 36887, 36888 }, (events, text) => {
            int id = events.Rows.GroupBy(static row => row.EventId).OrderByDescending(static group => group.Count()).First().Key;
            text.Title = $"Encrypted connections failed {events.Times}{events.OnComputers}";
            text.Severity = id is 36870 or 36871 ? EventDetectionSeverity.Medium : EventDetectionSeverity.Low;
            text.Impact = "An application or service couldn't open a TLS connection.";
            text.LikelyCause = id switch {
                36870 => "Windows can't read a certificate's private key, usually because the service account has no permission to it.",
                36871 => "Windows couldn't set up TLS, often because an application still asks for a protocol version that is turned off.",
                36874 => "The two sides have no TLS version and cipher in common.",
                36882 => "The other side's certificate comes from an authority this computer doesn't trust.",
                36884 => "The name on the other side's certificate doesn't match the name that was used.",
                _ => "One side ended the connection. The alert code says why."
            };
            text.Fact("Alert", events.Summary(new[] { "AlertDesc" }));
            text.Step("Match the times with application errors to find which program is affected. On its own this event often needs no action.");
        }).Also("Microsoft-Windows-Schannel-Events", 36870, 36871, 36874, 36882, 36884, 36887, 36888);

        yield return Problem("certificate-enrolment", CertificateArea, "Microsoft-Windows-CertificateServicesClient-CertEnroll", new[] { 13, 82 }, (events, text) => {
            text.Title = $"Certificates couldn't be requested {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "Services that use these certificates stop working when the current ones expire.";
            text.Step("Check that the certification authority is running and can be reached.");
            text.Step("Check that the computer or user may enrol for the certificate template.");
        }).Also(AutoEnrollment, 6);

        yield return Problem("certificate-expiring", CertificateArea, AutoEnrollment, new[] { 64 }, (events, text) => {
            text.Title = $"A certificate is about to expire or has expired{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Connections and services that use it fail once it expires.";
            text.Fact("Thumbprint", events.Summary(new[] { "Thumbprint", "ObjId" }, maximum: 3));
            text.Step("Find the certificate by its thumbprint, check whether anything uses it, and renew or remove it.");
        });
    }
}
