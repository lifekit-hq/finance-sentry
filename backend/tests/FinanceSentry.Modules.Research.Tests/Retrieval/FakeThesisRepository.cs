namespace FinanceSentry.Modules.Research.Tests.Retrieval;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;

internal sealed class FakeThesisRepository : IThesisRepository
{
    public List<InvestmentThesis> Theses { get; } = [];

    public Task<IReadOnlyList<InvestmentThesis>> ListAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<InvestmentThesis>>(Theses.Where(t => t.UserId == userId).ToList());

    public Task<IReadOnlyList<InvestmentThesis>> ListUnscopedAsync(Guid userId, CancellationToken ct = default)
        => ListAsync(userId, ct);

    public Task<IReadOnlyList<Guid>> GetUserIdsWithThesesUnscopedAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Guid>>(Theses.Select(t => t.UserId).Distinct().ToList());

    public Task<InvestmentThesis?> FindAsync(Guid userId, Guid id, CancellationToken ct = default)
        => Task.FromResult(Theses.FirstOrDefault(t => t.UserId == userId && t.Id == id));

    public Task<IReadOnlyList<InvestmentThesis>> FindByTickerAsync(
        Guid userId, string ticker, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<InvestmentThesis>>(Theses
            .Where(t => t.UserId == userId && t.Ticker.Equals(ticker, StringComparison.OrdinalIgnoreCase))
            .ToList());

    public Task UpsertAsync(InvestmentThesis thesis, CancellationToken ct = default)
    {
        Theses.RemoveAll(t => t.Id == thesis.Id);
        Theses.Add(thesis);
        return Task.CompletedTask;
    }

    public Task SaveMonitorSnapshotAsync(
        Guid userId, Guid thesisId, FinanceSentry.Modules.Research.Domain.ThesisMonitor.ThesisMonitorSnapshot snapshot,
        CancellationToken ct = default)
        => Task.CompletedTask;

    public Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken ct = default)
        => Task.FromResult(Theses.RemoveAll(t => t.UserId == userId && t.Id == id) > 0);
}
