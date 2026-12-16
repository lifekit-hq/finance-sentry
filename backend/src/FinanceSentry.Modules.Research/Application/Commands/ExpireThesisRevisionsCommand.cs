namespace FinanceSentry.Modules.Research.Application.Commands;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Research.Domain.Repositories;

/// <summary>
/// Expires every pending thesis revision past its expiry, across users. Expired rows stay. Each row is expired only while
/// it is still Pending, so a decision or a newer proposal that lands after the listing is kept. Returns how many expired.
/// </summary>
public sealed record ExpireThesisRevisionsCommand(DateTimeOffset AsOf) : ICommand<int>;

public sealed class ExpireThesisRevisionsCommandHandler(IThesisRevisionRepository repo)
    : ICommandHandler<ExpireThesisRevisionsCommand, int>
{
    public async Task<int> Handle(ExpireThesisRevisionsCommand command, CancellationToken ct)
    {
        var overdue = await repo.ListExpiredUnscopedAsync(command.AsOf, ct);
        var count = 0;
        foreach (var revision in overdue)
        {
            if (await repo.TryExpireUnscopedAsync(revision.UserId, revision.Id, ct))
            {
                count++;
            }
        }

        return count;
    }
}
