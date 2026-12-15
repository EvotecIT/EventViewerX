using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

internal static partial class EventIssueCatalog {
    private const string StorageArea = "Storage";
    private const string HardwareArea = "Hardware";
    private const string StabilityArea = "Windows stability";
    private const string WindowsUpdateClient = "Microsoft-Windows-WindowsUpdateClient";

    private static readonly string[] DiskDevice = { "DeviceName", "Device", "NoNameA0" };
    private static readonly string[] UpdateError = { "ErrorCode", "Reason" };

    private static IEnumerable<EventIssueDefinition> WindowsRules() {
        yield return Problem("disk-failing", StorageArea, "disk", new[] { 7, 52 }, (events, text) => {
            bool predicted = events.Only(52).Count > 0;
            text.Title = predicted
                ? $"{DiskName(events)} reports that it is about to fail{events.OnComputers}"
                : $"{DiskName(events)} has unreadable blocks{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Critical;
            text.Impact = "Data on this disk is at risk, and the disk can fail without further warning.";
            text.LikelyCause = "The disk itself is wearing out or damaged.";
            text.Step("Back up the data on this disk now and check that the backup can be read.");
            text.Step("Match the disk number to the physical disk and replace it.");
        }).GroupBy(DiskDevice).OnEachComputer();

        yield return Problem("disk-retries", StorageArea, "disk", new[] { 11, 51, 153 }, (events, text) => {
            text.Title = $"{DiskName(events)} was slow or failed to answer {events.Times}{events.OnComputers}";
            text.Severity = events.Count >= 10 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = "Windows had to repeat reads and writes, so applications stall and some data may not have been written.";
            text.LikelyCause = "The path to the disk is unreliable: a cable, controller, storage network or overloaded virtual storage. A disk starting to fail looks the same.";
            text.Step("Check the disk's health in the vendor's tool, or on the storage system if the computer is virtual.");
            text.Step("Update the storage controller's driver and firmware.");
        }).GroupBy(DiskDevice).OnEachComputer();

        yield return Problem("storage-reset", StorageArea, "storahci", new[] { 129 }, (events, text) => {
            text.Title = $"Windows had to reset a storage device {events.Times}{events.OnComputers}";
            text.Severity = events.Count >= 10 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = "The computer freezes for a while each time, because nothing can be read or written during a reset.";
            text.LikelyCause = "The disk or its controller stopped answering. Firmware, drivers and power-saving settings are common reasons.";
            text.Fact("Driver", events.Rows[0].Provider);
            text.Fact("Device", events.Summary(DiskDevice));
            text.Step("Update the disk's firmware and the storage driver.");
            text.Step("Check the disk's health in the vendor's tool.");
        }).Also("stornvme", 129).Also("iaStorA", 129).Also("iaStorAC", 129).Also("iaStorVD", 129).OnEachComputer();

        yield return Problem("file-system-damage", StorageArea, "Ntfs", new[] { 55, 98 }, (events, text) => {
            text.Title = $"The file system on {events.Subject ?? "a volume"} is damaged{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Some files or folders may be unreadable until the volume is repaired.";
            text.LikelyCause = "Usually a failing disk, or a computer that lost power while writing.";
            text.Step("Back up the volume before repairing it.");
            text.Step(events.Subject is { Length: 2 } volume && volume[1] == ':'
                ? $"Run chkdsk {volume} /scan, then chkdsk {volume} /spotfix in a maintenance window if it finds errors."
                : "Run chkdsk with /scan on the volume, then with /spotfix in a maintenance window if it finds errors.");
            text.Step("Check the disk underneath for hardware errors.");
        }).Also("Microsoft-Windows-Ntfs", 55, 98).GroupBy("VolumeName", "DriveName", "NoNameA1", "DeviceName").OnEachComputer()
            .When(static row => row.EventId != 98 || row.LevelValue is 1 or 2 or 3);

        yield return Problem("disk-full", StorageArea, "srv", new[] { 2013 }, (events, text) => {
            text.Title = $"A volume is nearly full{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Applications, updates and logs fail once there is no space left.";
            text.Step("Free space or extend the volume, then find out what is growing.");
        }).OnEachComputer();

        yield return Problem("shadow-copy", StorageArea, "VSS", new[] { 8193, 12289, 12293 }, (events, text) => {
            text.Title = $"Volume Shadow Copy failed {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "Backups that rely on shadow copies may have failed or been incomplete.";
            text.Step("Check the result of the last backup on these computers.");
            text.Step("Run vssadmin list writers and restart the service behind any writer that reports an error.");
        });

        yield return Problem("hardware-fatal", HardwareArea, "Microsoft-Windows-WHEA-Logger", new[] { 18, 46 }, (events, text) => {
            text.Title = $"The hardware reported a fatal error {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Critical;
            text.Impact = "Windows can't continue after this kind of error, so the computer stopped or restarted.";
            text.LikelyCause = "A fault in the processor, memory or mainboard, or settings such as overclocking.";
            text.Step("Check the computer's hardware log (iDRAC, iLO or similar) for the component at fault.");
            text.Step("Update the firmware and run the vendor's hardware test.");
        }).OnEachComputer();

        yield return Problem("hardware-corrected", HardwareArea, "Microsoft-Windows-WHEA-Logger", new[] { 17, 19, 47 }, (events, text) => {
            text.Title = $"The hardware corrected an error {events.Times}{events.OnComputers}";
            text.Severity = events.Count >= 10 ? EventDetectionSeverity.Medium : EventDetectionSeverity.Low;
            text.Impact = "Nothing was lost, but a rising number of corrected errors often comes before a failure.";
            text.Step("Watch whether the number grows, and check the hardware log for the component.");
            text.Step("Update firmware and chipset drivers.");
        }).OnEachComputer();

        yield return Problem("stop-error", StabilityArea, "Microsoft-Windows-WER-SystemErrorReporting", new[] { 1001 }, (events, text) => {
            text.Title = $"Windows crashed with a blue screen {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Everyone using the computer was cut off and unsaved work was lost.";
            text.LikelyCause = StopMeaning(events.Subject) ?? "Most stop errors come from a driver or from hardware.";
            text.Fact("Stop code", events.Subject);
            text.Fact("Memory dump", events.Summary(new[] { "DumpFile", "param2" }, maximum: 2));
            text.Step("Open the memory dump in WinDbg and run !analyze -v to see which driver is named.");
            text.Step("Undo or update the driver or update that was installed just before the first crash.");
        }).Also("BugCheck", 1001).GroupBy("BugCheckCode", "StopCode", "param1").NameBy(StopCode);

        yield return Problem("unexpected-restart", StabilityArea, "Microsoft-Windows-Kernel-Power", new[] { 41 }, (events, text) => {
            int crashes = events.Rows.Count(static row => NormalizeHex(Field(row, "BugcheckCode")) is { } code && code.Trim('0').Length > 0);
            text.Title = $"Windows restarted without shutting down {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "The computer went down without closing applications, which interrupts users and can damage open files.";
            text.LikelyCause = crashes == 0 ? "The restart event names no stop error, which points to lost power, a forced reset or a complete freeze."
                : crashes == events.Count ? "It followed a Windows stop error (blue screen)."
                : $"{Number(crashes)} of the restarts followed a Windows stop error (blue screen).";
            text.Step(crashes > 0
                ? "Start with the stop error's memory dump."
                : "Check power, the UPS and, for a virtual machine, what happened on its host at these times.");
            text.Step("Compare the times across computers. Restarts at the same moment share a cause outside Windows.");
        }).Related("EventLog", 6008).Within(TimeSpan.FromMinutes(10));

        yield return Problem("update-failed", "Windows Update", WindowsUpdateClient, new[] { 20 }, (events, text) => {
            text.Title = $"{(events.Subject == null ? "An update" : Shorten(events.Subject, 90))} failed to install {events.Times}{events.OnComputers}";
            text.Severity = events.Computers.Count >= 5 || events.Count >= 10 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = "These computers stay without the fixes in this update.";
            string? code = NormalizeHex(events.Common(UpdateError));
            text.LikelyCause = UpdateErrorMeaning(code) ?? string.Empty;
            text.Fact("Error", events.Summary(UpdateError));
            text.Step(code == "80070070"
                ? "Free disk space on the system drive and install the update again."
                : "Run DISM /Online /Cleanup-Image /RestoreHealth, restart, and install the update again.");
            text.Step("If it still fails, look up the error code together with the KB number.");
        // Long titles of different updates often differ only in the KB number at the end.
        }).GroupBy("UpdateTitle", "KB");

        yield return Problem("dcom-permission", StabilityArea, "Microsoft-Windows-DistributedCOM", new[] { 10016 }, (events, text) => {
            text.Title = $"DCOM permission warnings, logged {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Informational;
            text.Impact = "No effect on people or services. Windows components log this by design and carry on with a different permission.";
            text.LikelyCause = "Microsoft documents these events as expected and advises against changing the permissions.";
            text.Step("Nothing to fix. Leave them out of monitoring unless an application is actually failing.");
        });
    }

    private static string DiskName(EventIssueContext events) {
        if (events.Subject is not { } device) {
            return "A disk";
        }
        const string marker = "Harddisk";
        int start = device.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        string digits = start < 0 ? string.Empty : new string(device.Substring(start + marker.Length).TakeWhile(char.IsDigit).ToArray());
        return "Disk " + (digits.Length == 0 ? device : digits);
    }

    private static string StopCode(string value) {
        string text = value.Trim();
        int end = text.IndexOfAny(new[] { ' ', '(' });
        return end > 0 ? text.Substring(0, end) : text;
    }

    private static string? StopMeaning(string? code) => NormalizeHex(code)?.TrimStart('0') switch {
        "a" => "A driver used memory it shouldn't have (IRQL_NOT_LESS_OR_EQUAL).",
        "1a" => "Windows found damaged memory structures (MEMORY_MANAGEMENT). Faulty memory or a driver is the usual reason.",
        "1e" => "A driver or Windows component failed in a way Windows couldn't handle (KMODE_EXCEPTION_NOT_HANDLED).",
        "3b" => "A driver or system service failed (SYSTEM_SERVICE_EXCEPTION).",
        "50" => "A driver or faulty memory caused a read from an invalid address (PAGE_FAULT_IN_NONPAGED_AREA).",
        "7a" => "Windows couldn't read its own data back from disk (KERNEL_DATA_INPAGE_ERROR). Check the disk first.",
        "7e" => "A driver failed (SYSTEM_THREAD_EXCEPTION_NOT_HANDLED).",
        "9f" => "A driver didn't handle sleep or wake correctly (DRIVER_POWER_STATE_FAILURE).",
        "d1" => "A driver used memory it shouldn't have (DRIVER_IRQL_NOT_LESS_OR_EQUAL).",
        "ef" => "A process Windows can't run without ended (CRITICAL_PROCESS_DIED).",
        "116" => "The graphics driver stopped responding (VIDEO_TDR_FAILURE).",
        "124" => "The hardware reported a fatal error (WHEA_UNCORRECTABLE_ERROR).",
        "133" => "A driver kept the processor busy for too long (DPC_WATCHDOG_VIOLATION).",
        "139" => "Windows found corrupted kernel data (KERNEL_SECURITY_CHECK_FAILURE), usually because of a driver.",
        _ => null
    };

    private static string? UpdateErrorMeaning(string? code) => code switch {
        "80070002" or "80070003" => "Files the update needs are missing from the update cache.",
        "80070005" => "Access was denied during the installation. Security software is a common reason.",
        "80070020" => "Another program had a file open that the update needed to replace.",
        "80070070" => "There wasn't enough free disk space.",
        "800f081f" => "Windows couldn't find the source files it needed to repair a component.",
        "800f0922" => "The installation couldn't finish, often because the system reserved partition is too small.",
        "80073712" => "The Windows component store is damaged.",
        "8024402c" or "80072ee2" or "80072efd" => "The computer couldn't reach the update server.",
        _ => null
    };
}
