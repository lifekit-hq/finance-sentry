namespace FinanceSentry.Modules.Research.Application.Queries;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;

public record GetResearchContextQuery(Guid UserId, Guid? ThesisId, string? Ticker) : IQuery<ResearchContextPacketDto>;

public class GetResearchContextQueryHandler(IThesisRepository theses)
    : IQueryHandler<GetResearchContextQuery, ResearchContextPacketDto>
{
    private const int ThesisSummaryLength = 500;

    public async Task<ResearchContextPacketDto> Handle(GetResearchContextQuery query, CancellationToken ct)
    {
        var subjectType = query.ThesisId is not null ? "Thesis" : "Ticker";
        var thesis = await ResolveThesisAsync(query, ct);
        var ticker = thesis?.Ticker ?? query.Ticker?.ToUpperInvariant();

        return new ResearchContextPacketDto(
            subjectType,
            query.ThesisId ?? thesis?.Id,
            ticker,
            thesis is null
                ? null
                : new ResearchContextThesisDto(
                    thesis.Id,
                    thesis.Ticker,
                    Truncate(thesis.ThesisText, ThesisSummaryLength),
                    thesis.BrokenAt is not null,
                    thesis.UpdatedAt,
                    thesis.NarrativeFalsifiers.ToList()),
            DateTimeOffset.UtcNow);
    }

    private async Task<InvestmentThesis?> ResolveThesisAsync(GetResearchContextQuery query, CancellationToken ct)
    {
        if (query.ThesisId is not null)
        {
            return await theses.FindAsync(query.UserId, query.ThesisId.Value, ct);
        }

        if (string.IsNullOrWhiteSpace(query.Ticker))
        {
            return null;
        }

        var all = await theses.ListAsync(query.UserId, ct);
        return all
            .Where(t => t.Ticker.Equals(query.Ticker, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(t => t.UpdatedAt)
            .FirstOrDefault();
    }

    private static string Truncate(string text, int length)
        => text.Length <= length ? text : $"{text[..length].TrimEnd()}…";
}
