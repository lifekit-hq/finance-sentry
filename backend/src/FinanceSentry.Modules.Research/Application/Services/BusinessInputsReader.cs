namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Modules.Research.Application.Services.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Fundamentals;
using FinanceSentry.Modules.Research.Domain.Scoring;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Infrastructure.Caching;

/// <summary>The three fiscal years behind the Business checks, as a seam so the scorecard can be read against fixed filings.</summary>
public interface IBusinessInputsReader
{
    Task<IReadOnlyList<BusinessYear>> ReadAsync(string symbol, CancellationToken ct);
}

/// <summary>
/// Reads the last three fiscal years behind the Business checks (verdict rules v3) from filings the app already reads: the
/// fundamentals chain (<see cref="IFundamentalsService"/>: revenue, operating income, cash flow, debt, cash, equity, diluted
/// shares) and the statement history (<see cref="IDcfInputsSource"/>: depreciation and interest expense). The derived
/// figures are the ones <c>get_fundamentals</c> shows: free cash flow, return on equity and return on invested capital.
/// A year's figure the filings do not carry stays null. Cached per share per day, since the reads are heavier than a word.
/// </summary>
public sealed class BusinessInputsReader(
    IFundamentalsService fundamentals,
    IDcfInputsSource statements,
    TtlCache<IReadOnlyList<BusinessYear>> cache,
    TimeProvider clock) : IBusinessInputsReader
{
    public const int Years = 3;

    private const int MaxFacts = 20;
    private const int PeriodToleranceDays = 45;

    public async Task<IReadOnlyList<BusinessYear>> ReadAsync(string symbol, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return await cache.GetOrFetchAsync(
            $"{symbol.Trim().ToUpperInvariant()}|{today:yyyy-MM-dd}",
            async token => (await ReadUncachedAsync(symbol, token), true),
            ct);
    }

    private async Task<IReadOnlyList<BusinessYear>> ReadUncachedAsync(string symbol, CancellationToken ct)
    {
        var facts = (await fundamentals.GetFundamentalsAsync(symbol, MaxFacts, ct)).Facts;
        var inputs = await statements.GetAsync(symbol, ct);

        var revenue = Annual(facts, FundamentalMath.RevenueConcept);
        var operating = Annual(facts, "OperatingIncome");
        var shares = Annual(facts, "DilutedShares");
        var cash = DerivedFundamentalsMath.FreeCashFlow(facts, 0, Years + 1)
            .Where(p => p.Basis == FundamentalsBasis.Annual)
            .ToDictionary(p => p.PeriodEnd);
        var roic = DerivedFundamentalsMath.ReturnOnInvestedCapital(facts, Years + 1).ToDictionary(p => p.PeriodEnd);
        var roe = DerivedFundamentalsMath.ReturnOnEquity(facts, Years + 1).ToDictionary(p => p.PeriodEnd);

        var ends = revenue.Keys.Union(operating.Keys).Union(cash.Keys).Union(roic.Keys).Union(shares.Keys)
            .OrderByDescending(e => e)
            .Take(Years)
            .ToList();
        var years = new List<BusinessYear>(ends.Count);
        foreach (var end in ends)
        {
            roic.TryGetValue(end, out var r);
            cash.TryGetValue(end, out var c);
            var operatingFact = operating.GetValueOrDefault(end);
            // EBITDA and interest cover join the chain's operating income to the statement's depreciation and interest, so
            // they are read only when both are in one currency; a ratio never mixes figures a provider states differently.
            var statement = inputs is { Currency: { } statementCurrency } && operatingFact is { } fact
                && string.Equals(fact.Unit, statementCurrency, StringComparison.OrdinalIgnoreCase)
                    ? inputs.Annual.FirstOrDefault(a => Math.Abs(a.PeriodEnd.DayNumber - end.DayNumber) <= PeriodToleranceDays)
                    : null;
            var operatingIncome = operatingFact?.Value;
            decimal? netDebt = r?.Debt is { } debt && r.Cash is { } held ? debt - held : null;
            decimal? ebitda = operatingIncome is { } oi && statement?.DepreciationAndAmortization is { } da ? oi + da : null;
            years.Add(new BusinessYear(
                end,
                revenue.GetValueOrDefault(end)?.Value,
                operatingIncome,
                c?.OperatingCashFlow,
                c?.Capex,
                r?.ReturnOnInvestedCapital,
                roe.GetValueOrDefault(end)?.ReturnOnEquity,
                netDebt,
                ebitda,
                statement?.InterestExpense,
                shares.GetValueOrDefault(end)?.Value));
        }

        return years;
    }

    private static Dictionary<DateOnly, FundamentalFact> Annual(IReadOnlyList<FundamentalFact> facts, string concept) =>
        FundamentalMath.SelectPeriods(facts, concept, ThesisPeriodType.Annual).ToDictionary(f => f.PeriodEnd);
}
