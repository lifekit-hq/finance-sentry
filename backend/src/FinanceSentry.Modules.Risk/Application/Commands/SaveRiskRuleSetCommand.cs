namespace FinanceSentry.Modules.Risk.Application.Commands;

using FinanceSentry.Core.Cqrs;
using FinanceSentry.Modules.Risk.Application.Queries;
using FinanceSentry.Modules.Risk.Domain;
using FinanceSentry.Modules.Risk.Domain.Repositories;

/// <summary>
/// Saves a new rule set version. A null rule is not passed, so it keeps its value from the current
/// version; <paramref name="Clear"/> names the rules the owner drops (see <see cref="RiskRuleNames"/>).
/// </summary>
public record SaveRiskRuleSetCommand(
    Guid UserId,
    decimal? MaxPositionWeightPct,
    decimal? MaxSleeveWeightPct,
    decimal? MinCashBufferPct,
    decimal? MaxLossPerThesisPct,
    decimal? MaxNewPositionPct,
    int? TurnoverBudgetPerQuarter,
    IReadOnlyCollection<string>? Clear = null) : ICommand<RiskRuleSetDto>;

/// <summary>The rule names a save takes in its clear list: the save tool's and request's own field names.</summary>
public static class RiskRuleNames
{
    public const string MaxPositionWeightPct = "maxPositionWeightPct";
    public const string MaxSleeveWeightPct = "maxSleeveWeightPct";
    public const string MinCashBufferPct = "minCashBufferPct";
    public const string MaxLossPerThesisPct = "maxLossPerThesisPct";
    public const string MaxNewPositionPct = "maxNewPositionPct";
    public const string TurnoverBudgetPerQuarter = "turnoverBudgetPerQuarter";

    public static readonly IReadOnlyList<string> All =
    [
        MaxPositionWeightPct,
        MaxSleeveWeightPct,
        MinCashBufferPct,
        MaxLossPerThesisPct,
        MaxNewPositionPct,
        TurnoverBudgetPerQuarter,
    ];
}

public sealed class RiskRuleSetValidationException(string message) : Exception(message);

/// <summary>
/// Appends a version that changes only what the save names: every omitted rule is carried from the current
/// version, and dropping one takes an explicit clear. A version written from the passed fields alone would let
/// a save of one new limit stop the position cap and cash floor being checked, with nothing looking broken.
/// </summary>
public sealed class SaveRiskRuleSetCommandHandler(IRiskRuleSetRepository repo)
    : ICommandHandler<SaveRiskRuleSetCommand, RiskRuleSetDto>
{
    public async Task<RiskRuleSetDto> Handle(SaveRiskRuleSetCommand command, CancellationToken ct)
    {
        Validate(command);
        var cleared = ClearedRules(command);
        var current = await repo.GetCurrentAsync(command.UserId, ct);

        var entity = new RiskRuleSet
        {
            UserId = command.UserId,
            MaxPositionWeightPct = Resolve(
                command.MaxPositionWeightPct, current?.MaxPositionWeightPct, cleared, RiskRuleNames.MaxPositionWeightPct),
            MaxSleeveWeightPct = Resolve(
                command.MaxSleeveWeightPct, current?.MaxSleeveWeightPct, cleared, RiskRuleNames.MaxSleeveWeightPct),
            MinCashBufferPct = Resolve(
                command.MinCashBufferPct, current?.MinCashBufferPct, cleared, RiskRuleNames.MinCashBufferPct),
            MaxLossPerThesisPct = Resolve(
                command.MaxLossPerThesisPct, current?.MaxLossPerThesisPct, cleared, RiskRuleNames.MaxLossPerThesisPct),
            MaxNewPositionPct = Resolve(
                command.MaxNewPositionPct, current?.MaxNewPositionPct, cleared, RiskRuleNames.MaxNewPositionPct),
            TurnoverBudgetPerQuarter = Resolve(
                command.TurnoverBudgetPerQuarter, current?.TurnoverBudgetPerQuarter, cleared, RiskRuleNames.TurnoverBudgetPerQuarter),
        };

        var saved = await repo.SaveNewVersionAsync(entity, ct);
        return RiskRuleSetDto.FromEntity(saved);
    }

    private static T? Resolve<T>(T? passed, T? current, IReadOnlySet<string> cleared, string name)
        where T : struct
        => cleared.Contains(name) ? null : passed ?? current;

    private static HashSet<string> ClearedRules(SaveRiskRuleSetCommand command)
    {
        var cleared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in command.Clear ?? [])
        {
            var rule = RiskRuleNames.All.FirstOrDefault(
                    known => string.Equals(known, name?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new RiskRuleSetValidationException(
                    $"clear names a rule that does not exist. Rules that can be cleared: {string.Join(", ", RiskRuleNames.All)}.");
            cleared.Add(rule);
        }

        (string Name, bool Passed)[] fields =
        [
            (RiskRuleNames.MaxPositionWeightPct, command.MaxPositionWeightPct is not null),
            (RiskRuleNames.MaxSleeveWeightPct, command.MaxSleeveWeightPct is not null),
            (RiskRuleNames.MinCashBufferPct, command.MinCashBufferPct is not null),
            (RiskRuleNames.MaxLossPerThesisPct, command.MaxLossPerThesisPct is not null),
            (RiskRuleNames.MaxNewPositionPct, command.MaxNewPositionPct is not null),
            (RiskRuleNames.TurnoverBudgetPerQuarter, command.TurnoverBudgetPerQuarter is not null),
        ];
        var setAndCleared = fields.Where(f => f.Passed && cleared.Contains(f.Name)).Select(f => f.Name).ToList();
        if (setAndCleared.Count > 0)
        {
            throw new RiskRuleSetValidationException(
                $"{string.Join(", ", setAndCleared)}: a rule is either set or cleared in one save, not both.");
        }

        return cleared;
    }

    private static void Validate(SaveRiskRuleSetCommand command)
    {
        ValidateFractionalRange(command.MaxPositionWeightPct, nameof(command.MaxPositionWeightPct));
        ValidateFractionalRange(command.MaxSleeveWeightPct, nameof(command.MaxSleeveWeightPct));
        ValidateFractionalRange(command.MinCashBufferPct, nameof(command.MinCashBufferPct));
        ValidateFractionalRange(command.MaxLossPerThesisPct, nameof(command.MaxLossPerThesisPct));
        ValidateFractionalRange(command.MaxNewPositionPct, nameof(command.MaxNewPositionPct));

        if (command.TurnoverBudgetPerQuarter is < 0)
        {
            throw new RiskRuleSetValidationException(
                $"{nameof(command.TurnoverBudgetPerQuarter)} must be non-negative if set.");
        }
    }

    private static void ValidateFractionalRange(decimal? value, string fieldName)
    {
        if (value is null)
        {
            return;
        }

        if (value is <= 0 or > 1)
        {
            throw new RiskRuleSetValidationException($"{fieldName} must be in (0, 1] if set.");
        }
    }
}
