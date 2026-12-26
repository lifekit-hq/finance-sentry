namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;

/// <summary>
/// Every policy statement version in a list, demoting the prior current one on each add as the real repository
/// does. The real one demotes with ExecuteUpdate, which the EF InMemory provider cannot run.
/// </summary>
internal sealed class InMemoryIpsRepository : IIpsRepository
{
    public List<InvestmentPolicyStatement> Versions { get; } = [];

    public void Seed(InvestmentPolicyStatement ips) => Versions.Add(ips);

    public Task<InvestmentPolicyStatement?> GetCurrentAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult(Versions.FirstOrDefault(v => v.UserId == userId && v.IsCurrent));

    public Task<IReadOnlyList<InvestmentPolicyStatement>> ListVersionsAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<InvestmentPolicyStatement>>(
            Versions.Where(v => v.UserId == userId).OrderByDescending(v => v.Version).ToList());

    public Task<int> GetMaxVersionAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult(Versions.Where(v => v.UserId == userId).Select(v => v.Version).DefaultIfEmpty(0).Max());

    public Task AddVersionAsync(InvestmentPolicyStatement ips, CancellationToken ct = default)
    {
        foreach (var v in Versions.Where(v => v.UserId == ips.UserId))
            v.IsCurrent = false;
        Versions.Add(ips);
        return Task.CompletedTask;
    }

    public Task<InvestmentPolicyStatement?> GetCurrentUnscopedAsync(Guid userId, CancellationToken ct = default)
        => GetCurrentAsync(userId, ct);

    public Task<IReadOnlyList<InvestmentPolicyStatement>> ListVersionsUnscopedAsync(Guid userId, CancellationToken ct = default)
        => ListVersionsAsync(userId, ct);

    public Task<IReadOnlyList<Guid>> GetUserIdsWithCurrentIpsUnscopedAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Guid>>(Versions.Where(v => v.IsCurrent).Select(v => v.UserId).Distinct().ToList());
}
