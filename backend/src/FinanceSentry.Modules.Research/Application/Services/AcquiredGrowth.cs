namespace FinanceSentry.Modules.Research.Application.Services;

/// <summary>
/// Whether the revenue CAGR a DCF starts its growth at spans an acquisition (flag <c>GROWTH_INCLUDES_ACQUISITIONS</c>).
/// The provider reports no acquired revenue, so a year counts as an acquisition year from what paid for one: cash paid
/// for businesses that booked goodwill, or new shares that came with new assets but not with cash. Each year of the
/// window is compared with the year before it; an acquisition inside the window's oldest year is not seen.
/// </summary>
public static class AcquiredGrowth
{
    // A business combination books goodwill; an asset purchase books none. December 2026: Bristol-Myers Squibb paid
    // 21.8 billion dollars in 2024, mostly for drug candidates with no revenue, and its goodwill rose 0.5 billion.
    private const decimal MinGoodwillShareOfCash = 0.10m;

    // Shares sold for cash pay for the rise in assets with that cash; shares handed to a seller bring the seller's
    // assets with them.
    private const decimal MaxCashRaisedShareOfAssetRise = 0.10m;

    /// <summary>
    /// True when a year of <paramref name="window"/> (newest first, the periods the CAGR is measured over) bought
    /// businesses: cash paid for them of at least <see cref="ValuationOptions.AcquisitionCashShare"/> of the year
    /// before's revenue, with goodwill rising by at least a tenth of that cash; or a share count and total assets that
    /// both rose by at least <see cref="ValuationOptions.AcquisitionShareRise"/>, with cash raised from share issues
    /// under a tenth of the rise in assets.
    /// </summary>
    public static bool InWindow(IReadOnlyList<DcfAnnualPeriod> window, ValuationOptions settings)
    {
        for (var i = 0; i < window.Count - 1; i++)
        {
            if (BoughtForCash(window[i], window[i + 1], settings) || BoughtWithShares(window[i], window[i + 1], settings))
            {
                return true;
            }
        }

        return false;
    }

    private static bool BoughtForCash(DcfAnnualPeriod year, DcfAnnualPeriod before, ValuationOptions settings)
    {
        if (year.BusinessPurchases is not < 0m || before.Revenue is not > 0m
            || year.Goodwill is not { } goodwill || before.Goodwill is not { } goodwillBefore)
        {
            return false;
        }

        var paid = -year.BusinessPurchases.Value;
        return paid >= settings.AcquisitionCashShare * before.Revenue.Value
            && goodwill - goodwillBefore >= MinGoodwillShareOfCash * paid;
    }

    private static bool BoughtWithShares(DcfAnnualPeriod year, DcfAnnualPeriod before, ValuationOptions settings)
    {
        if (year.SharesOutstanding is not { } shares || before.SharesOutstanding is not > 0m
            || year.TotalAssets is not { } assets || before.TotalAssets is not > 0m)
        {
            return false;
        }

        var assetRise = assets - before.TotalAssets.Value;

        // The provider serves no share-issue line for a filer that raised no cash that way (December 2026: Newmont in
        // 2023, the year it paid for Newcrest in shares), so a missing line reads as none raised.
        var cashRaised = year.ShareIssuance ?? 0m;
        return shares / before.SharesOutstanding.Value - 1m >= settings.AcquisitionShareRise
            && assetRise >= settings.AcquisitionShareRise * before.TotalAssets.Value
            && cashRaised < MaxCashRaisedShareOfAssetRise * assetRise;
    }
}
