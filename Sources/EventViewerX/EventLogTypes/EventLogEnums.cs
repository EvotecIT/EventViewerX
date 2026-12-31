namespace EventViewerX;

/// <summary>Kind of a log.</summary>
public enum EventLogType {
    /// <summary>Events for administrators that name a problem and usually what to do.</summary>
    Administrative = 0,
    /// <summary>Events about what a component does.</summary>
    Operational = 1,
    /// <summary>High-volume events for analysis. The log is off until somebody turns it on.</summary>
    Analytical = 2,
    /// <summary>Events for the developers of a component.</summary>
    Debug = 3
}

/// <summary>Default permissions of a log, and the session its events share.</summary>
public enum EventLogIsolation {
    /// <summary>Shares the permissions of the Application log.</summary>
    Application = 0,
    /// <summary>Shares the permissions of the System log.</summary>
    System = 1,
    /// <summary>Has its own permissions.</summary>
    Custom = 2
}

/// <summary>What a log does when it is full.</summary>
public enum EventLogMode {
    /// <summary>New events replace the oldest ones.</summary>
    Circular = 0,
    /// <summary>The full log is saved to a file and a new one is started.</summary>
    AutoBackup = 1,
    /// <summary>New events are refused until the log is cleared.</summary>
    Retain = 2
}

/// <summary>What a classic log does when it is full.</summary>
public enum OverflowAction {
    /// <summary>New events are refused until the log is cleared.</summary>
    DoNotOverwrite = -1,
    /// <summary>New events replace the oldest ones.</summary>
    OverwriteAsNeeded = 0,
    /// <summary>Only events older than the retention days are replaced.</summary>
    OverwriteOlder = 1
}

/// <summary>Severity of an event in a classic log.</summary>
public enum EventLogEntryType {
    /// <summary>A problem the user should know about, usually a loss of data or function.</summary>
    Error = 1,
    /// <summary>A problem that is not urgent but can cause others later.</summary>
    Warning = 2,
    /// <summary>A successful operation.</summary>
    Information = 4,
    /// <summary>An audited access that succeeded.</summary>
    SuccessAudit = 8,
    /// <summary>An audited access that failed.</summary>
    FailureAudit = 16
}
