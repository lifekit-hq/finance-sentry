namespace FinanceSentry.Modules.Research.Application.Services;

using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Recommendations;
using FinanceSentry.Modules.Research.Domain.Repositories;

/// <summary>
/// Expires one pending proposal and journals it, so no proposal leaves the queue unrecorded. Returns false, journalling
/// nothing, when the proposal left Pending after the caller read it.
/// </summary>
public static class RecommendationExpiry
{
    public static async Task<bool> ExpireAsync(
        IRecommendationRepository repo, IThesisEventRecorder recorder, Recommendation recommendation, CancellationToken ct)
    {
        if (!await repo.TryExpireUnscopedAsync(recommendation.UserId, recommendation.Id, ct))
        {
            return false;
        }

        recommendation.Status = RecommendationStatus.Expired;
        recommendation.Execution = RecommendationExecution.NotApplicable;
        await recorder.RecordAsync(
            recommendation.UserId, ThesisSubjectType.Recommendation, recommendation.Id, recommendation.Ticker,
            ThesisEventType.Expired, "Expired undecided", ct);
        return true;
    }
}
