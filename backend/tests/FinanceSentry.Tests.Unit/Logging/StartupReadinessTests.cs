namespace FinanceSentry.Tests.Unit.Logging;

using FinanceSentry.API.Logging;
using FluentAssertions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;
using Xunit;

/// <summary>
/// The window in which unready readiness answers are expected and logged below Error (the ask to quiet the
/// startup Errors a fresh boot logs). It must close, so an API that never becomes ready logs at Error again: at the
/// first ready answer, and at the latest <see cref="StartupReadiness.Grace"/> after the host reports started.
/// </summary>
public class StartupReadinessTests
{
    private readonly FakeTimeProvider _time = new();

    [Fact]
    public void Starting_lasts_until_the_grace_after_the_host_started_has_passed()
    {
        var startup = new StartupReadiness(_time);

        _time.Advance(TimeSpan.FromMinutes(10));
        startup.IsStarting.Should().BeTrue("the host has not reported started, however long hosted services take");

        startup.HostStarted();
        _time.Advance(StartupReadiness.Grace - TimeSpan.FromSeconds(1));
        startup.IsStarting.Should().BeTrue();

        _time.Advance(TimeSpan.FromSeconds(1));
        startup.IsStarting.Should().BeFalse();
    }

    [Fact]
    public void The_first_ready_answer_ends_starting_for_good()
    {
        var startup = new StartupReadiness(_time);
        startup.Answered(HealthStatus.Unhealthy);
        startup.Answered(HealthStatus.Degraded);
        startup.IsStarting.Should().BeTrue();

        startup.Answered(HealthStatus.Healthy);
        startup.Answered(HealthStatus.Unhealthy);

        startup.IsStarting.Should().BeFalse("an API that was ready and is unready again has a fault worth an Error");
    }
}
