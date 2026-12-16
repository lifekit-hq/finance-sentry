namespace FinanceSentry.Tests.Integration.JobRegistration;

using FinanceSentry.API.Hangfire;
using FinanceSentry.Tests.Integration.Observability;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

/// <summary>
/// Issue #1581: recurring jobs fire on wall-clock time, so one running in the Testing host writes rows into whichever
/// test crosses its schedule. Asserted on the hosted services, because registration runs after start-up and an empty
/// job store would also describe a registration that has not happened yet.
/// </summary>
public sealed class TestingHostJobsTests : IClassFixture<ObservabilityApiFactory>
{
    private readonly IReadOnlyList<IHostedService> _hostedServices;

    public TestingHostJobsTests(ObservabilityApiFactory factory) =>
        _hostedServices = [.. factory.Services.GetServices<IHostedService>()];

    [Fact]
    public void TestingHost_RegistersNoRecurringJobs() =>
        _hostedServices.Should().NotContain(service => service is RecurringJobRegistrationService);

    [Fact]
    public void TestingHost_StartsNoJobServer() =>
        // Hangfire keeps the hosted service's type internal.
        _hostedServices.Select(service => service.GetType().FullName)
            .Should().NotContain("Hangfire.BackgroundJobServerHostedService");
}
