namespace FinanceSentry.Modules.Research.Tests.Persistence;

using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using FinanceSentry.Modules.Research.Infrastructure.Persistence.Repositories;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>
/// Goal: a thesis on a coin no crypto venue of the owner ever recorded reads its price under the coin's dollar pair,
/// once the owner records on the thesis that its ticker names a coin. The record is part of the thesis's content: it
/// round-trips through the store, a save that leaves it out keeps it, and a change to it alone is a journaled,
/// revertible revision like any other. These drive the production <see cref="SaveThesisCommandHandler"/> and
/// <see cref="RevertThesisRevisionCommandHandler"/> over the real repository and event recorder on SQLite.
/// </summary>
public sealed class ThesisCoinRecordTests
{
    private const string Ticker = "LINK";

    private static readonly Guid UserId = Guid.NewGuid();

    private static readonly ThesisInvalidationTrigger Drawdown = new("price_drawdown", "greaterThan", 0.30m);

    private sealed class Harness(ThesisSqliteFixture fixture)
    {
        public InMemoryThesisEventRepository Journal { get; } = new();

        public async Task<ThesisDto> SaveAsync(Guid? id = null, bool? subjectIsCoin = null)
        {
            await using var ctx = fixture.CreateContext(UserId);
            var handler = new SaveThesisCommandHandler(
                new ThesisRepository(ctx), Recorder(), new ResearchWriteScope(ctx), new ThesisOriginReader(Journal),
                LiveThesisTriggerEvaluators.OverNoData(),
                NullLogger<SaveThesisCommandHandler>.Instance);
            return await handler.Handle(
                new SaveThesisCommand(
                    UserId, id, Ticker, "Oracle network fees grow with the chains it serves.", [], [], [Drawdown],
                    Origin: ThesisEventOrigin.User, SubjectIsCoin: subjectIsCoin),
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

        private ThesisEventRecorder Recorder()
        {
            var quotes = new Mock<IMarketDataService>();
            quotes.Setup(q => q.GetQuotesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, QuoteCacheEntry>());
            return new ThesisEventRecorder(Journal, quotes.Object, FixedCoinSymbolReader.None, NullLogger<ThesisEventRecorder>.Instance);
        }
    }

    [Fact]
    public async Task A_thesis_saved_as_a_coin_keeps_the_record_in_the_store_the_reply_and_the_created_version()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var h = new Harness(fixture);

        var saved = await h.SaveAsync(subjectIsCoin: true);

        saved.SubjectIsCoin.Should().BeTrue();
        (await h.ReadAsync(saved.Id)).SubjectIsCoin.Should().BeTrue();
        h.Journal.Rows.Should().ContainSingle(e => e.EventType == ThesisEventType.Created)
            .Which.Audit!.New!.SubjectIsCoin.Should().BeTrue();
    }

    [Fact]
    public async Task A_thesis_saved_without_the_record_is_a_listed_security_and_an_update_that_leaves_it_out_keeps_it()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var h = new Harness(fixture);
        var listed = await h.SaveAsync();
        var coin = await h.SaveAsync(subjectIsCoin: true);

        var again = await h.SaveAsync(id: coin.Id);

        listed.SubjectIsCoin.Should().BeFalse();
        again.SubjectIsCoin.Should().BeTrue();
        (await h.ReadAsync(coin.Id)).SubjectIsCoin.Should().BeTrue();
        h.Journal.Rows.Should().NotContain(e => e.EventType == ThesisEventType.Revised);
    }

    [Fact]
    public async Task Recording_the_coin_alone_is_a_journaled_revision_that_revert_undoes()
    {
        await using var fixture = await ThesisSqliteFixture.CreateAsync();
        var h = new Harness(fixture);
        var created = await h.SaveAsync();

        await h.SaveAsync(id: created.Id, subjectIsCoin: true);

        var revision = h.Journal.Rows.Should().ContainSingle(e => e.EventType == ThesisEventType.Revised).Subject;
        revision.Audit!.Prior!.SubjectIsCoin.Should().BeFalse();
        revision.Audit.New!.SubjectIsCoin.Should().BeTrue();
        var reverted = await h.RevertAsync(revision.Id);
        reverted.Thesis!.SubjectIsCoin.Should().BeFalse();
        (await h.ReadAsync(created.Id)).SubjectIsCoin.Should().BeFalse();
    }

    [Fact]
    public void An_audit_written_before_the_record_existed_reads_as_a_listed_security()
    {
        var legacy = new ThesisVersion(Ticker, "Case", null, [], [], [Drawdown]);

        legacy.SameContentAs(legacy with { SubjectIsCoin = false }).Should().BeTrue();
        legacy.SameContentAs(legacy with { SubjectIsCoin = true }).Should().BeFalse();
        var thesis = new InvestmentThesis { SubjectIsCoin = true };
        legacy.ApplyTo(thesis);
        thesis.SubjectIsCoin.Should().BeFalse();
    }
}
