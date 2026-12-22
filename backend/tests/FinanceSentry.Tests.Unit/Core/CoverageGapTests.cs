namespace FinanceSentry.Tests.Unit.Core;

using FinanceSentry.Core.Interfaces;
using Xunit;

/// <summary>The shared coverage-gap rule: a month counts only when hole days inside it total 7 or more (LIS-208: August 2026).</summary>
public class CoverageGapTests
{
    private static readonly DateOnly AugStart = new(2026, 8, 1);
    private static readonly DateOnly AugEnd = new(2026, 8, 31);

    [Fact]
    public void OpenHoleStartingOnTheLastDay_IsNotAGap()
    {
        var holes = new[] { new CoverageHoleSpan(Guid.NewGuid(), new DateOnly(2026, 8, 31), null) };

        Assert.False(CoverageGap.IsGap(holes, AugStart, AugEnd));
    }

    [Fact]
    public void SixHoleDaysAreNotAGap_SevenAre()
    {
        var six = new[] { new CoverageHoleSpan(Guid.NewGuid(), new DateOnly(2026, 8, 26), null) };
        var seven = new[] { new CoverageHoleSpan(Guid.NewGuid(), new DateOnly(2026, 8, 25), null) };

        Assert.False(CoverageGap.IsGap(six, AugStart, AugEnd));
        Assert.True(CoverageGap.IsGap(seven, AugStart, AugEnd));
    }

    [Fact]
    public void HolesOnTwoAccountsCoveringTheSameDays_CountOnce()
    {
        var holes = new[]
        {
            new CoverageHoleSpan(Guid.NewGuid(), new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 4)),
            new CoverageHoleSpan(Guid.NewGuid(), new DateOnly(2026, 8, 2), new DateOnly(2026, 8, 6)),
        };

        Assert.False(CoverageGap.IsGap(holes, AugStart, AugEnd));
    }

    [Fact]
    public void SeveralShortHoles_AddUp()
    {
        var holes = new[]
        {
            new CoverageHoleSpan(Guid.NewGuid(), new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 4)),
            new CoverageHoleSpan(Guid.NewGuid(), new DateOnly(2026, 8, 10), new DateOnly(2026, 8, 12)),
        };

        Assert.True(CoverageGap.IsGap(holes, AugStart, AugEnd));
    }
}
