using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using EventViewerX.Native;
using Microsoft.Win32;

namespace EventViewerX;

/// <summary>Reads and changes the registry entries that make up classic logs and their sources.</summary>
internal static class ClassicEventLogRegistration {
    private const string RootPath = @"SYSTEM\CurrentControlSet\Services\EventLog";
    // Every .NET program takes this lock while it adds or removes a source.
    private const string LockName = @"Global\netfxeventlog.1.0";
    private const int DefaultMaximumBytes = 512 * 1024;
    private const int SecondsPerDay = 86400;
    private const int MaximumKeyLength = 254;
    private const int ErrorFileNotFound = 2;
    private const int ErrorChannelNotFound = 15007;

    /// <summary>Settings of a log as the registry has them. The Event Log service reads them when it starts.</summary>
    internal sealed class Settings {
        internal Settings(string displayName, long maximumKilobytes, OverflowAction overflowAction, int minimumRetentionDays) {
            DisplayName = displayName;
            MaximumKilobytes = maximumKilobytes;
            OverflowAction = overflowAction;
            MinimumRetentionDays = minimumRetentionDays;
        }

        internal string DisplayName { get; }

        internal long MaximumKilobytes { get; }

        internal OverflowAction OverflowAction { get; }

        internal int MinimumRetentionDays { get; }
    }

    internal static bool LogExists(string logName, string? machineName) => IsLogName(logName) && UseRoot(
        machineName,
        writable: false,
        root => {
            using RegistryKey? log = root?.OpenSubKey(logName, writable: false);
            return log != null;
        });

    // With a backslash, the registry would open a source of a log as if it were a log.
    private static bool IsLogName(string logName) =>
        !logName.Any(static character => char.IsControl(character) || character is '\\' or '*' or '?');

    /// <summary>Calls back with the registry key above all classic logs, or null when the computer has none.</summary>
    internal static T UseRoot<T>(string? machineName, bool writable, Func<RegistryKey?, T> use) {
        using RegistryKey? remoteMachine = EventLogTarget.IsLocalMachine(machineName)
            ? null
            : RegistryKey.OpenRemoteBaseKey(RegistryHive.LocalMachine, machineName!);
        using RegistryKey? root = (remoteMachine ?? Registry.LocalMachine).OpenSubKey(RootPath, writable);
        return use(root);
    }

    internal static Settings ReadSettings(string logName, string? machineName) => UseLog(
        logName,
        machineName,
        writable: false,
        log => ReadSettings(log, logName));

    internal static Settings ReadSettings(RegistryKey log, string logName) {
        int? retention = log.GetValue("Retention") as int?;
        return new Settings(
            ReadDisplayName(log) ?? logName,
            log.GetValue("MaxSize") is int size ? unchecked((uint)size) / 1024 : DefaultMaximumBytes / 1024,
            retention switch {
                0 => OverflowAction.OverwriteAsNeeded,
                -1 => OverflowAction.DoNotOverwrite,
                _ => OverflowAction.OverwriteOlder
            },
            retention switch {
                null => 7,
                0 or -1 => retention.Value,
                _ => retention.Value / SecondsPerDay
            });
    }

    internal static void SetMaximumSize(string logName, string? machineName, long kilobytes) => UseLog(
        logName,
        machineName,
        writable: true,
        log => {
            log.SetValue("MaxSize", unchecked((int)(kilobytes * 1024)), RegistryValueKind.DWord);
            return true;
        });

    internal static void SetOverflowAction(string logName, string? machineName, OverflowAction action, int retentionDays) => UseLog(
        logName,
        machineName,
        writable: true,
        log => {
            SetOverflowAction(log, action, retentionDays);
            return true;
        });

    internal static void SetOverflowAction(RegistryKey log, OverflowAction action, int retentionDays) => log.SetValue(
        "Retention",
        action == OverflowAction.OverwriteOlder ? retentionDays * SecondsPerDay : (int)action,
        RegistryValueKind.DWord);

    /// <summary>Registers a source and, when needed, its log.</summary>
    /// <param name="configuration">Source to register.</param>
    /// <param name="findSourceLog">Returns the log a name is registered to as a source, or null.</param>
    /// <returns>False when another program registered the source to the same log in the meantime.</returns>
    internal static bool CreateSource(
        ClassicEventSourceConfiguration configuration,
        Func<string, string?> findSourceLog) {

        string logName = configuration.LogName;
        string sourceName = configuration.SourceName;
        if (!IsLogName(logName)) {
            throw new ArgumentException($"'{logName}' is not a valid log name. It cannot contain \\, *, ? or control characters.");
        }
        int maximumLength = MaximumKeyLength - RootPath.Length;
        if (sourceName.Length > maximumLength) {
            throw new ArgumentException($"The source name is too long. It can have {maximumLength} characters.");
        }
        return UseLock(() => {
            string? registeredLog = findSourceLog(sourceName);
            if (registeredLog != null) {
                return string.Equals(registeredLog, logName, StringComparison.OrdinalIgnoreCase)
                    ? false
                    : throw new InvalidOperationException(
                        $"Event source '{sourceName}' is already registered to log '{registeredLog}'.");
            }
            return UseRoot(configuration.MachineName, writable: true, root => {
                if (root == null) {
                    throw MissingRoot(configuration.MachineName);
                }
                WriteLogAndSource(root, configuration, findSourceLog);
                return true;
            });
        });
    }

    internal static void WriteLogAndSource(
        RegistryKey root,
        ClassicEventSourceConfiguration configuration,
        Func<string, string?> findSourceLog) {

        string logName = configuration.LogName;
        RegistryKey? log = root.OpenSubKey(logName, writable: true);
        bool isWritten = false;
        try {
            if (log == null) {
                CheckNewLogName(logName, findSourceLog);
                log = root.CreateSubKey(logName);
                SetLogDefaults(log);
                // Windows expects each log to have a source with its own name.
                WriteSource(log, logName, configuration);
                isWritten = string.Equals(logName, configuration.SourceName, StringComparison.OrdinalIgnoreCase);
            }
            if (!isWritten) {
                SetLogDefaults(log);
                WriteSource(log, configuration.SourceName, configuration);
            }
        } finally {
            log?.Dispose();
        }
    }

    /// <summary>Clears a log and removes it with all its sources.</summary>
    internal static void DeleteLog(string logName, string? machineName) => UseLock(() => UseRoot(
        machineName,
        writable: true,
        root => {
            if (root == null) {
                throw MissingRoot(machineName);
            }
            if (!IsLogName(logName)) {
                throw MissingLog(logName, machineName);
            }
            string? file;
            using (RegistryKey log = root.OpenSubKey(logName, writable: false) ?? throw MissingLog(logName, machineName)) {
                file = log.GetValue("File") as string;
            }
            // Its file can outlive the log, so the events are removed first.
            ClearLog(logName, machineName);
            if (file != null && EventLogTarget.IsLocalMachine(machineName)) {
                try {
                    File.Delete(file);
                } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
                    // The service usually still has it open.
                }
            }
            root.DeleteSubKeyTree(logName);
            return true;
        }));

    /// <summary>Removes a source from its log.</summary>
    internal static void DeleteSource(string sourceName, string? machineName, Func<string, string?> findSourceLog) => UseLock(() => {
        string logName = findSourceLog(sourceName) ??
            throw new InvalidOperationException($"Event source '{sourceName}' is not registered.");
        if (string.Equals(logName, sourceName, StringComparison.OrdinalIgnoreCase)) {
            throw new InvalidOperationException(
                $"Event source '{sourceName}' has the name of its log, so it stays as long as the log.");
        }
        return UseLog(logName, machineName, writable: true, log => {
            log.DeleteSubKeyTree(sourceName);
            return true;
        });
    });

    private static T UseLog<T>(string logName, string? machineName, bool writable, Func<RegistryKey, T> use) =>
        UseRoot(machineName, writable, root => {
            using RegistryKey log = (IsLogName(logName) ? root?.OpenSubKey(logName, writable) : null) ?? throw MissingLog(logName, machineName);
            return use(log);
        });

    private static T UseLock<T>(Func<T> action) {
        using Mutex mutex = OpenLock();
        try {
            mutex.WaitOne();
        } catch (AbandonedMutexException) {
            // The previous holder ended without releasing it, and this thread has it now.
        }
        try {
            return action();
        } finally {
            mutex.ReleaseMutex();
        }
    }

    // Other accounts use the lock too, so the first one to create it lets them in.
    private static Mutex OpenLock() {
        var security = new MutexSecurity();
        security.AddAccessRule(new MutexAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            MutexRights.Synchronize | MutexRights.Modify,
            AccessControlType.Allow));
#if NET472
        try {
            return new Mutex(false, LockName, out _, security);
        } catch (UnauthorizedAccessException) {
            return Mutex.OpenExisting(LockName, MutexRights.Synchronize | MutexRights.Modify);
        }
#else
        try {
            return MutexAcl.Create(false, LockName, out _, security);
        } catch (UnauthorizedAccessException) {
            return MutexAcl.OpenExisting(LockName, MutexRights.Synchronize | MutexRights.Modify);
        }
#endif
    }

    private static void CheckNewLogName(string logName, Func<string, string?> findSourceLog) {
        if (logName.ToUpperInvariant() is "APPEVENT" or "SECEVENT" or "SYSEVENT") {
            throw new ArgumentException($"The log name '{logName}' is reserved by Windows.");
        }
        if (findSourceLog(logName) != null) {
            throw new ArgumentException($"A log cannot be named '{logName}', because an event source has that name.");
        }
    }

    // Existing values stay, also those of the logs of Windows itself.
    private static void SetLogDefaults(RegistryKey log) {
        if (log.GetValue("MaxSize") == null) {
            log.SetValue("MaxSize", DefaultMaximumBytes, RegistryValueKind.DWord);
        }
        if (log.GetValue("AutoBackupLogFiles") == null) {
            log.SetValue("AutoBackupLogFiles", 0, RegistryValueKind.DWord);
        }
    }

    private static void WriteSource(RegistryKey log, string sourceName, ClassicEventSourceConfiguration configuration) {
        using RegistryKey source = log.CreateSubKey(sourceName);
        source.SetValue(
            "EventMessageFile",
            string.IsNullOrWhiteSpace(configuration.MessageResourceFile)
                ? GetDefaultMessageFile(configuration.MachineName)
                : GetResourcePath(configuration.MessageResourceFile!),
            RegistryValueKind.ExpandString);
        if (!string.IsNullOrWhiteSpace(configuration.ParameterResourceFile)) {
            source.SetValue("ParameterMessageFile", GetResourcePath(configuration.ParameterResourceFile!), RegistryValueKind.ExpandString);
        }
        if (!string.IsNullOrWhiteSpace(configuration.CategoryResourceFile)) {
            source.SetValue("CategoryMessageFile", GetResourcePath(configuration.CategoryResourceFile!), RegistryValueKind.ExpandString);
            source.SetValue("CategoryCount", configuration.CategoryCount, RegistryValueKind.DWord);
        }
    }

    private static string GetResourcePath(string path) => path[0] == '%' ? path : Path.GetFullPath(path);

    /// <summary>
    /// Returns the message file of the .NET Framework that Windows includes. It shows the first insertion string for each
    /// event number.
    /// </summary>
    private static string GetDefaultMessageFile(string? machineName) {
        using RegistryKey? remoteMachine = EventLogTarget.IsLocalMachine(machineName)
            ? null
            : RegistryKey.OpenRemoteBaseKey(RegistryHive.LocalMachine, machineName!);
        using RegistryKey? framework = (remoteMachine ?? Registry.LocalMachine).OpenSubKey(@"SOFTWARE\Microsoft\.NETFramework", writable: false);
        string root = framework?.GetValue("InstallRoot") is string { Length: > 0 } installed
            ? installed
            : @"%SystemRoot%\Microsoft.NET\Framework64\";
        return Path.Combine(root, "v4.0.30319", "EventLogMessages.dll");
    }

    private static string? ReadDisplayName(RegistryKey log) {
        if (log.GetValue("DisplayNameFile") is not string files || log.GetValue("DisplayNameID") is not int message) {
            return null;
        }
        return files.Split(';')
            .Where(static file => file.Length > 0)
            .Select(file => ClassicEventNativeMethods.ReadMessage(file, message))
            .FirstOrDefault(static text => text != null);
    }

    // The older ClearEventLog function clears the Application log when Windows doesn't know the name. This one never does.
    private static void ClearLog(string logName, string? machineName) {
        using EventLogSession? remote = EventLogTarget.IsLocalMachine(machineName) ? null : new EventLogSession(machineName!);
        if (WindowsEventNativeMethods.EvtClearLog((remote ?? EventLogSession.Local).Handle, logName, null, 0)) {
            return;
        }
        int error = Marshal.GetLastWin32Error();
        // A log the service has not loaded has no events, and its file may not exist yet.
        if (error is not (ErrorFileNotFound or ErrorChannelNotFound)) {
            throw new Win32Exception(error);
        }
    }

    private static InvalidOperationException MissingRoot(string? machineName) =>
        new($"The registry key of the event logs on '{Describe(machineName)}' could not be opened: {RootPath}.");

    private static InvalidOperationException MissingLog(string logName, string? machineName) =>
        new($"The classic log '{logName}' does not exist on '{Describe(machineName)}'.");

    private static string Describe(string? machineName) =>
        EventLogTarget.IsLocalMachine(machineName) ? EventLogTarget.LocalMachineName : machineName!;
}
