namespace FinanceSentry.Tests.Integration.Shared;

using Npgsql;

/// <summary>
/// Waits until a second writer has either queued on a row lock or finished, so a test can tell those two apart
/// without guessing how long the database needs.
/// </summary>
public static class LockWait
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public static async Task UntilBlockedOrDoneAsync(string connectionString, Task other)
    {
        using var deadline = new CancellationTokenSource(Patience);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(deadline.Token);
        await using var waiting = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
            connection);

        while (!other.IsCompleted && (long)(await waiting.ExecuteScalarAsync(deadline.Token))! == 0)
            await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token);
    }
}
