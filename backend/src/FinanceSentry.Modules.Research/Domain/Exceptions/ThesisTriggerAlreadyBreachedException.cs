namespace FinanceSentry.Modules.Research.Domain.Exceptions;

using FinanceSentry.Core.Exceptions;

/// <summary>
/// A trigger that already breaches on current data at the moment it is saved (#1571): the monitor's very
/// next run would mark the thesis broken on a condition the owner never watched it cross, so the save is
/// refused and the owner picks a threshold the thesis is not already past (or records the break
/// deliberately). Sits beside the structural save-time guards
/// (<see cref="InvalidThesisTriggerException"/>, <see cref="ContradictoryThesisTriggerException"/>).
/// </summary>
public class ThesisTriggerAlreadyBreachedException(string metric, string observed)
    : ApiException(
        422,
        "THESIS_TRIGGER_ALREADY_BREACHED",
        $"Invalidation trigger for metric '{metric}' is already breached on current data ({observed}): "
        + "saving it would break the thesis on the next monitor run.");
