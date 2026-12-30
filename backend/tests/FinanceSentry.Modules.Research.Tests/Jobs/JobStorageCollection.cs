namespace FinanceSentry.Modules.Research.Tests.Jobs;

using Xunit;

/// <summary>
/// Tests that set Hangfire's process-wide <c>JobStorage.Current</c>, which <c>HangfireJobFailureStreakStore</c> reads.
/// They run one at a time so one test's storage never holds another test's streaks.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class JobStorageCollection
{
    public const string Name = "Hangfire JobStorage.Current";
}
