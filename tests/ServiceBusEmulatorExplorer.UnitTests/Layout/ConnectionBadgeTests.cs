using Bunit;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Layout;

namespace ServiceBusEmulatorExplorer.UnitTests.Layout;

public sealed class ConnectionBadgeTests : ExplorerComponentTest
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    [Fact]
    public void ConnectionBadge_shows_connected_when_ready_is_healthy()
    {
        ReadinessReturns(Report(HealthStatus.Healthy, "Emulator answered and listed queues"));

        IRenderedComponent<ConnectionBadge> badge = Render<ConnectionBadge>();

        badge.WaitForAssertion(() =>
        {
            badge.FindComponent<FluentBadge>().Instance.Content.ShouldBe("Connected");
            badge.FindComponent<FluentBadge>().Instance.Color.ShouldBe(BadgeColor.Success);
            badge.Find(".connection-badge").GetAttribute("title").ShouldBe("Emulator answered and listed queues");
        }, Wait);
    }

    [Fact]
    public void ConnectionBadge_shows_degraded_with_the_reason()
    {
        ReadinessReturns(Report(HealthStatus.Degraded, "Slow answer"));

        IRenderedComponent<ConnectionBadge> badge = Render<ConnectionBadge>();

        badge.WaitForAssertion(() =>
        {
            badge.FindComponent<FluentBadge>().Instance.Content.ShouldBe("Degraded");
            badge.Find(".connection-badge").GetAttribute("title").ShouldBe("Slow answer");
        }, Wait);
    }

    [Fact]
    public void ConnectionBadge_turns_unreachable_with_the_reason_within_one_interval()
    {
        ReadinessReturns(
            Report(HealthStatus.Healthy, "Emulator answered and listed queues"),
            Report(HealthStatus.Unhealthy, "Emulator http://localhost:5300/health did not answer",
                new HttpRequestException("Connection refused")));

        IRenderedComponent<ConnectionBadge> badge = Render<ConnectionBadge>();
        badge.WaitForAssertion(() => badge.FindComponent<FluentBadge>().Instance.Content.ShouldBe("Connected"), Wait);

        badge.WaitForAssertion(() =>
        {
            badge.FindComponent<FluentBadge>().Instance.Content.ShouldBe("Unreachable");
            badge.FindComponent<FluentBadge>().Instance.Color.ShouldBe(BadgeColor.Danger);
            badge.Find(".connection-badge").GetAttribute("title")
                .ShouldBe("Emulator http://localhost:5300/health did not answer: Connection refused");
        }, Wait);
    }

    private void ReadinessReturns(HealthReport first, params HealthReport[] next)
    {
        Health.CheckHealthAsync(Arg.Any<Func<HealthCheckRegistration, bool>?>(), Arg.Any<CancellationToken>())
            .Returns(first, next);
    }

    private static HealthReport Report(HealthStatus status, string description, Exception? exception = null)
    {
        return new HealthReport(
            new Dictionary<string, HealthReportEntry>
            {
                ["emulator"] = new(status, description, TimeSpan.Zero, exception, null)
            },
            TimeSpan.Zero);
    }
}
