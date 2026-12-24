namespace FinanceSentry.Modules.Research.Infrastructure.Sources;

/// <summary>
/// The Yahoo fundamentals-timeseries series that carry a company's revenue, most preferred first, for every Yahoo
/// timeseries reader. Yahoo stopped serving TotalRevenue for every symbol in December 2026 while OperatingRevenue
/// kept its history; a reader that named only TotalRevenue lost revenue entirely. OperatingRevenue equals
/// TotalRevenue for most filers, but a filer that books excise taxes as revenue reports it gross of them, so a
/// reader must not compare one series' periods against the other's.
/// </summary>
public static class YahooRevenueSeries
{
    public static readonly IReadOnlyList<string> Ranked = ["TotalRevenue", "OperatingRevenue"];
}
