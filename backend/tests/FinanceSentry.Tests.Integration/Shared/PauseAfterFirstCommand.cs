namespace FinanceSentry.Tests.Integration.Shared;

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

/// <summary>
/// Holds one DbContext, once its first database command has run, until the test releases it: the test then decides
/// which other writer lands between that writer's read and its write. A context that runs its commands under this
/// interceptor stalls at most once; later commands pass. Naming a table makes the first command that mentions it the
/// one that counts. A first command that fails counts as reached without a
/// pause, so a writer the database rejects fails its test instead of leaving it waiting.
/// </summary>
public sealed class PauseAfterFirstCommand(string? table = null) : DbCommandInterceptor
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _paused;

    /// <summary>Completes when the context's first command has run or failed; faults if neither happens in time.</summary>
    public Task Reached => _reached.Task.WaitAsync(Patience);

    public void Release() => _released.TrySetResult();

    public override async ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        await PauseOnceAsync(command);
        return result;
    }

    public override async ValueTask<int> NonQueryExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await PauseOnceAsync(command);
        return result;
    }

    public override async ValueTask<object?> ScalarExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        await PauseOnceAsync(command);
        return result;
    }

    public override Task CommandFailedAsync(
        DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (Counts(command))
        {
            Interlocked.Exchange(ref _paused, 1);
            _reached.TrySetResult();
        }

        return Task.CompletedTask;
    }

    private bool Counts(DbCommand command) =>
        table is null || command.CommandText.Contains(table, StringComparison.Ordinal);

    private async Task PauseOnceAsync(DbCommand command)
    {
        if (!Counts(command) || Interlocked.Exchange(ref _paused, 1) != 0)
            return;

        _reached.TrySetResult();
        await _released.Task.WaitAsync(Patience);
    }
}
