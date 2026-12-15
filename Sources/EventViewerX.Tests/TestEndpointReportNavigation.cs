using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestEndpointReportNavigation {
    [Fact]
    public void FindingsLinkToKnownEvidenceAndRetainUnknownArtifactCoordinates() {
        var analysis = new EventEndpointAnalysis {
            Records = new[] { new EventDiagnosticRecord { Identity = "log-id", Source = "installer.log", LineStart = 7, LineEnd = 9, ByteStart = 120, ByteEnd = 240, Message = "private-log-message", RawText = "private-log-frame" } },
            IdentitySnapshots = new[] { new EventDsRegSnapshot { EvidenceIdentity = "identity-id", Fields = new[] { new EventDsRegField { Name = "TenantId", Value = "private-tenant-value" } } } },
            Findings = new[] { new EventDiagnosticFinding { Title = "Installation failed", EvidenceIdentities = new[] { "log-id", "identity-id", "unavailable-artifact" } } }
        };

        string html = ReportHtml.Expand(EventEndpointHtmlRenderer.Render(analysis));
        Assert.Contains("href=\"" + HtmlForgeX.DatasetView.RecordTarget("evx-evidence", "log-id") + "\"", html);
        Assert.Contains("installer.log, lines 7-9", html);
        Assert.Contains("120-240", html);
        Assert.Contains("href=\"#identity-0\"", html);
        Assert.Contains("SHA-256 unavailable-artifact", html);
        foreach (string raw in new[] { "private-log-message", "private-log-frame", "private-tenant-value" }) {
            Assert.DoesNotContain(raw, html);
            Assert.Contains(raw, ReportHtml.Expand(EventEndpointHtmlRenderer.Render(analysis, includeSensitiveEvidence: true)));
        }
    }

    [Fact]
    public void RepeatedArtifactBytesHaveOneNavigationTargetAndKeepAllCaptureContexts() {
        DateTimeOffset first = DateTimeOffset.Parse("2026-10-09T10:00:00Z"), second = first.AddMinutes(5);
        var analysis = new EventEndpointAnalysis {
            IdentitySnapshots = new[] {
                new EventDsRegSnapshot { EvidenceIdentity = "shared-id", ExecutionContext = "SYSTEM", CapturedAt = first },
                new EventDsRegSnapshot { EvidenceIdentity = "shared-id", ExecutionContext = "SYSTEM", CapturedAt = second },
                new EventDsRegSnapshot { EvidenceIdentity = "shared-id", ExecutionContext = "User", CapturedAt = second }
            },
            Findings = new[] { new EventDiagnosticFinding { EvidenceIdentities = new[] { "shared-id" } } }
        };

        string html = ReportHtml.Expand(EventEndpointHtmlRenderer.Render(analysis));
        Assert.Contains("href=\"#identity-0\"", html);
        Assert.DoesNotContain("identity-1", html);
        Assert.Contains("SYSTEM, 9 Oct 2026, 10:00 UTC", html);
        Assert.Contains("SYSTEM, 9 Oct 2026, 10:05 UTC", html);
        Assert.Contains("User, 9 Oct 2026, 10:05 UTC", html);
    }
}
