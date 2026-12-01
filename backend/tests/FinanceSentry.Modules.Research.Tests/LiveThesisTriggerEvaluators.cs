namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Tests.Companion;

/// <summary>
/// <see cref="LiveThesisTriggerEvaluator"/> doubles for tests about something else — the save path's write
/// behaviour, its audit trail — that still have to construct the save handler. The save-time breach guard
/// (#1571) only refuses a trigger that BREACHES, so an evaluator over empty providers leaves it inert:
/// every verdict is non-evaluable. For the guard's own behaviour see <c>SaveThesisBreachGuardTests</c>.
/// </summary>
internal static class LiveThesisTriggerEvaluators
{
    internal static LiveThesisTriggerEvaluator OverNoData()
        => new(new FakeFundamentalsService(), new FakeMarketDataService());

    internal static LiveThesisTriggerEvaluator Over(
        IReadOnlyList<FundamentalFact> facts, IReadOnlyList<DailyClose>? closes = null)
        => new(new FakeFundamentalsService(facts), new FakeMarketDataService(closes));
}
