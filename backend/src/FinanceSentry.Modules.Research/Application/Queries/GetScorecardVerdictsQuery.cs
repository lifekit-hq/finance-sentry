namespace FinanceSentry.Modules.Research.Application.Queries;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Domain.Scoring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>
/// The verdict word (and what would turn it into BUY) of many symbols in one read, for the Accounts position rows (spec 726 US2): one request
/// instead of one scorecard call per row. Each symbol goes through the same <see cref="GetScorecardQuery"/> as the
/// single read, so a chip can never disagree with the dossier. A symbol whose scorecard cannot be read keeps a row
/// with the typed gap reason <see cref="ScorecardGapReason.Unreadable"/> (and is logged), so one bad name never blanks the rest and
/// its chip says why instead of vanishing. Input is trimmed, upper-cased, de-duplicated and capped at
/// <see cref="MaxSymbols"/>; rows come back in that order.
/// </summary>
public sealed record GetScorecardVerdictsQuery(IReadOnlyList<string> Symbols) : IQuery<IReadOnlyList<ScorecardVerdictSummary>>
{
    public const int MaxSymbols = 50;

    /// <summary>
    /// How many scorecards are read at once. Each read waits mostly on its providers, so a batch takes about as long as
    /// its slowest reads rather than the sum of all of them; SEC EDGAR's request pacing is shared by every read.
    /// </summary>
    public const int MaxConcurrentReads = 4;
}

public sealed class GetScorecardVerdictsQueryHandler(
    IServiceScopeFactory scopes,
    ILogger<GetScorecardVerdictsQueryHandler> logger)
    : IQueryHandler<GetScorecardVerdictsQuery, IReadOnlyList<ScorecardVerdictSummary>>
{
    public async Task<IReadOnlyList<ScorecardVerdictSummary>> Handle(GetScorecardVerdictsQuery query, CancellationToken ct)
    {
        var symbols = query.Symbols
            .Select(s => s.Trim().ToUpperInvariant())
            .Where(s => s.Length > 0)
            .Distinct()
            .Take(GetScorecardVerdictsQuery.MaxSymbols)
            .ToList();

        var result = new ScorecardVerdictSummary[symbols.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, symbols.Count),
            new ParallelOptions { MaxDegreeOfParallelism = GetScorecardVerdictsQuery.MaxConcurrentReads, CancellationToken = ct },
            async (index, token) => result[index] = await ReadAsync(symbols[index], token));
        return result;
    }

    // Each read runs in a scope of its own: a scope's DbContext allows one operation at a time, so reads that share the
    // request's scope could only run one after another.
    private async Task<ScorecardVerdictSummary> ReadAsync(string symbol, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var scorecard = scope.ServiceProvider.GetRequiredService<IQueryHandler<GetScorecardQuery, ScorecardResult>>();
        try
        {
            var card = await scorecard.Handle(new GetScorecardQuery(symbol), ct);
            return new ScorecardVerdictSummary(symbol, card.Verdict.Word, card.Verdict.FiredRuleId, card.Verdict.TurnsBuyWhen, card.Verdict.WaitReasonLabel);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex, "Scorecard verdict for {Symbol} could not be read and was reported as a gap",
                LogValue.Escape(symbol));
            return new ScorecardVerdictSummary(symbol, null, null, null, null, ScorecardGapReason.Unreadable);
        }
    }
}
