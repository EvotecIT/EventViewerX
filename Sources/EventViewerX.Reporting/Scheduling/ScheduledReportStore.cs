using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Keeps each report in its own folder: the setup, which only administrators can change, and below it what its runs remember.</summary>
internal sealed class ScheduledReportStore {
    private const string PlanFile = "report.json";
    private const string PasswordFile = "mail.bin";
    private const string LogoFile = "logo.bin";
    private readonly IScheduledReportGuard _guard;

    internal ScheduledReportStore(string? root = null, IScheduledReportGuard? guard = null) {
        Root = Path.GetFullPath(root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "EventViewerX", "ScheduledReports"));
        _guard = guard ?? new ScheduledReportGuard();
    }

    internal string Root { get; }

    private string GetFolder(string name) => Path.Combine(Root, ScheduledReportPlanValidator.RequireName(name));
    private string GetStateFolder(string name) => Path.Combine(GetFolder(name), "state");
    // A setup that is being tested waits here and replaces the current one only when the test succeeds.
    private string GetSetupFolder(string name, bool isNew) => isNew ? Path.Combine(GetFolder(name), "new") : GetFolder(name);

    internal string GetProgressPath(string name) => Path.Combine(GetStateFolder(name), "progress.json");

    /// <summary>Lists the reports that have a setup.</summary>
    internal IReadOnlyList<string> GetNames() {
        if (!Directory.Exists(Root)) { return Array.Empty<string>(); }
        _guard.Verify(Root, null);
        return new DirectoryInfo(Root).GetDirectories().Select(static folder => folder.Name)
            .Where(name => name[0] != '.' && File.Exists(Path.Combine(Root, name, PlanFile)))
            .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal bool Exists(string name) => File.Exists(Path.Combine(GetFolder(name), PlanFile));
    internal bool HasNew(string name) => Directory.Exists(GetSetupFolder(name, isNew: true));
    internal bool HasFolder(string name) => Directory.Exists(GetFolder(name));

    internal static FileNotFoundException NotFound(string name) =>
        new($"There is no scheduled report named '{name}' on this computer. Get-EVXReport lists the reports, and Register-EVXReport creates one.");

    /// <summary>Reads a setup after checking that only administrators could have written it.</summary>
    internal ScheduledReportSetup Read(string name, bool isNew = false) {
        string folder = GetFolder(name), setup = GetSetupFolder(name, isNew);
        string path = Path.Combine(setup, PlanFile);
        if (Directory.Exists(folder)) {
            _guard.Verify(Root, folder);
            if (isNew && Directory.Exists(setup)) { _guard.Verify(Root, setup); }
        }
        if (!File.Exists(path)) {
            throw NotFound(name);
        }
        ScheduledReportPlan plan;
        try {
            plan = ReadJson(path, ScheduledReportJsonContext.Default.ScheduledReportPlan) ?? throw new JsonException("The file is empty.");
        } catch (JsonException exception) {
            throw new InvalidDataException($"The setup of report '{name}' is damaged. Register it again. {exception.Message}", exception);
        }
        string passwordPath = Path.Combine(setup, PasswordFile), logoPath = Path.Combine(setup, LogoFile);
        byte[]? password = File.Exists(passwordPath) ? File.ReadAllBytes(passwordPath) : null;
        ScheduledReportPlanValidator.Validate(plan, password != null);
        if (!string.Equals(plan.Name, name, StringComparison.OrdinalIgnoreCase)) {
            throw new InvalidDataException($"The setup in '{folder}' belongs to report '{plan.Name}'. Register '{name}' again.");
        }
        return new ScheduledReportSetup(plan, password, plan.Deliveries.Mail?.HasLogo == true && File.Exists(logoPath) ? File.ReadAllBytes(logoPath) : null);
    }

    /// <summary>Writes a new setup beside the current one, which stays in use.</summary>
    internal void WriteNew(ScheduledReportSetup setup) {
        string name = setup.Plan.Name;
        var accounts = GetPlans().Where(plan => !string.Equals(plan.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(static plan => plan.RunAs).Append(setup.Plan.RunAs)
            .Append(TryRead(name)?.Plan.RunAs)
            .Where(static account => account != null).Select(static account => account!);
        _guard.Prepare(Root, accounts);
        // The current setup stays in use until the new one has passed its test, so both accounts need access until then.
        _guard.PrepareReport(GetFolder(name), GetStateFolder(name), Accounts(TryRead(name), setup));
        DiscardNew(name);
        string folder = GetSetupFolder(name, isNew: true);
        Directory.CreateDirectory(folder);
        WriteSetup(folder, setup);
        TryDelete(GetResultPath(name, isTest: true, isNew: true));
        // The account of the report makes the same checks, but it could not explain here what it found.
        Read(name, isNew: true);
    }

    /// <summary>Makes the tested setup the current one, and undoes that when the following step fails.</summary>
    internal void ActivateNew(string name, Action schedule) {
        // The process of the test writes its result before it ends, so the lock can be busy for another moment.
        SpinWait.SpinUntil(() => {
            using IDisposable? free = TryLock(name);
            if (free == null) { Thread.Sleep(100); }
            return free != null;
        }, TimeSpan.FromSeconds(15));
        using IDisposable running = Lock(name);
        ScheduledReportSetup next = Read(name, isNew: true);
        ScheduledReportSetup? previous = TryRead(name);
        try {
            WriteSetup(GetFolder(name), next);
            _guard.PrepareReport(GetFolder(name), GetStateFolder(name), Accounts(next));
            // The schedule comes last, because only the steps before it can be undone.
            schedule();
        } catch {
            if (previous != null) {
                WriteSetup(GetFolder(name), previous);
                _guard.PrepareReport(GetFolder(name), GetStateFolder(name), Accounts(previous));
            } else {
                TryDelete(Path.Combine(GetFolder(name), PlanFile));
            }
            throw;
        }
        try {
            DiscardNew(name);
            string test = GetResultPath(name, isTest: true, isNew: true);
            if (File.Exists(test)) { FilePublication.WriteText(GetResultPath(name, isTest: true, isNew: false), File.ReadAllText(test), isOwned: true); }
            TryDelete(test);
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException) {
            // The new setup is already in use, so it must not look like a failure. The next change removes what is left.
        }
    }

    /// <summary>Removes a setup that didn't pass its test, and gives the account of the current one its access back.</summary>
    internal void RejectNew(string name) {
        DiscardNew(name);
        TryDelete(GetResultPath(name, isTest: true, isNew: true));
        if (Exists(name)) {
            _guard.PrepareReport(GetFolder(name), GetStateFolder(name), Accounts(TryRead(name)));
            return;
        }
        try {
            Delete(name);
        } catch (IOException) {
            // A test that was just stopped can still have a file open. An empty folder does no harm.
        }
    }

    /// <summary>Deletes the schedule, the setup, the password and the positions. The saved reports are somewhere else and stay.</summary>
    internal void Delete(string name, Action? unschedule = null) {
        string folder = GetFolder(name);
        if (!Directory.Exists(folder)) {
            unschedule?.Invoke();
            return;
        }
        _guard.Verify(Root, folder);
        // Windows doesn't move a folder while a file in it is open, so a report stays complete or is gone.
        string removed = Path.Combine(Root, ".removed-" + Guid.NewGuid().ToString("N"));
        try {
            Directory.Move(folder, removed);
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            throw new IOException($"Report '{name}' wasn't removed, because its folder '{folder}' can't be moved. Close the programs that have a file in it open and try again. {exception.Message}", exception);
        }
        try {
            unschedule?.Invoke();
        } catch {
            Directory.Move(removed, folder);
            throw;
        }
        try {
            Directory.Delete(removed, recursive: true);
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            throw new IOException($"Report '{name}' was removed, but its old setup is left in '{removed}'. Delete that folder yourself. {exception.Message}", exception);
        }
    }

    /// <summary>
    /// Lets only one report change at a time, from writing the new setup until it is in use. All reports share the access
    /// rules of the root, and a change would take them from the account that another report is being tested with. The test
    /// needs the lock of the runs, so this is another one. Names start with a letter or digit, so the file can't be a report.
    /// </summary>
    internal IDisposable LockSetup() {
        string path = Path.Combine(Root, ".setup.lock");
        if (Directory.Exists(Root)) { _guard.Verify(Root, null); } else { _guard.Prepare(Root, Array.Empty<string>()); }
        try {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        } catch (IOException exception) when ((exception.HResult & 0xFFFF) is 32 or 33) {
            throw new InvalidOperationException("A scheduled report is being registered or removed on this computer right now. Wait until that is finished and try again.");
        }
    }

    /// <summary>Lets only one run of a report work at a time.</summary>
    internal IDisposable Lock(string name) => TryLock(name) ??
        throw new InvalidOperationException($"Report '{name}' is being created right now. Wait until it is finished and try again.");

    internal IDisposable? TryLock(string name) {
        Directory.CreateDirectory(GetStateFolder(name));
        try {
            return new FileStream(Path.Combine(GetStateFolder(name), "run.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        } catch (IOException exception) when ((exception.HResult & 0xFFFF) is 32 or 33) {
            return null;
        }
    }

    internal ScheduledReportRunResult? ReadResult(string name, bool isTest, bool isNew = false) {
        string path = GetResultPath(name, isTest, isNew);
        try {
            return File.Exists(path) ? ReadJson(path, ScheduledReportJsonContext.Default.ScheduledReportRunResult) : null;
        } catch (Exception exception) when (exception is JsonException or IOException) {
            return null;
        }
    }

    internal void WriteResult(ScheduledReportRunResult result, bool isNew = false) =>
        WriteJson(GetResultPath(result.Name, result.Test, isNew), result, ScheduledReportJsonContext.Default.ScheduledReportRunResult);

    internal ScheduledReportProgress ReadProgress(string name) {
        string path = GetProgressPath(name);
        return File.Exists(path) ? ReadJson(path, ScheduledReportJsonContext.Default.ScheduledReportProgress) ?? new() : new();
    }

    internal void WriteProgress(string name, ScheduledReportProgress progress) =>
        WriteJson(GetProgressPath(name), progress, ScheduledReportJsonContext.Default.ScheduledReportProgress);

    /// <summary>Returns an empty folder that nobody else can write to, in which the files of a run are created.</summary>
    internal string CreateWorkFolder(string name) {
        string folder = Path.Combine(GetStateFolder(name), "work");
        DeleteWorkFolder(name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    internal void DeleteWorkFolder(string name) {
        string folder = Path.Combine(GetStateFolder(name), "work");
        if (Directory.Exists(folder)) { Directory.Delete(folder, recursive: true); }
    }

    private string GetResultPath(string name, bool isTest, bool isNew) =>
        Path.Combine(GetStateFolder(name), isNew ? "new-test.json" : isTest ? "test.json" : "run.json");

    private IEnumerable<ScheduledReportPlan> GetPlans() {
        foreach (string name in GetNames()) {
            if (TryRead(name) is { } setup) { yield return setup.Plan; }
        }
    }

    // A damaged setup of one report must not keep the others from working.
    private ScheduledReportSetup? TryRead(string name) {
        try {
            return Read(name);
        } catch (Exception exception) when (exception is FileNotFoundException or InvalidDataException or ArgumentException or NotSupportedException) {
            return null;
        }
    }

    private static string[] Accounts(params ScheduledReportSetup?[] setups) => setups.Select(static setup => setup?.Plan.RunAs)
        .Where(static account => account != null).Select(static account => account!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private void DiscardNew(string name) {
        string folder = GetSetupFolder(name, isNew: true);
        if (Directory.Exists(folder)) { Directory.Delete(folder, recursive: true); }
    }

    private static void WriteSetup(string folder, ScheduledReportSetup setup) {
        WriteBytes(Path.Combine(folder, PasswordFile), setup.ProtectedPassword);
        WriteBytes(Path.Combine(folder, LogoFile), setup.Logo);
        WriteJson(Path.Combine(folder, PlanFile), setup.Plan, ScheduledReportJsonContext.Default.ScheduledReportPlan);
    }

    private static void WriteBytes(string path, byte[]? content) {
        if (content == null) {
            File.Delete(path);
        } else {
            File.WriteAllBytes(path, content);
        }
    }

    private static T? ReadJson<T>(string path, JsonTypeInfo<T> type) => JsonSerializer.Deserialize(File.ReadAllText(path), type);

    // The locks of this store keep other writers away. Any user could take the reservation that FilePublication makes for the computer.
    private static void WriteJson<T>(string path, T value, JsonTypeInfo<T> type) => FilePublication.WriteText(path, JsonSerializer.Serialize(value, type), isOwned: true);

    private static void TryDelete(string path) {
        try {
            File.Delete(path);
        } catch (DirectoryNotFoundException) {
        }
    }
}

/// <summary>A plan together with what isn't part of its text.</summary>
internal sealed class ScheduledReportSetup {
    internal ScheduledReportSetup(ScheduledReportPlan plan, byte[]? protectedPassword, byte[]? logo) {
        Plan = plan;
        ProtectedPassword = protectedPassword;
        Logo = logo;
    }

    internal ScheduledReportPlan Plan { get; }
    internal byte[]? ProtectedPassword { get; }
    internal byte[]? Logo { get; }
}
