namespace FinanceSentry.Tests.Unit.BankSync.Application;

using FinanceSentry.Infrastructure.Logging;
using FinanceSentry.Modules.BankSync.Infrastructure.Monobank;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FinanceSentry.Tests.Unit.Logging;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Xunit;

public partial class ScheduledSyncServiceTests
{
    // The error tracker reports every line at Error and above; a bank outage that lasts is reported by the policy.
    public static TheoryData<string, Exception, LogLevel> FailureLogLevelCases => new()
    {
        { "truelayer", new TrueLayerException("TRUELAYER_ERROR", "TrueLayer API error (503) on /transactions", 503), LogLevel.Warning },
        { "truelayer", new TrueLayerException("TRUELAYER_RATE_LIMITED", "TrueLayer API error (429)", 429), LogLevel.Warning },
        { "truelayer", new TrueLayerException("TRUELAYER_NOT_CONFIGURED", "TrueLayer credentials are not configured.", 503), LogLevel.Error },
        { "truelayer", InvalidGrant(), LogLevel.Error },
        { "monobank", new MonobankException("MONOBANK_HTTP_ERROR", "Monobank API error (400): {\"errorDescription\":\"Unknown account\"}", 400), LogLevel.Error },
    };

    [Theory]
    [MemberData(nameof(FailureLogLevelCases))]
    public async Task BankFailure_IsLoggedBelowError_OnlyWhenItClearsOnItsOwn(string provider, Exception ex, LogLevel expected)
    {
        var log = new RecordingLogger<BankSyncLogger>();
        var h = FailingWith(ex, provider, log: log);

        await SyncAsync(h);

        log.LevelsOf("SyncFailed").Should().Equal(expected);
    }
}
