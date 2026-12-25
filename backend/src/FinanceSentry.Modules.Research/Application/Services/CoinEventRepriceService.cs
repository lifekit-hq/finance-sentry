namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

public enum CoinEventRepriceStatus
{
    /// <summary>The stamped subject price differs from the pair's price at the event day's midnight: apply re-prices it.</summary>
    Pending,

    /// <summary>The event already carries the pair's price (an earlier apply).</summary>
    Unchanged,

    /// <summary>The price source has no close under the pair for the day before the event's; left alone.</summary>
    Unpriced,
}

/// <summary>One stamped event of a coin subject, its subject price before against after.</summary>
public sealed record CoinEventRepriceRow(
    Guid EventId,
    Guid UserId,
    string Ticker,
    string Symbol,
    ThesisSubjectType SubjectType,
    ThesisEventType EventType,
    DateTimeOffset Timestamp,
    decimal OldSubjectPrice,
    decimal? NewSubjectPrice,
    CoinEventRepriceStatus Status);

public sealed record CoinEventRepriceReport(bool Applied, IReadOnlyList<CoinEventRepriceRow> Rows)
{
    public int Pending => Rows.Count(r => r.Status == CoinEventRepriceStatus.Pending);

    public int Unchanged => Rows.Count(r => r.Status == CoinEventRepriceStatus.Unchanged);

    public int Unpriced => Rows.Count(r => r.Status == CoinEventRepriceStatus.Unpriced);
}

/// <summary>
/// One-shot repair for events of coin subjects stamped before every reader quoted a coin under its dollar pair
/// (<see cref="SubjectQuoteSymbols"/>): those carry the price of the listed security sharing the coin's symbol (an ETH
/// or XRP fund), so a return from one of them to a pair-priced quote compares unrelated instruments. Only the subject
/// leg is wrong, so only it is replaced: with the pair's price at 00:00 UTC on the event's day, the close of the pair's
/// daily bar dated the day before (a coin's bar runs midnight to midnight UTC). That is the latest close at or before
/// the event, so no repaired stamp reads a price from after its event. The benchmark leg was quoted live at the event
/// and stays as stamped. Pending events are left to the weekly backfill (<see cref="EventDayPricer"/>).
/// <para>
/// A dry run (the default) reads and reports and writes nothing, not even the backup table. Apply, in one transaction:
/// creates <c>research.thesis_events_backup_coin_pair</c> if missing, copies each pending event's original row in (an
/// event already in the backup is never copied again, so the backup always holds the originals), then writes the new
/// subject prices. Undo copies the backed-up prices and pending flags back onto their events. Prices are rounded to
/// the column's six places before they are compared, so a second apply finds every event unchanged.
/// </para>
/// </summary>
public sealed class CoinEventRepriceService(
    ResearchDbContext db,
    IThesisEventRepository events,
    ICoinSymbolReader coinSymbols,
    IMarketDataService marketData)
{
    public const string BackupTable = "thesis_events_backup_coin_pair";

    private const int PriceScale = 6;
    private const string Backup = "research." + BackupTable;

    public async Task<CoinEventRepriceReport> RepairAsync(bool apply, CancellationToken ct = default)
    {
        var rows = new List<CoinEventRepriceRow>();
        foreach (var userId in await events.GetUserIdsWithEventsUnscopedAsync(ct))
        {
            var symbols = await SubjectQuoteSymbols.ReadAsync(coinSymbols, userId, ct);
            var stamped = (await events.ListUnscopedAsync(userId, subjectId: null, ct))
                .Where(e => !e.PricesPending && e.SubjectPrice is not null && symbols.IsCoin(e.Ticker))
                .OrderBy(e => e.Timestamp)
                .ToList();
            if (stamped.Count == 0)
            {
                continue;
            }

            var since = BarBefore(stamped[0]);
            var closesBySymbol = new Dictionary<string, Dictionary<DateOnly, decimal>>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in stamped)
            {
                var symbol = symbols.For(e.Ticker);
                if (!closesBySymbol.TryGetValue(symbol, out var closes))
                {
                    closes = (await marketData.GetDailyClosesAsync(symbol, since, ct))
                        .Where(c => c.Close > 0m)
                        .GroupBy(c => c.Date)
                        .ToDictionary(g => g.Key, g => g.Last().Close);
                    closesBySymbol[symbol] = closes;
                }

                decimal? newSubject = closes.TryGetValue(BarBefore(e), out var close) ? Math.Round(close, PriceScale) : null;
                var status = newSubject is null
                    ? CoinEventRepriceStatus.Unpriced
                    : newSubject == e.SubjectPrice
                        ? CoinEventRepriceStatus.Unchanged
                        : CoinEventRepriceStatus.Pending;

                rows.Add(new CoinEventRepriceRow(
                    e.Id, e.UserId, e.Ticker, symbol, e.SubjectType, e.EventType, e.Timestamp,
                    e.SubjectPrice!.Value, newSubject, status));
            }
        }

        var pending = rows.Where(r => r.Status == CoinEventRepriceStatus.Pending).ToList();
        var report = new CoinEventRepriceReport(apply && pending.Count > 0, rows);
        if (!apply || pending.Count == 0)
        {
            return report;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await BackUpAsync([.. pending.Select(r => r.EventId)], ct);
        foreach (var row in pending)
        {
            // Guarded on the event still being stamped, so a backfill or repeat in between is a no-op.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE research.thesis_events SET "SubjectPrice" = {row.NewSubjectPrice}
                WHERE "Id" = {row.EventId} AND NOT "PricesPending"
                """, ct);
        }

        await transaction.CommitAsync(ct);
        return report;
    }

    /// <summary>Puts every backed-up event's prices and pending flag back; returns how many events it restored.</summary>
    public async Task<int> UndoAsync(CancellationToken ct = default)
    {
        var exists = await db.Database
            .SqlQuery<bool>($"SELECT to_regclass({Backup}) IS NOT NULL AS \"Value\"")
            .SingleAsync(ct);
        if (!exists)
        {
            return 0;
        }

        return await db.Database.ExecuteSqlRawAsync(
            "UPDATE research.thesis_events e SET \"SubjectPrice\" = b.\"SubjectPrice\", \"BenchmarkPrice\" = b.\"BenchmarkPrice\","
            + " \"PricesPending\" = b.\"PricesPending\" FROM " + Backup + " b WHERE e.\"Id\" = b.\"Id\"",
            ct);
    }

    // The pair's daily bar that closed at 00:00 UTC on the event's day.
    private static DateOnly BarBefore(ThesisEvent e) => DateOnly.FromDateTime(e.Timestamp.UtcDateTime).AddDays(-1);

    // The backup takes the live table's shape (LIKE) plus when the copy was made. Rows are copied only while absent from
    // the backup, so it keeps the originals however often the repair runs.
    private async Task BackUpAsync(Guid[] eventIds, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TABLE IF NOT EXISTS " + Backup
            + " (LIKE research.thesis_events INCLUDING DEFAULTS, backed_up_at timestamp with time zone NOT NULL DEFAULT now());",
            ct);

        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO " + Backup + " SELECT e.*, now() FROM research.thesis_events e"
            + " WHERE e.\"Id\" = ANY({0})"
            + " AND NOT EXISTS (SELECT 1 FROM " + Backup + " b WHERE b.\"Id\" = e.\"Id\")",
            [eventIds], ct);
    }
}
