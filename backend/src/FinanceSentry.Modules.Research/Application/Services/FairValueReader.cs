namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Infrastructure.Caching;
using Microsoft.Extensions.Logging;

/// <summary>
/// What the two fair-value models say, in the major unit of their currency (a pence or cents quote is converted).
/// Null figures mean the model could not be read: never zero. A model that answered with no figure carries its own
/// reason (and the DCF its detail), so the price tag can say why it is missing.
/// </summary>
public sealed record FairValueRead(
    decimal? DcfLow,
    decimal? DcfHigh,
    string? DcfCurrency,
    decimal? PeerValue,
    string? PeerCurrency,
    string? DcfReason = null,
    string? DcfDetail = null,
    string? PeerReason = null);

/// <summary>The fair-value range behind the price tag, as a seam so the scorecard can be read against fixed models.</summary>
public interface IFairValueReader
{
    Task<FairValueRead> ReadAsync(string symbol, CancellationToken ct);
}

/// <summary>
/// Reads the fair-value range the price tag uses from the two models the app already has: the DCF
/// (<see cref="GetDcfValuationQuery"/>: the range of its WACC and terminal-growth grid, else its value per share) and the
/// peer comparison (<see cref="GetCompsValuationQuery"/>: the value at the peer median). Heavier than a verdict word, so
/// cached per share per day; a model that threw is read as missing and that day's read is not cached.
/// </summary>
public sealed class FairValueReader(
    IQueryHandler<GetDcfValuationQuery, DcfValuationResult> dcf,
    IQueryHandler<GetCompsValuationQuery, CompsValuationResult> comps,
    TtlCache<FairValueRead> cache,
    TimeProvider clock,
    ILogger<FairValueReader> logger) : IFairValueReader
{
    public async Task<FairValueRead> ReadAsync(string symbol, CancellationToken ct)
    {
        var ticker = symbol.Trim().ToUpperInvariant();
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return await cache.GetOrFetchAsync($"{ticker}|{today:yyyy-MM-dd}", token => FetchAsync(ticker, token), ct);
    }

    private async Task<(FairValueRead Value, bool Cacheable)> FetchAsync(string ticker, CancellationToken ct)
    {
        var cacheable = true;
        decimal? dcfLow = null;
        decimal? dcfHigh = null;
        string? dcfCurrency = null;
        string? dcfReason = null;
        string? dcfDetail = null;
        try
        {
            var result = await dcf.Handle(new GetDcfValuationQuery(ticker), ct);
            if (result.Summary is { } summary)
            {
                var (currency, divisor) = MinorUnitCurrency.Normalize(result.Currency);
                dcfLow = (summary.RangeLow ?? summary.ValuePerShare) / divisor;
                dcfHigh = (summary.RangeHigh ?? summary.ValuePerShare) / divisor;
                dcfCurrency = currency;
            }
            else
            {
                dcfReason = result.NotEvaluableReason;
                dcfDetail = result.Detail;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            cacheable = false;
            logger.LogWarning(ex, "Fair value: the DCF for {Ticker} could not be read", LogValue.Escape(ticker));
        }

        decimal? peerValue = null;
        string? peerCurrency = null;
        string? peerReason = null;
        try
        {
            var result = await comps.Handle(new GetCompsValuationQuery(ticker, null), ct);
            if (result.Summary?.ImpliedValueMedian is { } median)
            {
                var (currency, divisor) = MinorUnitCurrency.Normalize(result.Currency);
                peerValue = median / divisor;
                peerCurrency = currency;
            }
            else
            {
                peerReason = result.NotEvaluableReason;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            cacheable = false;
            logger.LogWarning(ex, "Fair value: the peer comparison for {Ticker} could not be read", LogValue.Escape(ticker));
        }

        return (new FairValueRead(dcfLow, dcfHigh, dcfCurrency, peerValue, peerCurrency, dcfReason, dcfDetail, peerReason), cacheable);
    }
}
