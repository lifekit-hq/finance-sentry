namespace FinanceSentry.Modules.Research.Tests.Valuation;

using Xunit;

/// <summary>
/// The tests that read or swap <c>CurrencyConverter</c>'s process-wide rate table. The table is static, so a
/// test that installs live rates would change the FX flag another test reads: these run alone, one at a time.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RateTableCollection
{
    public const string Name = "Process-wide rate table";
}
