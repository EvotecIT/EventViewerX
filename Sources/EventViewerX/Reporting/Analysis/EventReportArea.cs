namespace EventViewerX.Reporting;

/// <summary>The part of the environment an action belongs to.</summary>
public enum EventReportArea {
    /// <summary>User accounts.</summary>
    Users,
    /// <summary>Groups and their members.</summary>
    Groups,
    /// <summary>Computer accounts.</summary>
    Computers,
    /// <summary>Group Policy objects and where they are linked.</summary>
    GroupPolicy,
    /// <summary>Organizational units, DNS records and every other directory object.</summary>
    Directory,
    /// <summary>Event logs, audit policy and the system clock.</summary>
    Auditing
}
