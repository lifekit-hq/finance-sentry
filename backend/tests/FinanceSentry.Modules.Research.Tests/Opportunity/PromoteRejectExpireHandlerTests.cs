namespace FinanceSentry.Modules.Research.Tests.Opportunity;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Commands;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Opportunity;
using FinanceSentry.Modules.Research.Domain.Revisions;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Tests.Persistence;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Xunit;

public sealed class PromoteRejectExpireHandlerTests
{
    private sealed class RecordingSaveThesisHandler : ICommandHandler<SaveThesisCommand, ThesisDto>
    {
        public int Calls { get; private set; }
        public SaveThesisCommand? LastCommand { get; private set; }
        public Guid ThesisId { get; } = Guid.NewGuid();

        public Task<ThesisDto> Handle(SaveThesisCommand cmd, CancellationToken ct)
        {
            Calls++;
            LastCommand = cmd;
            return Task.FromResult(new ThesisDto(
                ThesisId, cmd.Ticker, cmd.ThesisText, cmd.KeyDataPoints, cmd.Catalysts,
                cmd.InvalidationTriggers, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null));
        }
    }

    private static OpportunityCandidate SeedActive(FakeCandidateRepository repo, Guid userId, string ticker)
    {
        var candidate = new OpportunityCandidate
        {
            UserId = userId,
            Ticker = ticker,
            Source = CandidateSource.User,
            Status = CandidateStatus.Active,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
        };
        repo.Candidates.Add(candidate);
        return candidate;
    }

    private static PromoteCandidateCommandHandler BuildPromote(
        FakeCandidateRepository candidates,
        FakeCandidateScoreRepository scores,
        RiskGateVerdict verdict,
        RecordingSaveThesisHandler save,
        RecordingRadarSignalWriter signals)
        => new(
            candidates,
            scores,
            new FakeRiskPolicyGate(verdict),
            signals,
            new RecordingThesisEventRecorder(),
            new InlineResearchWriteScope(),
            save,
            Options.Create(new OpportunityOptions()));

    private static CandidateScore SeedScore(FakeCandidateScoreRepository scores, Guid candidateId)
    {
        var score = new CandidateScore
        {
            CandidateId = candidateId,
            StructureScore = 72,
            FundamentalsScore = 88,
            CrowdingClass = CrowdingClass.Normal,
            Evidence = ScoreEvidence.Empty with { RevenueYoy = 0.31m, GrossMarginLatest = 0.62m },
        };
        scores.Scores.Add(score);
        return score;
    }

    [Fact]
    public async Task Promote_NoOverrides_CarriesScorecardAndDecisionNoteIntoThesis()
    {
        var candidates = new FakeCandidateRepository();
        var scores = new FakeCandidateScoreRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");
        SeedScore(scores, candidate.Id);
        var save = new RecordingSaveThesisHandler();
        var allowed = new RiskGateVerdict(RiskGateDecision.Allowed, null, null, null, null, "ok");
        var handler = BuildPromote(candidates, scores, allowed, save, new RecordingRadarSignalWriter());

        await handler.Handle(
            new PromoteCandidateCommand(userId, candidate.Id, DecisionNote: "Cloud margin inflecting"),
            CancellationToken.None);

        var cmd = save.LastCommand!;
        cmd.ThesisText.Should().Contain("structure 72").And.Contain("fundamentals 88")
            .And.Contain("Decision note: Cloud margin inflecting");
        cmd.KeyDataPoints.Should().Contain(d => d.Metric == "revenue_yoy" && d.Threshold == 0.31m && d.Source == "candidate_scorecard");
        cmd.KeyDataPoints.Should().Contain(d => d.Metric == "fundamentals_score" && d.Threshold == 88m);
        cmd.Catalysts.Should().BeEmpty();
        cmd.InvalidationTriggers.Should().NotBeEmpty("prefilled triggers are unchanged");
    }

    [Fact]
    public async Task Promote_LongDecisionNote_KeepsCarriedThesisTextWithinColumnCap()
    {
        const int thesisTextColumnCap = 4000;
        var candidates = new FakeCandidateRepository();
        var scores = new FakeCandidateScoreRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");
        SeedScore(scores, candidate.Id);
        var save = new RecordingSaveThesisHandler();
        var allowed = new RiskGateVerdict(RiskGateDecision.Allowed, null, null, null, null, "ok");
        var handler = BuildPromote(candidates, scores, allowed, save, new RecordingRadarSignalWriter());

        await handler.Handle(
            new PromoteCandidateCommand(userId, candidate.Id, DecisionNote: new string('n', 3950)),
            CancellationToken.None);

        save.LastCommand!.ThesisText.Length.Should().BeLessThanOrEqualTo(thesisTextColumnCap);
        save.LastCommand.ThesisText.Should().Contain("structure 72");
    }

    [Fact]
    public async Task Promote_NoScorecard_DegradesToEmptyCarry_WithoutFailing()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");
        var save = new RecordingSaveThesisHandler();
        var allowed = new RiskGateVerdict(RiskGateDecision.Allowed, null, null, null, null, "ok");
        var handler = BuildPromote(candidates, new FakeCandidateScoreRepository(), allowed, save, new RecordingRadarSignalWriter());

        var result = await handler.Handle(new PromoteCandidateCommand(userId, candidate.Id), CancellationToken.None);

        result.ThesisId.Should().Be(save.ThesisId);
        save.LastCommand!.ThesisText.Should().Be("Promoted from opportunity candidate.");
        save.LastCommand.KeyDataPoints.Should().BeEmpty();
        candidate.Status.Should().Be(CandidateStatus.Promoted);
    }

    [Fact]
    public async Task Promote_RefusedByGate_CreatesNoThesis_AndReturnsVerdict()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");

        var refused = new RiskGateVerdict(RiskGateDecision.Refused, "max_position_weight", 0.4m, 0.25m, 5_000m, "too big");
        var save = new RecordingSaveThesisHandler();
        var handler = BuildPromote(candidates, new FakeCandidateScoreRepository(), refused, save, new RecordingRadarSignalWriter());

        var result = await handler.Handle(
            new PromoteCandidateCommand(userId, candidate.Id, ProposedUsd: 9_000m), CancellationToken.None);

        result.ThesisId.Should().BeNull();
        result.Gate.Decision.Should().Be(RiskGateDecision.Refused);
        save.Calls.Should().Be(0);
        candidate.Status.Should().Be(CandidateStatus.Active);
    }

    [Fact]
    public async Task Promote_AllowedByGate_CreatesThesis_AndMarksPromoted()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");

        var allowed = new RiskGateVerdict(RiskGateDecision.Allowed, null, null, null, null, "no rules on file");
        var save = new RecordingSaveThesisHandler();
        var handler = BuildPromote(candidates, new FakeCandidateScoreRepository(), allowed, save, new RecordingRadarSignalWriter());

        var result = await handler.Handle(
            new PromoteCandidateCommand(userId, candidate.Id), CancellationToken.None);

        save.Calls.Should().Be(1);
        result.ThesisId.Should().Be(save.ThesisId);
        candidate.Status.Should().Be(CandidateStatus.Promoted);
        candidate.PromotedThesisId.Should().Be(save.ThesisId);
    }

    // Goal: a thesis on a coin no crypto venue recorded reads its dollar pair once the owner confirms recording it.
    [Fact]
    public async Task Promote_OfAProposalRecordingACoin_SavesTheThesisAsACoin_AndOneWithoutTheRecordAsAListedSecurity()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var coin = SeedActive(candidates, userId, "LINK");
        var listed = SeedActive(candidates, userId, "MU");
        var allowed = new RiskGateVerdict(RiskGateDecision.Allowed, null, null, null, null, "no rules on file");
        var save = new RecordingSaveThesisHandler();
        var handler = BuildPromote(candidates, new FakeCandidateScoreRepository(), allowed, save, new RecordingRadarSignalWriter());

        await handler.Handle(
            new PromoteCandidateCommand(userId, coin.Id, Content: new ThesisRevisionContent(SubjectIsCoin: true)), CancellationToken.None);
        var savedCoin = save.LastCommand!;
        await handler.Handle(new PromoteCandidateCommand(userId, listed.Id), CancellationToken.None);

        savedCoin.SubjectIsCoin.Should().BeTrue();
        save.LastCommand!.SubjectIsCoin.Should().NotBe(true, "a save that leaves the record out creates a listed security");
    }

    [Fact]
    public async Task Promote_RefusedWithOverride_RecordsOverrideSignal_AndCreatesThesis()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");

        var refused = new RiskGateVerdict(RiskGateDecision.Refused, "max_position_weight", 0.4m, 0.25m, 5_000m, "too big");
        var save = new RecordingSaveThesisHandler();
        var signals = new RecordingRadarSignalWriter();
        var handler = BuildPromote(candidates, new FakeCandidateScoreRepository(), refused, save, signals);

        var result = await handler.Handle(
            new PromoteCandidateCommand(userId, candidate.Id, OverrideRisk: true, ProposedUsd: 9_000m),
            CancellationToken.None);

        result.ThesisId.Should().Be(save.ThesisId);
        save.Calls.Should().Be(1);
        signals.Signals.Should().ContainSingle(s => s.SignalType == "promotion_risk_override");
    }

    [Fact]
    public async Task Promote_Paper_PassesIsPaperToGate_AndRecordsNoOverrideWhenAllowed()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");

        // Simulates the real-book MinCashBuffer rule being skipped for a paper promotion: the gate
        // itself (RiskEvaluationService, see RiskEvaluationServiceTests) is what applies isPaper —
        // this fake only proves PromoteCandidateCommand.Paper reaches IRiskPolicyGate.CheckProposalAsync.
        var allowed = new RiskGateVerdict(RiskGateDecision.Allowed, null, null, null, null, "paper: cash rule skipped");
        var save = new RecordingSaveThesisHandler();
        var signals = new RecordingRadarSignalWriter();
        var gate = new FakeRiskPolicyGate(allowed);
        var handler = new PromoteCandidateCommandHandler(
            candidates,
            new FakeCandidateScoreRepository(),
            gate,
            signals,
            new RecordingThesisEventRecorder(),
            new InlineResearchWriteScope(),
            save,
            Options.Create(new OpportunityOptions()));

        var result = await handler.Handle(
            new PromoteCandidateCommand(userId, candidate.Id, ProposedUsd: 9_000m, Paper: true),
            CancellationToken.None);

        gate.LastIsPaper.Should().BeTrue();
        result.ThesisId.Should().Be(save.ThesisId);
        signals.Signals.Should().BeEmpty("no override was needed or recorded for an allowed paper promotion");
    }

    [Fact]
    public async Task Reject_MarksRejected_WithReason()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");

        var events = new RecordingThesisEventRecorder();
        var handler = new RejectCandidateCommandHandler(candidates, events, new InlineResearchWriteScope());

        var result = await handler.Handle(
            new RejectCandidateCommand(userId, candidate.Id, "valuation too rich"), CancellationToken.None);

        result.Status.Should().Be(CandidateStatus.Rejected);
        events.Events.Should().Contain(ThesisEventType.Rejected);
        candidate.RejectedReason.Should().Be("valuation too rich");
    }

    [Fact]
    public async Task Promote_ByLedger_StampsLedgerOnThesisAndPromotionEvent_WithEvidence()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");
        var save = new RecordingSaveThesisHandler();
        var events = new RecordingThesisEventRecorder();
        var allowed = new RiskGateVerdict(RiskGateDecision.Allowed, null, null, null, null, "ok");
        var handler = new PromoteCandidateCommandHandler(
            candidates, new FakeCandidateScoreRepository(), new FakeRiskPolicyGate(allowed),
            new RecordingRadarSignalWriter(), events, new InlineResearchWriteScope(), save, Options.Create(new OpportunityOptions()));
        var evidence = new ThesisEvidenceRefs(FilingAccessions: ["0000789019-26-000012"], FundamentalsAsOf: "2026-09-30");

        await handler.Handle(
            new PromoteCandidateCommand(
                userId, candidate.Id, DecisionNote: "Cloud margin inflecting",
                Origin: ThesisEventOrigin.Ledger, Evidence: evidence),
            CancellationToken.None);

        save.LastCommand!.Origin.Should().Be(ThesisEventOrigin.Ledger);
        save.LastCommand.Rationale.Should().Be("Cloud margin inflecting");
        save.LastCommand.Evidence.Should().Be(evidence);
        var promoted = events.Audited.Should().ContainSingle(e => e.EventType == ThesisEventType.Promoted).Subject;
        promoted.Origin.Should().Be(ThesisEventOrigin.Ledger);
        promoted.SubjectType.Should().Be(ThesisSubjectType.Candidate);
        promoted.Audit!.Rationale.Should().Be("Cloud margin inflecting");
        promoted.Audit.Evidence.Should().Be(evidence);
    }

    [Fact]
    public async Task Promote_ByLedger_RefusedByRiskGate_StillCreatesNoThesisAndNoEvent()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");
        var refused = new RiskGateVerdict(RiskGateDecision.Refused, "max_position_weight", 0.4m, 0.25m, 5_000m, "too big");
        var save = new RecordingSaveThesisHandler();
        var events = new RecordingThesisEventRecorder();
        var handler = new PromoteCandidateCommandHandler(
            candidates, new FakeCandidateScoreRepository(), new FakeRiskPolicyGate(refused),
            new RecordingRadarSignalWriter(), events, new InlineResearchWriteScope(), save, Options.Create(new OpportunityOptions()));

        var result = await handler.Handle(
            new PromoteCandidateCommand(userId, candidate.Id, ProposedUsd: 9_000m, Origin: ThesisEventOrigin.Ledger),
            CancellationToken.None);

        result.ThesisId.Should().BeNull();
        result.Gate.Decision.Should().Be(RiskGateDecision.Refused);
        result.Gate.RuleKey.Should().Be("max_position_weight");
        save.Calls.Should().Be(0);
        events.Events.Should().BeEmpty();
        candidate.Status.Should().Be(CandidateStatus.Active);
    }

    [Fact]
    public async Task Promote_ByLedger_WithOverrideRisk_StaysRefused_NoThesisNoSignal_AndSaysOverrideIsOwnerOnly()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");
        var refused = new RiskGateVerdict(RiskGateDecision.Refused, "max_position_weight", 0.4m, 0.25m, 5_000m, "too big");
        var save = new RecordingSaveThesisHandler();
        var signals = new RecordingRadarSignalWriter();
        var gate = new FakeRiskPolicyGate(refused);
        var handler = new PromoteCandidateCommandHandler(
            candidates, new FakeCandidateScoreRepository(), gate,
            signals, new RecordingThesisEventRecorder(), new InlineResearchWriteScope(), save,
            Options.Create(new OpportunityOptions()));

        var result = await handler.Handle(
            new PromoteCandidateCommand(
                userId, candidate.Id, OverrideRisk: true, ProposedUsd: 9_000m, Origin: ThesisEventOrigin.Ledger),
            CancellationToken.None);

        result.ThesisId.Should().BeNull();
        result.Gate.Decision.Should().Be(RiskGateDecision.Refused);
        result.Gate.RuleKey.Should().Be("max_position_weight");
        result.Gate.LimitValue.Should().Be(0.25m);
        result.Note.Should().Contain("owner");
        save.Calls.Should().Be(0);
        signals.Signals.Should().BeEmpty();
        candidate.Status.Should().Be(CandidateStatus.Active);
        gate.LastOverrideRisk.Should().BeFalse("the gate is asked without the override Ledger cannot hold");
    }

    [Fact]
    public async Task Reject_ByLedger_RecordsLedgerOriginAndReasonInTheAudit()
    {
        var candidates = new FakeCandidateRepository();
        var userId = Guid.NewGuid();
        var candidate = SeedActive(candidates, userId, "MSFT");
        var events = new RecordingThesisEventRecorder();
        var handler = new RejectCandidateCommandHandler(candidates, events, new InlineResearchWriteScope());

        await handler.Handle(
            new RejectCandidateCommand(userId, candidate.Id, "valuation too rich", ThesisEventOrigin.Ledger),
            CancellationToken.None);

        var rejected = events.Audited.Should().ContainSingle(e => e.EventType == ThesisEventType.Rejected).Subject;
        rejected.Origin.Should().Be(ThesisEventOrigin.Ledger);
        rejected.Audit!.Rationale.Should().Be("valuation too rich");
        candidate.Status.Should().Be(CandidateStatus.Rejected);
    }

    [Fact]
    public async Task Expire_MarksExpired_AndAppendsFinalScoreSnapshot()
    {
        var candidates = new FakeCandidateRepository();
        var scores = new FakeCandidateScoreRepository();
        var userId = Guid.NewGuid();

        var candidate = new OpportunityCandidate
        {
            UserId = userId,
            Ticker = "MSFT",
            Source = CandidateSource.User,
            Status = CandidateStatus.Active,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1),
        };
        candidates.Candidates.Add(candidate);
        scores.Scores.Add(new CandidateScore
        {
            CandidateId = candidate.Id,
            StructureScore = 60,
            FundamentalsScore = 70,
        });

        var events = new RecordingThesisEventRecorder();
        var handler = new ExpireCandidatesCommandHandler(candidates, scores, events, new FakeOpportunityAlertGenerator());

        var result = await handler.Handle(
            new ExpireCandidatesCommand(DateTimeOffset.UtcNow), CancellationToken.None);

        result.ExpiredCount.Should().Be(1);
        events.Events.Should().Contain(ThesisEventType.Expired);
        candidate.Status.Should().Be(CandidateStatus.Expired);

        // Final snapshot appended → two score rows for the candidate.
        scores.Scores.Count(s => s.CandidateId == candidate.Id).Should().Be(2);
    }
}
