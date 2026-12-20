namespace FinanceSentry.Modules.Research.Tests.ThesisRevisions;

using FinanceSentry.Core.Auth;
using FinanceSentry.Modules.Research.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class ThesisEvidenceDb
{
    public static ResearchDbContext Create()
        => new(
            new DbContextOptionsBuilder<ResearchDbContext>()
                .UseInMemoryDatabase($"evidence-{Guid.NewGuid():N}")
                .Options,
            NoCurrentUser.Instance);
}
