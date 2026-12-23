namespace FinanceSentry.API.Commands;

using FinanceSentry.Core.Connections;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Records a manual data fix made outside the app - a repair verb, or a change written by hand to a synced account's
/// rows - so that account's sync streak ends today (VISION.md, Done measure 1: a data fix resets the count). Each argument
/// is a subject id as the streak surfaces name it (<c>id</c> in <c>GET /api/v1/sync-streaks</c> and <c>get_sync_streaks</c>):
/// a bank account's id, or a broker's or exchange's connection id.
///
/// Invoked via <c>dotnet FinanceSentry.API.dll record-data-fix &lt;subject id&gt; [&lt;subject id&gt;...]</c>
/// (<c>scripts/record-data-fix.sh</c>) - not a web endpoint. Exits 2 for an id that is not a guid or that the record holds
/// no day of; the other ids are still recorded.
/// </summary>
public static class RecordDataFixCommand
{
    public const string Verb = "record-data-fix";

    public static async Task RunAsync(IServiceProvider services, string[] args)
    {
        var ids = args.Skip(1).ToList();
        if (ids.Count == 0)
        {
            Console.Error.WriteLine($"[{Verb}] usage: {Verb} <subject id> [<subject id>...]");
            Environment.ExitCode = 2;
            return;
        }

        var recorder = services.GetRequiredService<ISyncDayRecorder>();
        var now = (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        foreach (var raw in ids)
        {
            if (!Guid.TryParse(raw, out var id))
            {
                Console.Error.WriteLine($"[{Verb}] '{raw}' is not a guid.");
                Environment.ExitCode = 2;
                continue;
            }

            var subject = await recorder.RecordDataFixAsync(id, now);
            if (subject is null)
            {
                Console.Error.WriteLine($"[{Verb}] {id}: no sync day is recorded for it; nothing written.");
                Environment.ExitCode = 2;
                continue;
            }

            Console.WriteLine(
                $"[{Verb}] {subject.Provider} {subject.Kind} {subject.Id}: data fix recorded on {now:yyyy-MM-dd}; its streak restarts the next day.");
        }
    }
}
