namespace FinanceSentry.Modules.Research.Application.Commands;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Research.API.Responses;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;

/// <summary>
/// Saves a new policy statement version. A null value is not passed, so it keeps its value from the current
/// version (a list passed replaces the whole list); <paramref name="Clear"/> names the values the owner drops
/// (see <see cref="IpsFieldNames.Clearable"/>).
/// </summary>
public record SaveIpsCommand(
    Guid UserId,
    IReadOnlyList<InvestmentGoal>? Goals,
    int? PrimaryHorizonYears,
    decimal? EmergencyCushionUsd,
    int? RiskTolerance,
    int? RiskCapacity,
    decimal? MaxDrawdownTolerancePct,
    IReadOnlyList<AllocationTarget>? AllocationTargets,
    RebalancingRule? RebalancingRule,
    ContributionPlan? ContributionPlan,
    string? SellDiscipline,
    int? CoolingOffDays,
    IReadOnlyList<string>? Exclusions,
    string? ReviewCadence,
    bool RiskRemeasured = false,
    IReadOnlyCollection<string>? Clear = null) : ICommand<IpsDto>;

/// <summary>The value names a save takes, as the save tool names its parameters.</summary>
public static class IpsFieldNames
{
    public const string Goals = "goals";
    public const string PrimaryHorizonYears = "primaryHorizonYears";
    public const string RiskTolerance = "riskTolerance";
    public const string AllocationTargets = "allocationTargets";
    public const string Exclusions = "exclusions";
    public const string EmergencyCushionUsd = "emergencyCushionUsd";
    public const string RebalancingRule = "rebalancingRule";
    public const string ContributionPlan = "contributionPlan";
    public const string SellDiscipline = "sellDiscipline";
    public const string CoolingOffDays = "coolingOffDays";
    public const string ReviewCadence = "reviewCadence";

    /// <summary>What the first statement must pass: there is no earlier version to keep them from.</summary>
    public static readonly IReadOnlyList<string> RequiredOnFirstStatement =
        [Goals, PrimaryHorizonYears, RiskTolerance, AllocationTargets, Exclusions];

    /// <summary>
    /// What a clear may name: a value with no default becomes unset, one with a default goes back to it. Risk
    /// capacity and drawdown tolerance are left out: they change only by a re-measurement, so an amendment for
    /// another reason cannot drop the enforced drawdown threshold.
    /// </summary>
    public static readonly IReadOnlyList<string> Clearable =
        [EmergencyCushionUsd, ContributionPlan, SellDiscipline, RebalancingRule, CoolingOffDays, ReviewCadence];
}

/// <summary>
/// Appends a version that changes only what the save names: every omitted value is carried from the current
/// version, and dropping one takes an explicit clear. A version written from the passed fields alone would let a
/// save of one value reset the sell discipline, the rebalancing rule and the review cadence to defaults.
/// </summary>
public class SaveIpsCommandHandler(IIpsRepository repo, TimeProvider timeProvider) : ICommandHandler<SaveIpsCommand, IpsDto>
{
    public async Task<IpsDto> Handle(SaveIpsCommand cmd, CancellationToken ct)
    {
        var cleared = ClearedFields(cmd);
        var previous = await repo.GetCurrentAsync(cmd.UserId, ct);
        if (previous is null)
            RequireFirstStatementFields(cmd);

        // A first statement takes the entity's own defaults for what it omits; a clear goes back to them.
        var defaults = new InvestmentPolicyStatement();
        var basis = previous ?? defaults;
        var nextVersion = await repo.GetMaxVersionAsync(cmd.UserId, ct) + 1;
        var riskTolerance = cmd.RiskTolerance ?? basis.RiskTolerance;
        var riskCapacity = cmd.RiskCapacity ?? basis.RiskCapacity;
        var maxDrawdownTolerancePct = cmd.MaxDrawdownTolerancePct ?? basis.MaxDrawdownTolerancePct;

        var ips = new InvestmentPolicyStatement
        {
            UserId = cmd.UserId,
            Version = nextVersion,
            IsCurrent = true,
            Goals = [.. cmd.Goals ?? basis.Goals],
            PrimaryHorizonYears = cmd.PrimaryHorizonYears ?? basis.PrimaryHorizonYears,
            EmergencyCushionUsd = cleared.Contains(IpsFieldNames.EmergencyCushionUsd)
                ? defaults.EmergencyCushionUsd
                : cmd.EmergencyCushionUsd ?? basis.EmergencyCushionUsd,
            RiskTolerance = riskTolerance,
            RiskCapacity = riskCapacity,
            MaxDrawdownTolerancePct = maxDrawdownTolerancePct,
            RiskMeasuredAt = RiskMeasuredAtFor(cmd, previous, riskTolerance, riskCapacity, maxDrawdownTolerancePct),
            AllocationTargets = [.. cmd.AllocationTargets ?? basis.AllocationTargets],
            RebalancingRule = cleared.Contains(IpsFieldNames.RebalancingRule)
                ? defaults.RebalancingRule
                : cmd.RebalancingRule ?? basis.RebalancingRule,
            ContributionPlan = cleared.Contains(IpsFieldNames.ContributionPlan)
                ? defaults.ContributionPlan
                : cmd.ContributionPlan ?? basis.ContributionPlan,
            SellDiscipline = cleared.Contains(IpsFieldNames.SellDiscipline)
                ? defaults.SellDiscipline
                : Passed(cmd.SellDiscipline) ?? basis.SellDiscipline,
            CoolingOffDays = cleared.Contains(IpsFieldNames.CoolingOffDays)
                ? defaults.CoolingOffDays
                : cmd.CoolingOffDays ?? basis.CoolingOffDays,
            Exclusions = [.. cmd.Exclusions ?? basis.Exclusions],
            ReviewCadence = cleared.Contains(IpsFieldNames.ReviewCadence)
                ? defaults.ReviewCadence
                : Passed(cmd.ReviewCadence) ?? basis.ReviewCadence,
        };

        await repo.AddVersionAsync(ips, ct);

        return new IpsDto(
            ips.Id, ips.Version, ips.IsCurrent, ips.Goals, ips.PrimaryHorizonYears,
            ips.EmergencyCushionUsd, ips.RiskTolerance, ips.RiskCapacity, ips.MaxDrawdownTolerancePct, ips.RiskMeasuredAt,
            ips.AllocationTargets, ips.RebalancingRule, ips.ContributionPlan, ips.SellDiscipline,
            ips.CoolingOffDays, ips.Exclusions, ips.ReviewCadence,
            ips.LastReviewedAt, ips.CreatedAt, ips.UpdatedAt);
    }

    /// <summary>A blank text counts as not passed, so it never erases the recorded text.</summary>
    private static string? Passed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static HashSet<string> ClearedFields(SaveIpsCommand cmd)
    {
        var cleared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in cmd.Clear ?? [])
        {
            var field = IpsFieldNames.Clearable.FirstOrDefault(
                    known => string.Equals(known, name?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new IpsValidationException(
                    $"clear names a value that cannot be cleared. Values that can be cleared: {string.Join(", ", IpsFieldNames.Clearable)}. "
                    + $"Pass an empty list to empty {IpsFieldNames.Goals}, {IpsFieldNames.AllocationTargets} or {IpsFieldNames.Exclusions}. "
                    + "Risk capacity and drawdown tolerance are never cleared: re-measure them with record_risk_remeasurement.");
            cleared.Add(field);
        }

        (string Name, bool Passed)[] fields =
        [
            (IpsFieldNames.EmergencyCushionUsd, cmd.EmergencyCushionUsd is not null),
            (IpsFieldNames.ContributionPlan, cmd.ContributionPlan is not null),
            (IpsFieldNames.SellDiscipline, Passed(cmd.SellDiscipline) is not null),
            (IpsFieldNames.RebalancingRule, cmd.RebalancingRule is not null),
            (IpsFieldNames.CoolingOffDays, cmd.CoolingOffDays is not null),
            (IpsFieldNames.ReviewCadence, Passed(cmd.ReviewCadence) is not null),
        ];
        var setAndCleared = fields.Where(f => f.Passed && cleared.Contains(f.Name)).Select(f => f.Name).ToList();
        if (setAndCleared.Count > 0)
        {
            throw new IpsValidationException(
                $"{string.Join(", ", setAndCleared)}: a value is either passed or cleared in one save, not both.");
        }

        return cleared;
    }

    private static void RequireFirstStatementFields(SaveIpsCommand cmd)
    {
        (string Name, bool Passed)[] required =
        [
            (IpsFieldNames.Goals, cmd.Goals is not null),
            (IpsFieldNames.PrimaryHorizonYears, cmd.PrimaryHorizonYears is not null),
            (IpsFieldNames.RiskTolerance, cmd.RiskTolerance is not null),
            (IpsFieldNames.AllocationTargets, cmd.AllocationTargets is not null),
            (IpsFieldNames.Exclusions, cmd.Exclusions is not null),
        ];
        var missing = required.Where(f => !f.Passed).Select(f => f.Name).ToList();
        if (missing.Count > 0)
        {
            throw new IpsValidationException(
                $"There is no policy statement on file yet, so the first one needs {string.Join(", ", IpsFieldNames.RequiredOnFirstStatement)}; "
                + $"missing: {string.Join(", ", missing)}.");
        }
    }

    /// <summary>
    /// A save that omits capacity or drawdown tolerance keeps the recorded values (an amendment for
    /// another reason must not silently drop an enforced threshold). It stamps a fresh measurement
    /// when it is the first statement, says so explicitly, or changed tolerance, capacity or drawdown
    /// tolerance; otherwise the prior measurement carries forward untouched, so a version written for
    /// another reason never passes for a re-measurement.
    /// </summary>
    private DateTimeOffset? RiskMeasuredAtFor(
        SaveIpsCommand cmd, InvestmentPolicyStatement? previous, int riskTolerance, int? riskCapacity, decimal? maxDrawdownTolerancePct)
    {
        var riskChanged = previous is null
            || previous.RiskTolerance != riskTolerance
            || previous.RiskCapacity != riskCapacity
            || previous.MaxDrawdownTolerancePct != maxDrawdownTolerancePct;

        return cmd.RiskRemeasured || riskChanged ? timeProvider.GetUtcNow() : previous?.RiskMeasuredAt;
    }
}
