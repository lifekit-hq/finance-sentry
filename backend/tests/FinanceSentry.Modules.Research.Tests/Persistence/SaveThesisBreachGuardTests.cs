namespace FinanceSentry.Modules.Research.Tests.Persistence;

using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain.ThesisMonitor;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

/// <summary>
/// #1571 (bug 4), at the write path: the save-time breach guard wired into
/// <see cref="SaveThesisCommandHandler"/> over the real repository and the SQLite store of
/// <see cref="ThesisSqliteFixture"/>. <c>ThesisTriggerBreachGuardTests</c> pins the guard's two pure rules;
/// these pin the wiring the guard cannot see — that the check runs on what the save is about to write,
/// BEFORE the write, against freshly fetched data, and that neither a data gap nor a provider outage can
/// stop the owner from recording a thesis.
///
/// The fundamentals: MU revenue falling 5% year over year on the latest quarter, which is the shape the
/// issue reported (a revenue trigger saved at -5%).
/// </summary>
public sealed class SaveThesisBreachGuardTests
{
    private const string Ticker = "MU";

    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly ThesisInvalidationTrigger RevenueFalling = new(
        ThesisMetric.RevenueYoy, ThesisTriggerDirection.LessThan, 0m, ConsecutivePeriods: 1);

    private static readonly ThesisInvalidationTrigger RevenueCollapsing = RevenueFalling with { Threshold = -0.20m };

    private static readonly ThesisInvalidationTrigger RevenueUnderHundred = new(
        ThesisMetric.Revenue, ThesisTriggerDirection.LessThan, 100m, ConsecutivePeriods: 1);

    private static readonly IReadOnlyList<FundamentalFact> RevenueDownFivePercent =
    [
        Revenue(new DateOnly(2026, 3, 31), 95m, "Q1", 2026),
        Revenue(new DateOnly(2025, 3, 31), 100m, "Q1", 2025),
    ];

    private static FundamentalFact Revenue(DateOnly end, decimal value, string fiscalPeriod, int fiscalYear)
        => new(Ticker, FundamentalMath.RevenueConcept, "Revenues", "USD", value, end, fiscalPeriod, fiscalYear, "10-Q");

    [Fact]
    public async Task Create_WhoseTriggerAlreadyBreachesOnCurrentData_IsRefused_AndWritesNothing()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var recorder = new RecordingThesisEventRecorder();

        var refusal = await RefusalOf(fixture, recorder, Payload(triggers: [RevenueFalling]));

        refusal.StatusCode.Should().Be(422);
        refusal.ErrorCode.Should().Be("THESIS_TRIGGER_ALREADY_BREACHED");
        refusal.Message.Should().Contain(ThesisMetric.RevenueYoy).And.Contain("-0.05");

        (await ReadBackAsync(fixture)).Should().BeEmpty("the refusal has to come before the write");
        recorder.Recorded.Should().BeEmpty("a refused save records no Created event");
    }

    [Fact]
    public async Task Create_WhoseTriggerHoldsOnCurrentData_IsSaved()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();

        await SaveAsync(fixture, new RecordingThesisEventRecorder(), Payload(triggers: [RevenueCollapsing]));

        (await ReadBackAsync(fixture)).Should().ContainSingle()
            .Which.InvalidationTriggers.Should().ContainSingle()
            .Which.Threshold.Should().Be(-0.20m);
    }

    [Fact]
    public async Task Create_IsSaved_WhenTheFundamentalsReadFails()
    {
        // A provider outage must never block the owner from writing down a thesis: the monitor reports the
        // gap on its own run. Only an answer that BREACHES refuses.
        await using var fixture = await ThesisSqliteFixture.CreateAsync();

        await SaveAsync(
            fixture,
            new RecordingThesisEventRecorder(),
            Payload(triggers: [RevenueFalling]),
            new LiveThesisTriggerEvaluator(new FailingFundamentalsService(), new Companion.FakeMarketDataService()));

        (await ReadBackAsync(fixture)).Should().ContainSingle();
    }

    [Fact]
    public async Task Create_WhosePriceTriggerIsAlreadyPast_IsSaved()
    {
        // A price breach opens a review; it never marks the thesis broken. Recording a thesis for a position
        // already 60% below where it was bought is exactly what the owner is doing when they write the
        // drawdown line down — refusing that save would refuse the thesis, and break nothing.
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var drawdown = new ThesisInvalidationTrigger(
            ThesisMetric.PriceDrawdown, ThesisTriggerDirection.GreaterThan, 0.30m, ConsecutivePeriods: 1);

        await SaveAsync(
            fixture,
            new RecordingThesisEventRecorder(),
            Payload(triggers: [drawdown]),
            LiveThesisTriggerEvaluators.Over([], [new DailyClose(today, 40m)]));

        (await ReadBackAsync(fixture)).Should().ContainSingle()
            .Which.InvalidationTriggers.Should().ContainSingle()
            .Which.Metric.Should().Be(ThesisMetric.PriceDrawdown);
    }

    [Fact]
    public async Task Update_ThatLeavesAStoredBreachingTriggerUntouched_IsSaved()
    {
        // The trigger is in breach on current data, but the owner saved it before it was: re-checking it
        // would make the thesis uneditable forever.
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var stored = await SeedAsync(fixture, RevenueFalling);

        await SaveAsync(
            fixture,
            new RecordingThesisEventRecorder(),
            Payload(stored.Id, [RevenueFalling], text: "Revised: the cycle is turning later than I thought."));

        (await ReadBackAsync(fixture)).Should().ContainSingle()
            .Which.ThesisText.Should().Contain("later than I thought");
    }

    [Fact]
    public async Task Update_ThatAddsABreachingTriggerBesideTheStoredOne_IsRefused()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var stored = await SeedAsync(fixture, RevenueCollapsing);

        var refusal = await RefusalOf(
            fixture,
            new RecordingThesisEventRecorder(),
            Payload(stored.Id, [RevenueCollapsing, RevenueUnderHundred]));

        refusal.Message.Should().Contain(ThesisMetric.Revenue).And.Contain("95");
        (await ReadBackAsync(fixture)).Should().ContainSingle()
            .Which.InvalidationTriggers.Should().ContainSingle("the stored thesis is left as it was");
    }

    [Fact]
    public async Task Update_ThatMovesTheThesisToAnotherTicker_ChecksTheUnchangedTriggerAgainstTheNewSubject()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var stored = await SeedAsync(fixture, RevenueFalling, ticker: "NVDA");

        var refusal = await RefusalOf(
            fixture, new RecordingThesisEventRecorder(), Payload(stored.Id, [RevenueFalling]));

        refusal.ErrorCode.Should().Be("THESIS_TRIGGER_ALREADY_BREACHED");
        (await ReadBackAsync(fixture)).Should().BeEmpty("the refused move writes nothing under the new ticker");
    }

    [Fact]
    public async Task Update_ThatMovesTheThesisToAnotherTicker_LeavesAProxiedTriggerUnchecked()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var proxied = RevenueFalling with { ProxyTicker = "SOXX" };
        var stored = await SeedAsync(fixture, proxied, ticker: "NVDA");

        await SaveAsync(fixture, new RecordingThesisEventRecorder(), Payload(stored.Id, [proxied]));

        (await ReadBackAsync(fixture)).Should().ContainSingle();
    }

    private static SaveThesisCommand Payload(
        Guid? id = null,
        IReadOnlyList<ThesisInvalidationTrigger>? triggers = null,
        string text = "Memory pricing holds through the cycle.",
        string? ticker = null)
        => new(UserId, id, ticker ?? Ticker, text, [], [], triggers ?? [], EntryPrice: 100m);

    private static SaveThesisCommandHandler HandlerOver(
        ThesisSqliteFixture.ThesisOnlySqliteContext ctx,
        RecordingThesisEventRecorder recorder,
        LiveThesisTriggerEvaluator? evaluator = null)
        => new(
            new ThesisRepository(ctx),
            recorder,
            new ResearchWriteScope(ctx),
            new ThesisOriginReader(new InMemoryThesisEventRepository()),
            evaluator ?? LiveThesisTriggerEvaluators.Over(RevenueDownFivePercent),
            NullLogger<SaveThesisCommandHandler>.Instance);

    private static async Task SaveAsync(
        ThesisSqliteFixture fixture,
        RecordingThesisEventRecorder recorder,
        SaveThesisCommand cmd,
        LiveThesisTriggerEvaluator? evaluator = null)
    {
        await using var ctx = fixture.CreateContext(UserId);
        await HandlerOver(ctx, recorder, evaluator).Handle(cmd, CancellationToken.None);
    }

    private static async Task<ThesisTriggerAlreadyBreachedException> RefusalOf(
        ThesisSqliteFixture fixture, RecordingThesisEventRecorder recorder, SaveThesisCommand cmd)
    {
        await using var ctx = fixture.CreateContext(UserId);
        var act = () => HandlerOver(ctx, recorder).Handle(cmd, CancellationToken.None);
        return (await act.Should().ThrowAsync<ThesisTriggerAlreadyBreachedException>()).Which;
    }

    /// <summary>A thesis already carrying <paramref name="trigger"/>, written past the guard.</summary>
    private static async Task<InvestmentThesis> SeedAsync(
        ThesisSqliteFixture fixture, ThesisInvalidationTrigger trigger, string? ticker = null)
    {
        var thesis = new InvestmentThesis
        {
            UserId = UserId,
            Ticker = ticker ?? Ticker,
            ThesisText = "Memory pricing holds through the cycle.",
            InvalidationTriggers = [trigger],
        };

        await using var ctx = fixture.CreateContext(UserId);
        await new ThesisRepository(ctx).UpsertAsync(thesis, CancellationToken.None);
        return thesis;
    }

    private static async Task<IReadOnlyList<InvestmentThesis>> ReadBackAsync(ThesisSqliteFixture fixture)
    {
        // FindByTickerAsync rather than ListAsync: ListAsync orders by a DateTimeOffset, which the SQLite
        // provider refuses to translate (see SaveThesisWritePathTests).
        await using var readCtx = fixture.CreateContext(UserId);
        return await new ThesisRepository(readCtx).FindByTickerAsync(UserId, Ticker, CancellationToken.None);
    }

    private sealed class FailingFundamentalsService : IFundamentalsService
    {
        public Task<FundamentalsResult> GetFundamentalsAsync(
            string ticker, int maxPerConcept, CancellationToken ct = default)
            => throw new HttpRequestException("EDGAR is down");
    }
}
