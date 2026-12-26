namespace FinanceSentry.Modules.Research.Tests.Persistence;

using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Exceptions;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>
/// Goal: the CRYPTO umbrella thesis is priced on the measure the owner chose for it (BITW). The owner records that
/// stand-in on the thesis, and it is part of the thesis's content: it round-trips through the store, a save that leaves
/// it out keeps it, and recording or clearing it is a journaled, revertible revision like any other. These drive the
/// production <see cref="SaveThesisCommandHandler"/> and <see cref="RevertThesisRevisionCommandHandler"/> over the
/// real repository and event recorder on SQLite.
/// </summary>
public sealed class ThesisPriceProxyRecordTests
{
    private const string Ticker = "CRYPTO";

    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly ThesisInvalidationTrigger Drawdown = new("price_drawdown", "greaterThan", 0.60m, ProxyTicker: "BITW");

    private sealed class Harness(ThesisSqliteFixture fixture)
    {
        public InMemoryThesisEventRepository Journal { get; } = new();

        public async Task<ThesisDto> SaveAsync(Guid? id = null, string? priceProxyTicker = null)
        {
            await using var ctx = fixture.CreateContext(UserId);
            var handler = new SaveThesisCommandHandler(
                new ThesisRepository(ctx), Recorder(), new ResearchWriteScope(ctx), new ThesisOriginReader(Journal),
                LiveThesisTriggerEvaluators.OverNoData(),
                NullLogger<SaveThesisCommandHandler>.Instance);
            return await handler.Handle(
                new SaveThesisCommand(
                    UserId, id, Ticker, "Crypto as an asset class keeps a place in the book while adoption grows.", [], [], [Drawdown],
                    Origin: ThesisEventOrigin.User, PriceProxyTicker: priceProxyTicker),
                CancellationToken.None);
        }

        public async Task<RevertThesisRevisionResult> RevertAsync(Guid eventId)
        {
            await using var ctx = fixture.CreateContext(UserId);
            var handler = new RevertThesisRevisionCommandHandler(new ThesisRepository(ctx), Journal, Recorder(), new ResearchWriteScope(ctx),
                LiveThesisTriggerEvaluators.OverNoData(), NullLogger<RevertThesisRevisionCommandHandler>.Instance);
            return await handler.Handle(
                new RevertThesisRevisionCommand(UserId, eventId, null, ThesisEventOrigin.User), CancellationToken.None);
        }

        public async Task<InvestmentThesis> ReadAsync(Guid id)
        {
            await using var ctx = fixture.CreateContext(UserId);
            return (await new ThesisRepository(ctx).FindAsync(UserId, id, CancellationToken.None))!;
        }

        public async Task<int> CountAsync()
        {
            await using var ctx = fixture.CreateContext(UserId);
            return await ctx.Theses.CountAsync();
        }

        private ThesisEventRecorder Recorder()
        {
            var quotes = new Mock<IMarketDataService>();
            quotes.Setup(q => q.GetQuotesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, QuoteCacheEntry>());
            return new ThesisEventRecorder(Journal, quotes.Object, FixedCoinSymbolReader.None, NullLogger<ThesisEventRecorder>.Instance);
        }
    }

    [Fact]
    public async Task A_thesis_saved_with_a_stand_in_keeps_it_upper_case_in_the_store_the_reply_and_the_created_version()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var h = new Harness(fixture);

        var saved = await h.SaveAsync(priceProxyTicker: " bitw ");

        saved.PriceProxyTicker.Should().Be("BITW");
        (await h.ReadAsync(saved.Id)).PriceProxyTicker.Should().Be("BITW");
        h.Journal.Rows.Should().ContainSingle(e => e.EventType == ThesisEventType.Created)
            .Which.Audit!.New!.PriceProxyTicker.Should().Be("BITW");
    }

    [Fact]
    public async Task An_update_that_leaves_the_stand_in_out_keeps_it_and_an_empty_one_clears_it()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var h = new Harness(fixture);
        var created = await h.SaveAsync(priceProxyTicker: "BITW");

        var kept = await h.SaveAsync(id: created.Id);
        var cleared = await h.SaveAsync(id: created.Id, priceProxyTicker: "");

        kept.PriceProxyTicker.Should().Be("BITW");
        cleared.PriceProxyTicker.Should().BeNull();
        (await h.ReadAsync(created.Id)).PriceProxyTicker.Should().BeNull();
        h.Journal.Rows.Should().ContainSingle(e => e.EventType == ThesisEventType.Revised)
            .Which.Audit!.Prior!.PriceProxyTicker.Should().Be("BITW");
    }

    [Fact]
    public async Task Recording_the_stand_in_alone_is_a_journaled_revision_that_revert_undoes()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var h = new Harness(fixture);
        var created = await h.SaveAsync();

        await h.SaveAsync(id: created.Id, priceProxyTicker: "BITW");

        var revision = h.Journal.Rows.Should().ContainSingle(e => e.EventType == ThesisEventType.Revised).Subject;
        revision.Audit!.Prior!.PriceProxyTicker.Should().BeNull();
        revision.Audit.New!.PriceProxyTicker.Should().Be("BITW");
        var reverted = await h.RevertAsync(revision.Id);
        reverted.Thesis!.PriceProxyTicker.Should().BeNull();
        (await h.ReadAsync(created.Id)).PriceProxyTicker.Should().BeNull();
    }

    // A stand-in no price source can quote would leave the events pending, the failure the goal removes; a shortened
    // one would quote another security.
    [Fact]
    public async Task A_stand_in_that_is_not_one_symbol_is_refused_and_nothing_is_saved()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var h = new Harness(fixture);

        var save = () => h.SaveAsync(priceProxyTicker: "BITW GDLC");

        (await save.Should().ThrowAsync<InvalidPriceProxyException>()).Which.StatusCode.Should().Be(422);
        (await h.CountAsync()).Should().Be(0);
        h.Journal.Rows.Should().BeEmpty();
    }
}
