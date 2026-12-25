namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Domain;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Utils;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Recommendations;
using Microsoft.Extensions.Logging;

/// <summary>What a proposal on one ticker is sized against: the holding (if any), the book total and the price.</summary>
public sealed record RecommendationPosition(
    string Ticker,
    decimal Quantity,
    decimal PositionUsd,
    decimal BookTotalUsd,
    decimal UnitPriceUsd,
    decimal? LimitPrice,
    string? LimitCurrency,
    string Venue,
    bool Fractional,
    bool Held,
    string? AssetClass);

/// <summary>
/// Reads the book and a quote for a proposal (#1069). The book is the holdings source of truth; the quote, when one
/// comes back, gives the limit price in the listing's major currency and the USD unit price through
/// <see cref="CurrencyConverter"/>. Without a quote the unit price falls back to the holding's own USD value per unit.
/// A coin (<see cref="SubjectQuoteSymbols"/>) sizes to fractional units; held, it sizes at the venue's own value per
/// unit, and once sold, or when only a thesis records it, at its dollar pair's quote, never the listed security sharing
/// its symbol. The order goes to the largest holding's venue; a sold coin goes back to the crypto venue that recorded it
/// last (<see cref="ICoinSymbolReader.ReadVenuesAsync"/>), and any other name not held to the broker. Returns null when
/// there is no price to size from. Job-safe: the book, coin and quote reads carry no person.
/// </summary>
public sealed class RecommendationPositionReader(
    IBookFiguresService bookFigures,
    IMarketDataService marketData,
    ICoinSymbolReader coinSymbols,
    ILogger<RecommendationPositionReader> logger)
{
    private const string DefaultVenue = "IBKR";

    public async Task<RecommendationPosition?> ReadAsync(Guid userId, string ticker, CancellationToken ct)
    {
        var book = await bookFigures.ReadAsync(userId, ct);
        return await ReadAsync(userId, book, ticker, ct);
    }

    public async Task<RecommendationPosition?> ReadAsync(Guid userId, BookFigures book, string ticker, CancellationToken ct)
    {
        // A name held on more than one venue counts once for its weight; the order goes to the largest holding's venue.
        var matches = book.Positions
            .Where(p => p.Symbol.Equals(ticker, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.UsdValue)
            .ToList();
        var position = matches.FirstOrDefault();
        var quantity = matches.Sum(p => p.Quantity);
        var positionUsd = matches.Sum(p => p.UsdValue);
        var held = quantity > 0m;
        var quoteSymbols = await SubjectQuoteSymbols.ReadAsync(coinSymbols, userId, book, ct);
        var coinVenues = await coinSymbols.ReadVenuesAsync(userId, ct);
        var fractional = quoteSymbols.IsCoin(ticker);

        var (limitPrice, currency) = fractional && held ? (null, null) : await TryQuoteAsync(quoteSymbols.For(ticker), ct);
        var unitUsd = limitPrice is decimal lp
            ? CurrencyConverter.ToUsd(lp, currency ?? "USD")
            : held ? positionUsd / quantity : 0m;

        if (unitUsd <= 0m)
        {
            return null;
        }

        if (limitPrice is null && held)
        {
            limitPrice = PriceRounding.Round(unitUsd);
            currency = "USD";
        }

        return new RecommendationPosition(
            ticker,
            held ? quantity : 0m,
            held ? positionUsd : 0m,
            book.TotalValueUsd,
            unitUsd,
            limitPrice,
            currency,
            VenueOf(position, coinVenues, ticker),
            fractional,
            held,
            position is null ? null : AssetClassNormalizer.Normalize(position.AssetClass));
    }

    private static string VenueOf(
        BookFigurePosition? position, IReadOnlyDictionary<string, string> coinVenues, string ticker)
    {
        if (position is not null)
        {
            return RecommendationOrderText.VenueLabel(position.Provider);
        }

        return coinVenues.TryGetValue(ticker.Trim(), out var provider)
            ? RecommendationOrderText.VenueLabel(provider)
            : DefaultVenue;
    }

    private async Task<(decimal? Price, string? Currency)> TryQuoteAsync(string quoteSymbol, CancellationToken ct)
    {
        try
        {
            var quotes = await marketData.GetQuotesAsync([quoteSymbol], ct);
            if (quotes.TryGetValue(quoteSymbol, out var quote) && quote.Price > 0m)
            {
                var (currency, divisor) = MinorUnitCurrency.Normalize(quote.Currency);
                return (quote.Price / divisor, currency ?? "USD");
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex, "Recommendation sizing: quote unavailable for {Ticker}; using the book price", LogValue.Escape(quoteSymbol));
        }

        return (null, null);
    }
}
