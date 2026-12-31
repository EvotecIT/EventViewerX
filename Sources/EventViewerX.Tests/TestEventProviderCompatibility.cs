using EventViewerX.Providers;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestEventProviderCompatibility {
    [Fact]
    public void RejectsTaskEventGuidChanges() {
        EventProviderDefinition baseline =
            TestEventProviderPackages.CreateDefinition();
        baseline.Tasks.Add(
            new EventProviderTaskDefinition {
                Name = "ScanTask",
                Value = 1,
                EventGuid = Guid.NewGuid()
            });
        EventProviderDefinition candidate =
            TestEventProviderPackages.CreateDefinition();
        candidate.Tasks.Add(
            new EventProviderTaskDefinition {
                Name = "ScanTask",
                Value = 1,
                EventGuid = Guid.NewGuid()
            });

        EventProviderCompatibilityResult result =
            EventProviderCompatibility.Compare(
                baseline,
                candidate);

        Assert.False(result.IsCompatible);
        Assert.Contains(
            result.Issues,
            issue => issue.Code ==
                     "TaskEventGuidChanged");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void ExistingChannelsKeepTheirPlace(int addedAt, bool refused) {
        EventProviderDefinition baseline = TestEventProviderPackages.CreateDefinition();
        EventProviderDefinition candidate = TestEventProviderPackages.CreateDefinition();
        candidate.Channels.Insert(addedAt, EventProviderChannelDefinition.Operational("Added", baseline.Name + "/Added"));

        EventProviderCompatibilityResult result = EventProviderCompatibility.Compare(baseline, candidate);

        Assert.Equal(refused, result.Issues.Any(static issue => issue.Code == "ChannelMoved"));
    }

    [Fact]
    public void AnEventThatCouldNeverBeWrittenCanBeCorrected() {
        EventProviderDefinition baseline = TestEventProviderPackages.CreateDefinition();
        baseline.Events[0].Fields[1].Count = "40000";
        Assert.Contains(EventProviderDefinitionValidator.Validate(baseline).Errors, static issue => issue.Code == "PayloadTooLarge");

        EventProviderDefinition installed = EventProviderDefinitionJson.Parse(
            System.Text.Json.JsonSerializer.Serialize(baseline, EventProviderDefinitionJson.SerializerOptions));

        EventProviderCompatibility.EnsureCompatible(installed, TestEventProviderPackages.CreateDefinition());
    }

    [Fact]
    public void AllowedDowngradeDoesNotApplyForwardCompatibilityRules() {
        EventProviderDefinition active =
            TestEventProviderPackages.CreateDefinition();
        active.PackageVersion = "2.0.0";
        active.Channels.Add(
            EventProviderChannelDefinition.Operational(
                "AddedLater",
                "Evotec-EventViewerX-PackageTest/AddedLater"));
        EventProviderDefinition older =
            TestEventProviderPackages.CreateDefinition();
        older.PackageVersion = "1.0.0";

        EventProviderPackageManager.ValidateUpgrade(
            active,
            older,
            new EventProviderPackageInstallOptions {
                AllowDowngrade = true
            });

        InvalidOperationException disabled =
            Assert.Throws<InvalidOperationException>(() =>
                EventProviderPackageManager.ValidateUpgrade(
                    active,
                    older,
                    new EventProviderPackageInstallOptions()));
        Assert.Contains(
            "downgrade",
            disabled.Message,
            StringComparison.OrdinalIgnoreCase);
    }
}
