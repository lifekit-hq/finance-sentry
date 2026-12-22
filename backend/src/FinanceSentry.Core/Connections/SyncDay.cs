namespace FinanceSentry.Core.Connections;

/// <summary>
/// What one sync subject's attempts added up to on one UTC day: the input of <see cref="SyncStreakCalculator"/>.
/// One row per subject per day, however many attempts the day held.
/// </summary>
/// <param name="Day">The UTC date.</param>
/// <param name="Succeeded">A scheduled sync ended in a success that day.</param>
/// <param name="ConsentLapse">
/// The provider reported a warned consent lapse (<see cref="SyncStreakRules.ReconsentCodes"/>) that day.
/// </param>
/// <param name="OwnerActionCode">
/// The provider's code when the connection stood at <see cref="ConnectionHealthState.ActionRequired"/> for a reason other
/// than a re-consent that day (only the owner can fix it), or <see cref="SyncStreakRules.DataFixCode"/> when a person fixed
/// its data by hand; null when neither happened.
/// </param>
public sealed record SyncDay(DateOnly Day, bool Succeeded, bool ConsentLapse, string? OwnerActionCode);
