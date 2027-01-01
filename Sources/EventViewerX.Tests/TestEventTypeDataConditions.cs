using Xunit;

namespace EventViewerX.Tests;

public sealed class TestEventTypeDataConditions {
    private const string Ntlm = "Data[@Name='LmPackageName']='NTLM V1'";
    private const string WeakTicket = "Data[@Name='TicketEncryptionType']!='0x12' and Data[@Name='TicketEncryptionType']!='0x11'";

    [Fact]
    public void AuthenticationHealthLetsWindowsLeaveOutStrongAuthentication() {
        EventMonitoringPresetDefinition preset = EventMonitoringPresetCatalog.Get(EventMonitoringPreset.AuthenticationHealth);

        string security = Assert.Single(Filters(preset.Types, preset.Predicate), static xpath => xpath.Contains("4768"));

        Assert.Contains(Ntlm, security);
        Assert.Contains(WeakTicket, security);
    }

    [Fact]
    public void WindowsLeavesOutKerberosRequestsThatSucceeded() {
        string filter = Assert.Single(Filters(EventMonitoringPresetCatalog.Get(EventMonitoringPreset.AccountLockouts).Types));
        EventTypeDataConditions.Part[] parts = EventTypeDataConditions.Split(new EventTypeQuery(new[] { EventType.KerberosTicketFailure }),
            EventTypeCatalog.GetSources(new[] { EventType.KerberosTicketFailure }).Single()).ToArray();

        Assert.Contains("Data[@Name='Status']!='0x0'", filter);
        // 4772 has no field named Status, so a condition on it would lose the event.
        Assert.Equal(new[] { 4768, 4769 }, Assert.Single(parts, static part => part.ExpressionCount > 0).EventIds);
    }

    [Fact]
    public void SuccessfulKerberosRequestsAreReadWhenAnotherTypeNeedsThem() =>
        Assert.DoesNotContain(Filters(new[] { EventType.KerberosTicketFailure, EventType.KerberosTGTRequest, EventType.KerberosServiceTicket }),
            static xpath => xpath.Contains("Status"));

    [Fact]
    public void TypeThatNeedsEverySignInKeepsThemAll() {
        string[] both = Filters(new[] { EventType.ADUserLogonNTLMv1, EventType.ADUserLogon });

        Assert.Contains(both, static xpath => xpath.Contains("4624"));
        Assert.DoesNotContain(both, static xpath => xpath.Contains("LmPackageName"));
    }

    [Fact]
    public void FilterThatAlsoAcceptsOtherEventsIsNotSentToWindows() {
        EventPredicate weakOrAccount = EventPredicate.AnyOf(
            EventPredicate.Compare("WeakEncryptionAlgorithm", EventPredicateOperator.Equal, true),
            EventPredicate.Compare("AccountName", EventPredicateOperator.Equal, "service"));

        Assert.DoesNotContain(Filters(new[] { EventType.KerberosTGTRequest }, weakOrAccount), static xpath => xpath.Contains("TicketEncryptionType"));
    }

    [Fact]
    public void ConditionsNeverExceedTheLimitOfWindows() {
        EventPredicate types = EventPredicate.Compare("EncryptionType", EventPredicateOperator.In,
            Enum.GetNames(typeof(TicketEncryptionType)).Cast<object>().ToArray());

        string[] filters = Filters(new[] { EventType.KerberosTGTRequest, EventType.KerberosServiceTicket, EventType.ADUserLogonNTLMv1 }, types);

        Assert.NotEmpty(filters);
        Assert.All(filters, static xpath => Assert.InRange(xpath.Split('=').Length - 1, 1, EventFilterCompiler.MaximumXPathExpressions));
    }

    [Fact]
    public void ConditionThatDoesNotFitIsLeftToTheFilterAfterReading() {
        EventPredicate types = EventPredicate.Compare("EncryptionType", EventPredicateOperator.In, Enumerable.Range(1, 23).Cast<object>().ToArray());

        string filter = Assert.Single(Filters(new[] { EventType.KerberosTGTRequest }, types));

        Assert.DoesNotContain("TicketEncryptionType", filter);
    }

    [Fact]
    public void ConditionThatNeedsTooManyPartsIsLeftToTheFilterAfterReading() {
        EventTypeDataConditions.Part part = Assert.Single(EventTypeDataConditions.Split(
            new EventTypeQuery(new[] { EventType.KerberosTGTRequest }) {
                Predicate = EventPredicate.Compare("EncryptionType", EventPredicateOperator.In, Enumerable.Range(1, 9).Cast<object>().ToArray())
            },
            EventTypeCatalog.GetSourcesForInspection(new[] { EventType.KerberosTGTRequest }).Single()));
        var filter = new EventFilter { EventIds = part.EventIds, RecordIds = Enumerable.Range(1, 8193).Select(static id => (long)id).ToArray() };

        IReadOnlyList<string> filters = EventTypeDataConditions.BuildXPaths(new[] { part }, _ => filter, reservedExpressions: 1);

        Assert.NotEmpty(filters);
        Assert.All(filters, static xpath => Assert.DoesNotContain("TicketEncryptionType", xpath));
    }

    private static string[] Filters(IReadOnlyList<EventType> types, EventPredicate? predicate = null) {
        var query = new EventTypeQuery(types) { Predicate = predicate };
        return EventTypeCatalog.GetSourcesForInspection(types)
            .SelectMany(source => EventTypeDataConditions.BuildXPaths(
                EventTypeDataConditions.Split(query, source),
                part => new EventFilter { EventIds = part.EventIds, ProviderNames = source.ProviderNames.ToArray() },
                reservedExpressions: 0))
            .ToArray();
    }
}
