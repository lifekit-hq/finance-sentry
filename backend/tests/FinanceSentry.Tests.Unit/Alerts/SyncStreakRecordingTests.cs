namespace FinanceSentry.Tests.Unit.Alerts;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Infrastructure.Connections;
using FinanceSentry.Modules.Alerts.Domain;
using FinanceSentry.Modules.Alerts.Application.Services;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// The sync streak end to end (#1623): attempts go through the real connection-health recorder and the real policy,
/// land in the daily record, and are read back through the streak service. Day 1 is 1 December 2026.
/// </summary>
public class SyncStreakRecordingTests
{
    private static readonly DateTimeOffset Dec1 = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
    private readonly Guid _user = Guid.NewGuid();
    private readonly FakeTimeProvider _time = new(Dec1);
    private readonly ServiceProvider _sp;
    private readonly ConnectionHealthShadowRecorder _shadow;
    private readonly Dictionary<Guid, ConnectionHealth> _health = [];

    public SyncStreakRecordingTests()
    {
        var db = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddDbContext<AlertsDbContext>(o => o.UseInMemoryDatabase(db));
        services.AddSingleton(Mock.Of<ICurrentUser>());
        _sp = services.BuildServiceProvider();
        _recorder = new SyncDayRecorder(_sp.GetRequiredService<IServiceScopeFactory>());
        _shadow = new ConnectionHealthShadowRecorder(
            Mock.Of<IOptionsMonitor<ConnectionHealthOptions>>(m => m.CurrentValue == new ConnectionHealthOptions()),
            Mock.Of<IOptionsMonitor<ConnectionHealthSourceOptions>>(m => m.Get(It.IsAny<string?>()) == new ConnectionHealthSourceOptions()),
            _time,
            NullLogger<ConnectionHealthShadowRecorder>.Instance,
            [_recorder]);
    }

    private readonly SyncDayRecorder _recorder;

    private ConnectionHealthSubject Subject(string provider, string kind, Guid id) => new(provider, kind, id, _user);

    private Task Success(ConnectionHealthSubject s) =>
        _shadow.RecordSuccessAsync(s, Health(s), (h, _) => Store(s, h));

    private Task Fail(ConnectionHealthSubject s, ProviderFailure f) =>
        _shadow.RecordFailureAsync(s, Health(s), f, (h, _) => Store(s, h));

    private ConnectionHealth Health(ConnectionHealthSubject s) => _health.GetValueOrDefault(s.Id) ?? new ConnectionHealth();

    private Task Store(ConnectionHealthSubject s, ConnectionHealth h)
    {
        _health[s.Id] = h;
        return Task.CompletedTask;
    }

    private async Task<SyncStreakAccount> StreakOf(ConnectionHealthSubject s, params ConnectionHealthEntry[] extra)
    {
        await using var scope = _sp.CreateAsyncScope();
        var roster = new FakeHealthReader([new ConnectionHealthEntry(s.Provider, s.Kind, s.Id, Health(s)), .. extra]);
        var service = new SyncStreakService(
            [roster], new SyncStreakReader(scope.ServiceProvider.GetRequiredService<AlertsDbContext>()), _time);
        var result = await service.GetAsync(_user);
        return result.Accounts.Single(a => a.Id == s.Id);
    }

    private void NextDay() => _time.Advance(TimeSpan.FromDays(1));

    [Fact]
    public async Task ManualReconnect_ResetsTheStreak_ButReconsentWithWarningDoesNot()
    {
        var binance = Subject("binance", "ExchangeCredential", Guid.NewGuid());
        var trueLayer = Subject("truelayer", "BankAccount", Guid.NewGuid());

        // Days 1..5: both sync, twice a day (a second attempt the same day is still one day).
        for (var day = 1; day <= 5; day++)
        {
            await Success(binance); await Success(binance);
            await Success(trueLayer);
            NextDay();
        }

        // The expiry reminder warned the owner on day 3.
        await Warn(trueLayer.Id, day: 3);

        // Day 6: Binance's key is revoked; TrueLayer's consent lapses (a re-consent ask). Neither syncs, and the
        // attempt half an hour later is refused too, which confirms both.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0) _time.Advance(TimeSpan.FromMinutes(30));
            await Fail(binance, ProviderFailure.CredentialDefinitive("HTTP_401"));
            await Fail(trueLayer, ProviderFailure.CredentialDefinitive("ITEM_LOGIN_REQUIRED"));
        }

        NextDay();

        // Day 7: the owner has not acted yet; the parked accounts are not synced at all.
        NextDay();

        // Day 8: the owner reconnects both, answering the asks; syncs succeed from then on (days 8..9).
        await _recorder.RecordReconnectAsync(_user, binance.Id, null, _time.GetUtcNow());
        await _recorder.RecordReconnectAsync(_user, trueLayer.Id, null, _time.GetUtcNow());
        for (var day = 8; day <= 9; day++)
        {
            await Success(binance);
            await Success(trueLayer);
            NextDay();
        }

        // Today is day 10, not yet synced. Binance: days 1..5 = 5, reset on 6, days 8..9 = 2.
        // TrueLayer: days 1..5 = 5, days 6..7 excused, days 8..9 = 2 more = 7.
        var b = await StreakOf(binance);
        b.CurrentDays.Should().Be(2);
        b.LongestDays.Should().Be(5);
        b.LastResetReason.Should().Be("owner_action:HTTP_401");

        var t = await StreakOf(trueLayer);
        t.CurrentDays.Should().Be(7);
        t.LongestDays.Should().Be(7);
        t.LastResetReason.Should().BeNull();
    }

    [Fact]
    public async Task ConsentLostWithoutAWarning_ResetsTheStreak()
    {
        var trueLayer = Subject("truelayer", "BankAccount", Guid.NewGuid());
        await Success(trueLayer);
        NextDay();
        await Fail(trueLayer, ProviderFailure.CredentialDefinitive("ITEM_LOGIN_REQUIRED"));
        _time.Advance(TimeSpan.FromMinutes(30));
        await Fail(trueLayer, ProviderFailure.CredentialDefinitive("ITEM_LOGIN_REQUIRED"));

        var s = await StreakOf(trueLayer);
        s.CurrentDays.Should().Be(0);
        s.LastResetReason.Should().Be("owner_action:ITEM_LOGIN_REQUIRED");
    }

    [Fact]
    public async Task OneRefusal_TheNextAttemptClears_IsASyncedDayNotOwnerAction()
    {
        // The owner's ask (FIS-32): one failed request is never reported, so it does not end the streak either.
        var binance = Subject("binance", "ExchangeCredential", Guid.NewGuid());
        await Success(binance);
        NextDay();
        await Fail(binance, ProviderFailure.CredentialDefinitive("HTTP_401"));
        _time.Advance(TimeSpan.FromMinutes(15));
        await Success(binance);

        var s = await StreakOf(binance);
        s.CurrentDays.Should().Be(2);
        s.LastResetReason.Should().BeNull();
    }

    [Fact]
    public async Task AWarnedReconsentConfirmedAfterMidnight_ExcusesTheDayOfTheFirstRefusalToo()
    {
        var trueLayer = Subject("truelayer", "BankAccount", Guid.NewGuid());
        for (var day = 1; day <= 3; day++)
        {
            await Success(trueLayer);
            NextDay();
        }

        await Warn(trueLayer.Id, day: 2);

        // Day 4: the consent lapses before the day's sync; its first refusal comes at 23:45, the next at 00:15 on day 5.
        _time.Advance(TimeSpan.FromHours(20.75));
        await Fail(trueLayer, ProviderFailure.CredentialDefinitive("ITEM_LOGIN_REQUIRED"));
        _time.Advance(TimeSpan.FromMinutes(30));
        await Fail(trueLayer, ProviderFailure.CredentialDefinitive("ITEM_LOGIN_REQUIRED"));

        // The owner re-consents on day 5; days 5 and 6 sync. Today is day 7.
        _time.Advance(TimeSpan.FromHours(10));
        await Success(trueLayer);
        NextDay();
        await Success(trueLayer);
        NextDay();

        // Days 1..3 = 3, day 4 excused (not missed), days 5..6 = 5.
        var s = await StreakOf(trueLayer);
        s.CurrentDays.Should().Be(5);
        s.LastResetReason.Should().BeNull();
    }

    private async Task Warn(Guid referenceId, int day)
    {
        await using var scope = _sp.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
        db.Alerts.Add(new Alert
        {
            UserId = _user, Type = AlertType.ConsentExpiring, ReferenceId = referenceId, CreatedAt = Dec1.AddDays(day - 1),
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task DataFixMadeOutsideTheApp_EndsTheStreak_ByTheIdTheStreakNames()
    {
        // VISION.md, Done measure 1: a manual data fix resets the count. The operator records it with the id
        // GET /sync-streaks shows (record-data-fix), not the subject's provider and kind.
        var ibkr = Subject("ibkr-flex", "IBKRFlexCredential", Guid.NewGuid());
        for (var day = 1; day <= 5; day++)
        {
            await Success(ibkr);
            NextDay();
        }

        // Day 6: the operator repaired its trades by hand; the nightly sync still succeeded.
        var recorded = await _recorder.RecordDataFixAsync(ibkr.Id, _time.GetUtcNow());
        await Success(ibkr);
        NextDay();
        await Success(ibkr);
        NextDay();

        // Day 8 is today, not yet synced: days 1..5 = 5, reset on day 6, day 7 = 1.
        recorded.Should().Be(new ConnectionHealthSubject("ibkr-flex", "IBKRFlexCredential", ibkr.Id, _user));
        var s = await StreakOf(ibkr);
        s.CurrentDays.Should().Be(1);
        s.LongestDays.Should().Be(5);
        s.LastResetReason.Should().Be("data_fix");
        s.LastResetOn.Should().Be(new DateOnly(2026, 12, 6));
    }

    [Fact]
    public async Task DataFixOnAnIdWithNoRecordedDay_WritesNothing()
    {
        var recorded = await _recorder.RecordDataFixAsync(Guid.NewGuid(), _time.GetUtcNow());

        recorded.Should().BeNull();
        await using var scope = _sp.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<AlertsDbContext>().SyncDays.IgnoreQueryFilters().CountAsync())
            .Should().Be(0);
    }

    [Fact]
    public async Task TransientFailure_OnADayWithNoSuccess_IsAMissedDay()
    {
        var monobank = Subject("monobank", "BankAccount", Guid.NewGuid());
        await Success(monobank);
        NextDay();
        await Fail(monobank, ProviderFailure.Transient("HTTP_503"));
        NextDay();
        await Success(monobank);

        // Day 3 is today (synced). Day 1 = 1, day 2 missed, day 3 = 1.
        var s = await StreakOf(monobank);
        s.CurrentDays.Should().Be(1);
        s.LongestDays.Should().Be(1);
        s.LastResetReason.Should().Be("missed_sync");
    }

    [Fact]
    public async Task ProbeSuccess_IsNotASync()
    {
        var ibkr = Subject("ibkr", "IBKRCredential", Guid.NewGuid());
        await _shadow.RecordProbeSuccessAsync(ibkr, Health(ibkr), (h, _) => Store(ibkr, h));

        (await StreakOf(ibkr)).CurrentDays.Should().Be(0);
    }

    [Fact]
    public async Task BankIsCountedThroughItsOpenAccountsOnly()
    {
        var connectionId = Guid.NewGuid();
        var account = Subject("monobank", "BankAccount", Guid.NewGuid());
        var closed = Subject("monobank", "BankAccount", Guid.NewGuid());
        await Success(account);
        await Success(closed);
        await Success(Subject("monobank", "MonobankCredential", connectionId));

        await using var scope = _sp.CreateAsyncScope();
        var roster = new FakeHealthReader(
        [
            new ConnectionHealthEntry("monobank", "MonobankCredential", connectionId, new ConnectionHealth()),
            new ConnectionHealthEntry("monobank", "BankAccount", account.Id, Health(account), IsAccount: true, ConnectionId: connectionId),
            new ConnectionHealthEntry("monobank", "BankAccount", closed.Id, Health(closed), IsAccount: true, Retired: true),
            new ConnectionHealthEntry("monobank", "MonobankCredential", Guid.NewGuid(), new ConnectionHealth()),
        ]);
        var service = new SyncStreakService(
            [roster], new SyncStreakReader(scope.ServiceProvider.GetRequiredService<AlertsDbContext>()), _time);

        var result = await service.GetAsync(_user);

        result.Accounts.Select(a => a.Id).Should().Equal(account.Id);
        result.AllMeetTarget.Should().BeFalse();
    }

    private sealed class FakeHealthReader(IReadOnlyList<ConnectionHealthEntry> entries) : IConnectionHealthReader
    {
        public Task<IReadOnlyList<ConnectionHealthEntry>> GetForUserAsync(Guid userId, CancellationToken ct = default) =>
            Task.FromResult(entries);
    }
}
