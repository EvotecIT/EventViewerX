namespace EventViewerX.Reporting;

internal static partial class EventIssueCatalog {
    private const string ServiceArea = "Services";
    private const string ServiceControlManager = "Service Control Manager";

    private static readonly string[] ServiceError = { "Error", "param2" };

    private static IEnumerable<EventIssueDefinition> ServiceRules() {
        yield return Problem("service-start-failed", ServiceArea, ServiceControlManager, new[] { 7000, 7009, 7022 }, (events, text) => {
            string service = events.Subject ?? "A service";
            text.Title = $"{service} failed to start {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Whatever depends on this service isn't available until it starts.";
            EventIssueContext failures = events.Only(7000);
            // Event 7038 comes with the failed start and names the account. Without one at that time, it is a failed start itself.
            var signIns = new EventIssueContext(null, events.Rows.Concat(events.RelatedRows).Where(static row => row.EventId == 7038).ToArray(), Array.Empty<EventReportRow>());
            bool signInFailed = signIns.Count > 0;
            string? error = failures.Common(ServiceError);
            string cause = ServiceErrorMeaning(error) ?? (failures.Count == 0 && events.Only(7009, 7022).Count > 0
                ? "The service didn't answer Windows within the start timeout, which usually means a slow or busy start."
                : string.Empty);
            string signIn = ServiceErrorMeaning("1069")!;
            text.LikelyCause = !signInFailed || cause == signIn ? cause : cause.Length == 0 ? signIn : cause + (events.Only(7038).Count > 0 ? " At another time: " : " ") + signIn;
            text.Fact("Error", new EventIssueContext(null, failures.Rows.Concat(signIns.Rows).ToArray(), Array.Empty<EventReportRow>())
                .Summary(static row => EventIssueContext.Field(row, "Error", row.EventId == 7038 ? "param3" : "param2"), ServiceErrorText));
            text.Fact("Account", signIns.Summary(new[] { "ServiceAccount", "param2" }));
            bool wrongPassword = ErrorNumber(error) == 1069;
            if (signInFailed || wrongPassword) {
                text.Step("Set the current password on the service's Log On tab, or check that the account isn't locked or disabled.");
            }
            if (!wrongPassword && events.Only(7000, 7009, 7022).Count > 0) {
                text.Step($"Start {service} by hand and read the error it returns.");
            }
            text.Step("Check the Application log for the service's own errors at the same time.");
        }).Related(ServiceControlManager, 7038).Within(TimeSpan.FromMinutes(1)).GroupBy("ServiceName").GroupByEvent(static row => row.EventId == 7009 ? "param2" : "param1");

        yield return Problem("service-stopped", ServiceArea, ServiceControlManager, new[] { 7023, 7024, 7031, 7034 }, (events, text) => {
            string service = events.Subject ?? "A service";
            EventIssueContext errors = events.Only(7023, 7024);
            bool withError = errors.Count == events.Count;
            text.Title = withError
                ? $"{service} stopped with an error {events.Times}{events.OnComputers}"
                : $"{service} stopped unexpectedly {events.Times}{events.OnComputers}";
            text.Severity = events.Count >= 3 ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            bool restarts = events.Only(7031).Count > 0;
            text.Impact = restarts
                ? "Windows is set to recover the service, so it may be running again, but each stop interrupts whatever uses it."
                : "No automatic recovery was recorded, so it may still be down.";
            text.LikelyCause = withError
                ? ServiceErrorMeaning(errors.Common(ServiceError)) ?? string.Empty
                : "The service's process ended without telling Windows, which normally means it crashed or something else ended it.";
            text.Fact("Error", errors.Summary(ServiceError, ServiceErrorText));
            text.Step($"Check whether {service} is running now.");
            text.Step("Look for an application crash at the same time; it names the component that failed.");
            if (!restarts) {
                text.Step("Set the service to restart on failure if it has to stay available.");
            }
        }).GroupBy("ServiceName").GroupByEvent(static _ => "param1");

        yield return Problem("service-timeout", ServiceArea, ServiceControlManager, new[] { 7011 }, (events, text) => {
            text.Title = $"{events.Subject ?? "A service"} didn't respond to Windows {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "The service was stuck for at least the configured timeout and may not have done its work.";
            text.Step("Compare the times with high CPU, disk or memory use on the computer.");
            text.Step("Restart the service if it is still stuck.");
        }).GroupBy("ServiceName").GroupByEvent(static _ => "param2");

        yield return Change("service-installed", ServiceArea, ServiceControlManager, new[] { 7045 }, (events, text) => {
            text.Title = $"Service {events.Subject ?? "with no recorded name"} was installed{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Low;
            text.Impact = "A service runs in the background, often with full rights on the computer.";
            text.Fact("Program", events.Summary(new[] { "ImagePath", "ServiceFileName" }, maximum: 3));
            text.Fact("Runs as", events.Summary(new[] { "AccountName", "ServiceAccount" }));
            text.Step("Confirm the program path belongs to software you expect.");
        }).Also(Security, 4697).GroupBy("ServiceName");
    }

    // The Service Control Manager writes errors as "%%1069" or as the number itself.
    private static int? ErrorNumber(string? value) =>
        value != null && int.TryParse(value.Trim().TrimStart('%'), out int number) ? number : null;

    private static string ServiceErrorText(string value) => ServiceErrorMeaning(value) is { } meaning
        ? ErrorNumber(value) + ": " + meaning.TrimEnd('.')
        : value.TrimStart('%');

    private static string? ServiceErrorMeaning(string? value) => ErrorNumber(value) switch {
        2 => "Windows couldn't find the service's program file.",
        3 => "Windows couldn't find the folder with the service's program.",
        5 => "The service's account was denied access to something it needs.",
        126 => "A file the service depends on is missing.",
        1053 => "The service didn't answer Windows within the start timeout.",
        1058 => "The service, or one it depends on, is disabled.",
        1067 => "The service's process ended unexpectedly.",
        1068 => "A service it depends on didn't start.",
        1069 => "The service couldn't sign in with its account, usually because the password changed.",
        1075 => "A service it depends on doesn't exist or is being removed.",
        1385 => "The service's account doesn't have the right to log on as a service.",
        _ => null
    };
}
