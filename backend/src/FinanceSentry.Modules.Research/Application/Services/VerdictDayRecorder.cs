namespace FinanceSentry.Modules.Research.Application.Services;

using System.Text.Json;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Domain.Scoring;
using Microsoft.Extensions.Logging;

/// <summary>What one recording run did.</summary>
public sealed record VerdictRecordingSummary(int Users, int Recorded, int Failed);

/// <summary>
/// Records today's verdict for every share the owner holds or watches: one <see cref="VerdictDay"/> per user, ticker and day,
/// with the word, the rule that fired and the readings and inputs it came from. It reads through the same scorecard query the
/// dossier uses, so a stored word can never disagree with the screen. Coins are left out (they stay NOT SCORED). A share
/// whose read fails is skipped and counted, never stored half; the run then fails once every other share is saved, so a
/// partly recorded day is never green. No model call.
/// </summary>
public sealed class VerdictDayRecorder(
    IBankingTotalsReader banking,
    ICoverageUniverseUsers users,
    IBrokerageHoldingsReader holdings,
    IWatchlistReader watchlist,
    ICoinSymbolReader coinSymbols,
    IQueryHandler<GetScorecardQuery, ScorecardResult> scorecard,
    IVerdictDayRepository repository,
    ILogger<VerdictDayRecorder> logger)
{
    // The same "held" universe as the other nightly readers: a REIT, bond, option or cash row is no share, and its name would
    // not fit the 20-character ticker column and fail the whole night's run. A fund is an STK row and reads through its holdings.
    private const string EquityInstrumentType = "STK";
    private const string Held = "held";
    private const string Watched = "watched";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<VerdictRecordingSummary> RecordAllAsync(DateTimeOffset asOf, CancellationToken ct = default)
    {
        var userIds = new HashSet<Guid>(await banking.GetActiveUserIdsAsync(ct));
        userIds.UnionWith(await users.ListUserIdsAsync(ct));

        var recorded = 0;
        var failed = 0;
        foreach (var userId in userIds)
        {
            var (done, bad) = await RecordUserAsync(userId, asOf, ct);
            recorded += done;
            failed += bad;
        }

        logger.LogInformation(
            "Verdict recording: users {Users}, recorded {Recorded}, failed {Failed}", userIds.Count, recorded, failed);
        if (failed > 0)
        {
            throw new InvalidOperationException($"{failed} verdict(s) could not be recorded; the others were saved.");
        }

        return new VerdictRecordingSummary(userIds.Count, recorded, failed);
    }

    public async Task<(int Recorded, int Failed)> RecordUserAsync(Guid userId, DateTimeOffset asOf, CancellationToken ct = default)
    {
        var day = DateOnly.FromDateTime(asOf.UtcDateTime);
        var coins = await coinSymbols.ReadAsync(userId, ct);
        var origins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var holding in await holdings.GetHoldingsAsync(userId, ct))
        {
            if (string.Equals(holding.InstrumentType, EquityInstrumentType, StringComparison.OrdinalIgnoreCase))
            {
                Add(origins, holding.Symbol, Held);
            }
        }

        foreach (var ticker in await watchlist.ListTickersAsync(userId, ct))
        {
            Add(origins, ticker, Watched);
        }

        var recorded = 0;
        var failed = 0;
        foreach (var (ticker, origin) in origins.OrderBy(o => o.Key, StringComparer.Ordinal))
        {
            if (coins.Contains(ticker))
            {
                continue;
            }

            try
            {
                var card = await scorecard.Handle(new GetScorecardQuery(ticker), ct);
                await repository.UpsertUnscopedAsync(ToRow(userId, ticker, day, origin, card, asOf), ct);
                recorded++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                logger.LogWarning(ex, "Verdict recording: {Ticker} could not be read for user {UserId}", LogValue.Escape(ticker), userId);
            }
        }

        return (recorded, failed);
    }

    public static VerdictDay ToRow(Guid userId, string ticker, DateOnly day, string origin, ScorecardResult card, DateTimeOffset at) =>
        new()
        {
            UserId = userId,
            Ticker = ticker,
            AsOf = day,
            Word = card.Verdict.Word,
            RuleId = card.Verdict.FiredRuleId,
            RulesVersion = card.Verdict.RulesVersion,
            BusinessScore = card.Business?.Score,
            PriceTag = card.PriceTag?.Class,
            Origin = origin,
            RecordedAt = at,
            Readings = JsonSerializer.Serialize(
                new
                {
                    business = card.Business,
                    priceTag = card.PriceTag,
                    timing = card.Timing,
                    valuation = new { card.Valuation.Price, card.Valuation.Currency, card.Valuation.IsStale, card.Valuation.PremiumPct },
                    lookThrough = card.LookThrough,
                    waitReason = card.Verdict.WaitReason,
                },
                Json),
        };

    private static void Add(Dictionary<string, string> origins, string? symbol, string origin)
    {
        var ticker = symbol?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(ticker))
        {
            return;
        }

        origins[ticker] = origins.TryGetValue(ticker, out var existing) && existing != origin ? $"{Held},{Watched}" : origin;
    }
}

/// <summary>The users whose coverage the verdict recording also reads, so a user with holdings but no banking is still recorded.</summary>
public interface ICoverageUniverseUsers
{
    Task<IReadOnlyList<Guid>> ListUserIdsAsync(CancellationToken ct = default);
}

public sealed class CoverageUniverseUsers(ICoverageRepository coverage, IIpsRepository ips) : ICoverageUniverseUsers
{
    public async Task<IReadOnlyList<Guid>> ListUserIdsAsync(CancellationToken ct = default)
    {
        var ids = new HashSet<Guid>(await coverage.ListUserIdsUnscopedAsync(ct));
        ids.UnionWith(await ips.GetUserIdsWithCurrentIpsUnscopedAsync(ct));
        return ids.ToList();
    }
}
