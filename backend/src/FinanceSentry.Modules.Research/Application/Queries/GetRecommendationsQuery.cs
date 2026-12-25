namespace FinanceSentry.Modules.Research.Application.Queries;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain.Repositories;

/// <summary>The Decisions queue (#1069): pending proposals oldest first, and those closed in the last 30 days.</summary>
public sealed record GetRecommendationsQuery(Guid UserId) : IQuery<RecommendationsResult>;

public sealed class GetRecommendationsQueryHandler(
    IRecommendationRepository repo,
    ICoinSymbolReader coinSymbols,
    IBookFiguresService bookFigures)
    : IQueryHandler<GetRecommendationsQuery, RecommendationsResult>
{
    public const int DecidedWindowDays = 30;

    public async Task<RecommendationsResult> Handle(GetRecommendationsQuery query, CancellationToken ct)
    {
        var pending = await repo.ListPendingAsync(query.UserId, ct);
        var decided = await repo.ListClosedSinceAsync(query.UserId, DateTimeOffset.UtcNow.AddDays(-DecidedWindowDays), ct);
        var symbols = await SubjectQuoteSymbols.ReadAsync(coinSymbols, bookFigures, query.UserId, ct);
        return new RecommendationsResult(
            pending.Select(r => RecommendationDto.From(r, symbols)).ToList(),
            decided.Select(r => RecommendationDto.From(r, symbols)).ToList());
    }
}
