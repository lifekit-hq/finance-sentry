namespace FinanceSentry.API.Commands;

using FinanceSentry.Modules.Research.Application.Services;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// One-shot repair of the price stamps on coin subjects' events: events recorded before every reader quoted a coin under
/// its dollar pair carry the price of the listed security sharing the coin's symbol. See
/// <see cref="CoinEventRepriceService"/>. Run it once, after the pair-quoting readers are deployed.
///
/// Invoked via <c>dotnet FinanceSentry.API.dll reprice-coin-events [--apply | --undo]</c>
/// (<c>scripts/reprice-coin-events.sh</c>) - not a web endpoint. Without a flag it is a dry run: it prints every stamped
/// event of a coin subject, its subject price old against new, and writes nothing. <c>--apply</c> backs the events it
/// changes up to <c>research.thesis_events_backup_coin_pair</c> first, then re-prices their subject leg in one
/// transaction; running it again changes nothing. <c>--undo</c> puts the backed-up prices back.
/// </summary>
public static class RepriceCoinEventsCommand
{
    public const string Verb = "reprice-coin-events";

    public static async Task RunAsync(IServiceProvider services, string[] args)
    {
        var apply = args.Contains("--apply");
        var undo = args.Contains("--undo");
        if (apply && undo)
        {
            Console.Error.WriteLine($"[{Verb}] --apply and --undo are mutually exclusive.");
            Environment.ExitCode = 2;
            return;
        }

        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<CoinEventRepriceService>();

        if (undo)
        {
            var restored = await service.UndoAsync();
            Console.WriteLine($"[{Verb}] UNDO: {restored} events restored from research.{CoinEventRepriceService.BackupTable}.");
            return;
        }

        Console.WriteLine($"[{Verb}] {(apply ? "APPLY" : "DRY RUN (nothing is written)")}");
        var report = await service.RepairAsync(apply);

        Console.WriteLine("event                                 subject      ticker  symbol    type       day         status     subject price (old -> new)");
        foreach (var r in report.Rows)
        {
            Console.WriteLine(
                $"{r.EventId}  {r.SubjectType,-11}  {r.Ticker,-6}  {r.Symbol,-8}  {r.EventType,-9}  {r.Timestamp:yyyy-MM-dd}  {r.Status,-9}  " +
                $"{r.OldSubjectPrice,12:0.######} -> {r.NewSubjectPrice:0.######}");
        }

        Console.WriteLine(
            $"[{Verb}] {report.Rows.Count} stamped coin events: pending={report.Pending} unchanged={report.Unchanged} unpriced={report.Unpriced}");
        Console.WriteLine(apply
            ? $"[{Verb}] applied: {(report.Applied ? report.Pending : 0)} events re-priced; originals in research.{CoinEventRepriceService.BackupTable}."
            : $"[{Verb}] dry run only. Re-run with --apply to write.");
    }
}
