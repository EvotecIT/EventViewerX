using System.Runtime.InteropServices;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Registers, lists, runs and removes the scheduled reports of this computer.</summary>
/// <remarks>
/// The setups are in <c>%ProgramData%\EventViewerX\ScheduledReports</c>, which only administrators can change. Registering and
/// removing reports needs administrator rights and the Task Scheduler of Windows.
/// </remarks>
public sealed class ScheduledReportManager {
    private static readonly TimeSpan ScheduledPatience = TimeSpan.FromMinutes(30);
    private const int TaskHasNotRun = 0x41303;
    private const int TaskIsRunning = 0x41301;
    private readonly ScheduledReportStore _store;
    private readonly IReportTaskScheduler _scheduler;
    private readonly ScheduledReportRunner _runner;
    private readonly Action<string?> _requireSafe;
    private readonly TimeSpan _testTimeout;
    private readonly TimeSpan _pollInterval;

    /// <summary>Uses the reports of this computer.</summary>
    public ScheduledReportManager() : this(new ScheduledReportStore(), new ReportTaskScheduler(), new ScheduledReportLogs(), RequireSafe, TimeSpan.FromMinutes(5), TimeSpan.FromMilliseconds(500)) { }

    internal ScheduledReportManager(ScheduledReportStore store, IReportTaskScheduler scheduler, IScheduledReportLogs logs, Action<string?> requireSafe, TimeSpan testTimeout, TimeSpan pollInterval) {
        _store = store;
        _scheduler = scheduler;
        _runner = new ScheduledReportRunner(store, logs);
        _requireSafe = requireSafe;
        _testTimeout = testTimeout;
        _pollInterval = pollInterval;
    }

    /// <summary>Checks a setup without changing anything, and throws when something in it can't work.</summary>
    /// <param name="plan">Setup to check.</param>
    /// <param name="options">Password, logo and module.</param>
    public static void Validate(ScheduledReportPlan plan, ScheduledReportRegistration options) {
        if (plan == null) { throw new ArgumentNullException(nameof(plan)); }
        if (options == null) { throw new ArgumentNullException(nameof(options)); }
        ScheduledReportPlanValidator.Validate(plan, options.Secret != null);
        if (options.MailSettings is { } settings) { ScheduledReportMailSetting.Validate(settings); }
        if (options.Logo is { } logo) {
            if (plan.Deliveries.Mail == null) { throw new ArgumentException("The logo is shown in the email, so the report needs an address to send it to."); }
            if (logo.Length > EmailLogo.MaximumBytes) { throw new ArgumentException("The logo is larger than 1 MB. Use a smaller image, because every email carries it."); }
            if (EmailLogo.Identify(logo) == null) { throw new ArgumentException("The logo has to be a PNG, JPG or GIF image."); }
        }
    }

    /// <summary>
    /// Explains why this process can't register reports, such as missing administrator rights or a module that a normal
    /// user could change. Returns null when it can.
    /// </summary>
    /// <param name="moduleFolder">Folder of the module that the scheduled task loads.</param>
    /// <param name="plan">Setup of the report.</param>
    public string? FindObstacle(string moduleFolder, ScheduledReportPlan plan) {
        if (plan == null) { throw new ArgumentNullException(nameof(plan)); }
        try {
            RequireModules(moduleFolder, plan);
            return null;
        } catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException) {
            return exception.Message;
        }
    }

    /// <summary>
    /// Creates a scheduled report or replaces the one with the same name. Windows first runs the new setup once, the way it
    /// will run it later. Only when that worked does the report get its schedule.
    /// </summary>
    /// <param name="plan">Setup of the report.</param>
    /// <param name="options">Password, logo and module.</param>
    /// <param name="cancellationToken">Stops waiting for the test. A report that existed before stays as it was.</param>
    /// <returns>The report and how its test ended. A failed test isn't an exception.</returns>
    public async Task<ScheduledReportRegistrationResult> RegisterAsync(ScheduledReportPlan plan, ScheduledReportRegistration options, CancellationToken cancellationToken = default) {
        Validate(plan, options);
        RequireModules(options.ModuleFolder, plan);
        string name = plan.Name;
        using IDisposable changing = _store.LockSetup();
        if (_store.Exists(name)) {
            using (_store.Lock(name)) { }
        }
        ReportTaskState? current = _scheduler.Get(name);
        if (plan.Deliveries.Mail is { } mail) { mail.HasLogo = options.Logo != null; }
        string module = ScheduledReportModule.GetImportPath(options.ModuleFolder);
        try {
            _store.WriteNew(new ScheduledReportSetup(plan, options.Secret == null ? null : MachineSecret.Protect(options.Secret), options.Logo));
            ScheduledReportRunResult? test = options.SkipTest ? null : await TestAsync(plan, module, cancellationToken).ConfigureAwait(false);
            bool schedule = test?.Succeeded != false;
            if (schedule) {
                _store.ActivateNew(name, () => {
                    _scheduler.Register(name, ScheduledReportTask.CreateXml(plan, module, testNew: false, DateTime.Now), plan.RunAs);
                    RememberRegistration(plan);
                });
            } else if (current == null) {
                // Without a schedule nothing depends on the setup, and it can be tested again after the problem is solved.
                _store.ActivateNew(name, static () => { });
            } else {
                _store.RejectNew(name);
            }
            return new ScheduledReportRegistrationResult(Describe(name), test, isApplied: schedule || current == null);
        } catch when (_store.HasNew(name)) {
            _store.RejectNew(name);
            throw;
        }
    }

    /// <summary>Lists the names of the scheduled reports of this computer.</summary>
    public IReadOnlyList<string> GetNames() {
        RequireWindows();
        return _store.GetNames();
    }

    /// <summary>Returns one scheduled report with its last and next run.</summary>
    /// <param name="name">Name of the report.</param>
    /// <exception cref="FileNotFoundException">There is no report with this name.</exception>
    public ScheduledReportInfo Get(string name) {
        RequireWindows();
        return Describe(name);
    }

    /// <summary>Creates a report now. This is also what the scheduled task does.</summary>
    /// <param name="name">Name of the report.</param>
    /// <param name="test">Reads the last 24 hours, marks the email as a test and leaves the next report as it would have been.</param>
    /// <param name="cancellationToken">Stops the run. The next report then has the same events.</param>
    /// <returns>What was read, saved and sent. A problem is in <see cref="ScheduledReportRunResult.Error"/>.</returns>
    public Task<ScheduledReportRunResult> RunAsync(string name, bool test = false, CancellationToken cancellationToken = default) {
        RequireWindows();
        return _runner.RunAsync(name, test, isNew: false, cancellationToken);
    }

    /// <summary>Creates a report on schedule. It waits while the same report is being tested or created, because there is no second chance until the next day.</summary>
    internal Task<ScheduledReportRunResult> RunScheduledAsync(string name, CancellationToken cancellationToken) {
        RequireWindows();
        return _runner.RunAsync(name, isTest: false, isNew: false, cancellationToken, ScheduledPatience);
    }

    /// <summary>Tests the setup that waits for its test. Only the task that <see cref="RegisterAsync"/> creates uses it.</summary>
    internal Task<ScheduledReportRunResult> RunNewSetupAsync(string name, CancellationToken cancellationToken) {
        RequireWindows();
        return _runner.RunAsync(name, isTest: true, isNew: true, cancellationToken);
    }

    /// <summary>Removes the schedule, the setup, the saved password and the positions of a report. The saved reports stay.</summary>
    /// <param name="name">Name of the report.</param>
    /// <exception cref="FileNotFoundException">There is no report with this name.</exception>
    public void Unregister(string name) {
        ScheduledReportPlanValidator.RequireName(name);
        _requireSafe(null);
        RequireExisting(name);
        using IDisposable changing = _store.LockSetup();
        if (_store.HasFolder(name)) {
            using (_store.Lock(name)) { }
        }
        _store.Delete(name, () => _scheduler.Delete(name));
    }

    /// <summary>Fails when there is nothing to remove. A damaged report and a task that lost its setup count as one.</summary>
    internal void RequireExisting(string name) {
        ScheduledReportPlanValidator.RequireName(name);
        RequireWindows();
        if (!_store.HasFolder(name) && _scheduler.Get(name) == null) { throw ScheduledReportStore.NotFound(name); }
    }

    private async Task<ScheduledReportRunResult> TestAsync(ScheduledReportPlan plan, string module, CancellationToken cancellationToken) {
        string task = plan.Name + " (test)";
        _scheduler.Register(task, ScheduledReportTask.CreateXml(plan, module, testNew: true, DateTime.Now), plan.RunAs);
        try {
            _scheduler.Start(task);
            var elapsed = Stopwatch.StartNew();
            while (true) {
                await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
                // The state comes first. A task that ends in between has written its result by then.
                ReportTaskState? state = _scheduler.Get(task);
                ScheduledReportRunResult? result = _store.ReadResult(plan.Name, isTest: true, isNew: true);
                if (result?.FinishedUtc != null) { return result; }
                bool hasEnded = state == null || !state.IsRunning && state.LastResult is not (TaskHasNotRun or TaskIsRunning);
                if (hasEnded || elapsed.Elapsed > _testTimeout) {
                    var failure = new ScheduledReportRunResult {
                        Name = plan.Name, Test = true, StartedUtc = DateTime.UtcNow - elapsed.Elapsed, FinishedUtc = DateTime.UtcNow,
                        Error = hasEnded
                            ? $"Windows started the task as {plan.RunAs ?? "Local System"}, but it ended with code {state?.LastResult} before it could create the report. " +
                              (plan.RunAs == null ? string.Empty : "Check that the account may log on as a batch job on this computer. ") +
                              $"Check that Windows PowerShell can load the module: powershell.exe -NoProfile -Command \"Import-Module '{module}'\"."
                            : $"The test didn't finish within {_testTimeout.TotalMinutes:0} minutes. If the logs are large or many computers are read, register the report with -NoTest and look at Get-EVXReport after its first run."
                    };
                    // Get-EVXReport shows it later, like a failure that the task could write down itself.
                    _store.WriteResult(failure, isNew: true);
                    return failure;
                }
            }
        } finally {
            _scheduler.Delete(task);
        }
    }

    private ScheduledReportInfo Describe(string name) {
        ScheduledReportPlan plan = _store.Read(name).Plan;
        var info = new ScheduledReportInfo(plan);
        ReportTaskState? task = _scheduler.Get(plan.Name);
        info.IsScheduled = task is { IsEnabled: true };
        info.NextRun = info.IsScheduled ? task!.NextRun : null;
        ScheduledReportRunResult? last = new[] { _store.ReadResult(name, isTest: false), _store.ReadResult(name, isTest: true) }
            .Where(static result => result != null).OrderByDescending(static result => result!.StartedUtc).FirstOrDefault();
        if (last != null) {
            info.LastRun = last.StartedUtc.ToLocalTime();
            info.NotRead = last.NotRead;
            info.LastError = last.Error ?? (last.Refused.Count == 0 ? null : "The mail server refused " + string.Join(" ", last.Refused));
            string kind = last.Test ? "Test " : string.Empty, ending = !last.Succeeded ? "failed"
                : last.Refused.Count > 0 ? "succeeded, some addresses were refused"
                : last.NotRead.Count > 0 ? "succeeded, some logs weren't read" : "succeeded";
            if (last.FinishedUtc == null) {
                using IDisposable? free = _store.TryLock(name);
                ending = free == null ? "running" : "failed";
                if (free != null) { info.LastError = "The report was ended before it was finished. The next report has the events that weren't delivered."; }
            }
            info.LastResult = kind.Length == 0 ? char.ToUpperInvariant(ending[0]) + ending.Substring(1) : kind + ending;
        }
        if (task is { IsRunning: false, LastRun: { } started } && task.LastResult is not (0 or TaskHasNotRun or TaskIsRunning) && (info.LastRun == null || started > info.LastRun)) {
            // The process writes a result at its start, so it can't have come that far.
            info.LastRun = started;
            info.LastResult = "Failed";
            info.NotRead = Array.Empty<ScheduledReportUnreadLog>();
            info.LastError = $"Windows PowerShell ended with code {task.LastResult} before it could create the report, so the next report has its events too. Either another run of the report took longer than {ScheduledPatience.TotalMinutes:0} minutes, or the module can't be loaded. If it was moved or removed, install it again and register the report again.";
        }
        return info;
    }

    /// <summary>Remembers since when events are wanted, so that none are missing when the first scheduled runs can't take place.</summary>
    private void RememberRegistration(ScheduledReportPlan plan) {
        try {
            new ScheduledReportPositions(_store, plan.Name).Remember(plan.Deliveries, DateTime.UtcNow);
        } catch (Exception exception) when (exception is ScheduledReportException or System.Text.Json.JsonException or IOException or UnauthorizedAccessException) {
            // The report is scheduled. Without this, its first run starts one period before itself.
        }
    }

    private void RequireModules(string moduleFolder, ScheduledReportPlan plan) {
        _requireSafe(moduleFolder);
        if (plan.Deliveries?.Mail?.Mailozaurr != null) { _requireSafe(ScheduledReportMailozaurr.FindModule()); }
    }

    private static void RequireSafe(string? moduleFolder) {
        RequireWindows();
        if (!CollectorSubscriptionManager.IsAdministrator()) { throw new UnauthorizedAccessException("Run PowerShell as administrator to register or remove scheduled reports."); }
        if (moduleFolder != null) { ScheduledReportModule.RequireSafe(moduleFolder); }
    }

    private static void RequireWindows() {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { throw new PlatformNotSupportedException("Scheduled reports need Windows."); }
    }
}

/// <summary>What registering a scheduled report needs beside its setup.</summary>
public sealed class ScheduledReportRegistration {
    /// <summary>Folder of the PowerShell module PSEventViewer, which the scheduled task loads.</summary>
    public string ModuleFolder { get; set; } = string.Empty;

    /// <summary>Password for the mail server. It is encrypted and stored apart from the setup.</summary>
    public string? MailPassword { get; set; }

    /// <summary>Parameters for Mailozaurr. They are encrypted and stored apart from the setup.</summary>
    internal IReadOnlyList<ScheduledReportMailSetting>? MailSettings { get; set; }

    internal string? Secret => MailSettings != null ? ScheduledReportMailSetting.Write(MailSettings) : string.IsNullOrEmpty(MailPassword) ? null : MailPassword;

    /// <summary>PNG, JPG or GIF image for the top of the email.</summary>
    public byte[]? Logo { get; set; }

    /// <summary>Schedules the report without testing it first.</summary>
    public bool SkipTest { get; set; }
}

/// <summary>How registering a scheduled report ended.</summary>
public sealed class ScheduledReportRegistrationResult {
    internal ScheduledReportRegistrationResult(ScheduledReportInfo report, ScheduledReportRunResult? test, bool isApplied) {
        Report = report;
        Test = test;
        IsApplied = isApplied;
    }

    /// <summary>The report as it is now.</summary>
    public ScheduledReportInfo Report { get; }

    /// <summary>Result of the test, or null when it was skipped.</summary>
    public ScheduledReportRunResult? Test { get; }

    /// <summary>Whether the new setup is in use. False means that its test failed and the earlier setup goes on.</summary>
    public bool IsApplied { get; }
}
