namespace EventViewerX.Reporting;

/// <summary>What was done.</summary>
public enum EventReportActionKind {
    /// <summary>Something new was created.</summary>
    Created,
    /// <summary>A setting or attribute was changed.</summary>
    Changed,
    /// <summary>Something was deleted.</summary>
    Deleted,
    /// <summary>An object was moved or renamed.</summary>
    Moved,
    /// <summary>An account was enabled.</summary>
    Enabled,
    /// <summary>An account was disabled.</summary>
    Disabled,
    /// <summary>An account was unlocked.</summary>
    Unlocked,
    /// <summary>Someone set a new password for the account.</summary>
    PasswordReset,
    /// <summary>The account's own user changed the password.</summary>
    PasswordChanged,
    /// <summary>A member was added to a group.</summary>
    MemberAdded,
    /// <summary>A member was removed from a group.</summary>
    MemberRemoved,
    /// <summary>A Group Policy object was linked.</summary>
    Linked,
    /// <summary>A Group Policy link was removed.</summary>
    Unlinked,
    /// <summary>An event log was cleared.</summary>
    Cleared
}
