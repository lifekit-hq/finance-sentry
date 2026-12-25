namespace FinanceSentry.Modules.Research.Tests.Valuation;

using FinanceSentry.Modules.Research.Application.Services;
using FluentAssertions;
using Xunit;

/// <summary>
/// Which revenue CAGR windows span an acquisition, the test behind flag <c>GROWTH_INCLUDES_ACQUISITIONS</c>: the DCF
/// starts year-1 growth at that CAGR, so revenue a filer bought reads as growth (December 2026: Harbour Energy's 23.2%
/// spans its purchase of Wintershall Dea's fields, and no flag named it). Yahoo fundamentals timeseries read on
/// Dec 25, 2026, in millions of dollars: revenue, ordinary shares outstanding, cash paid for businesses (negative
/// when paid), goodwill, total assets and cash raised by issuing shares, the only lines the test reads.
/// </summary>
public sealed class AcquiredGrowthTests
{
    private static readonly ValuationOptions Settings = new();

    private static DcfAnnualPeriod Year(
        int year, decimal revenue, decimal shares, decimal? purchases, decimal? goodwill, decimal assets, decimal? issuance)
        => new(
            new DateOnly(year, 12, 31), revenue, null, null, null, null, null, null, null, null,
            SharesOutstanding: shares, BusinessPurchases: purchases, Goodwill: goodwill, TotalAssets: assets,
            ShareIssuance: issuance);

    [Fact]
    public void Shares_handed_to_a_seller_mark_the_window()
    {
        List<DcfAnnualPeriod> newmont =
        [
            Year(2025, 22_669m, 1_089m, -59m, 2_658m, 57_121m, null),
            Year(2024, 18_682m, 1_126.980806m, -96m, 2_658m, 56_349m, null),
            Year(2023, 11_812m, 1_152.49182m, -108m, 3_001m, 55_506m, null),
            Year(2022, 11_915m, 793m, -209m, 1_971m, 38_482m, null),
        ];

        AcquiredGrowth.InWindow(newmont, Settings).Should().BeTrue(
            "Newmont paid for Newcrest in shares in 2023: shares +45.3% and total assets +44.2%, no cash raised from share issues");
    }

    [Fact]
    public void Shares_sold_for_cash_do_not_mark_the_window()
    {
        List<DcfAnnualPeriod> teraWulf =
        [
            Year(2024, 140.051m, 385.654278m, 0m, 0m, 787.511m, 188.715m),
            Year(2023, 69.229m, 276.733329m, -2.845m, null, 378.106m, 135.917m),
        ];

        AcquiredGrowth.InWindow(teraWulf, Settings).Should().BeFalse(
            "TeraWulf's shares rose 39.4% and its total assets 108.3% in 2024, but it raised 188.7 of the 409.4 rise by selling shares");
    }

    [Fact]
    public void Cash_paid_for_a_business_that_booked_goodwill_marks_the_window()
    {
        List<DcfAnnualPeriod> honeywell =
        [
            Year(2025, 37_442m, 317.65m, -2_211m, 21_079m, 73_681m, 237m),
            Year(2024, 34_717m, 324.9m, -8_880m, 21_019m, 75_196m, 537m),
            Year(2023, 33_009m, 325.9m, -718m, 18_049m, 61_525m, 196m),
            Year(2022, 35_466m, 333.8m, -178m, 17_497m, 62_275m, 320m),
        ];

        AcquiredGrowth.InWindow(honeywell, Settings).Should().BeTrue(
            "Honeywell paid 8,880 for businesses in 2024, 26.9% of its 2023 revenue, and its goodwill rose 2,970, a third of it");
    }

    [Fact]
    public void Cash_paid_for_drug_candidates_that_booked_no_goodwill_does_not_mark_the_window()
    {
        List<DcfAnnualPeriod> bristolMyers =
        [
            Year(2025, 47_203m, 2_035.753027m, -3_944m, 21_754m, 90_038m, null),
            Year(2024, 47_257m, 2_029m, -21_821m, 21_719m, 92_603m, null),
            Year(2023, 44_386m, 2_021m, -1_169m, 21_169m, 95_159m, null),
            Year(2022, 45_413m, 2_075m, -4_286m, 21_149m, 96_820m, null),
        ];

        AcquiredGrowth.InWindow(bristolMyers, Settings).Should().BeFalse(
            "Bristol-Myers Squibb paid 21,821 in 2024, 49.2% of its 2023 revenue, but its goodwill rose 550, 2.5% of it");
    }
}
