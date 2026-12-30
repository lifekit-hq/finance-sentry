namespace FinanceSentry.Tests.Unit.Architecture;

using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

/// <summary>
/// A scoped DbContext allows one operation at a time. Two reads fanned out with Task.WhenAll on the same context throw,
/// and the failure surfaces as a missing section or a stale source (the asset dossier, CommittedOutflowPolicy and
/// PortfolioScanDataReader each hit it; FIS-175 was the third). Repeated three times, so it is a check: every
/// Task.WhenAll in backend/src is listed below with why its operands cannot share a context. A new one fails
/// <see cref="Every_task_when_all_has_a_verdict"/> until it is read one after another or given a verdict here.
/// </summary>
public sealed partial class ParallelAwaitGuardTests
{
    private const string Http = "the operands are calls to an external HTTP API with no DbContext behind them, so they cannot share a context";

    // File (relative to backend/src) -> how many Task.WhenAll calls it holds, and why they are safe to run together.
    private static readonly Dictionary<string, (int Count, string Verdict)> Verdicts = new()
    {
        ["FinanceSentry.Modules.CryptoSync/Infrastructure/Binance/BinanceAdapter.cs"] = (2, Http),
        ["FinanceSentry.Modules.CryptoSync/Infrastructure/RevolutX/RevolutXAdapter.cs"] = (2, Http),
        ["FinanceSentry.Modules.Research/Application/Services/SecEdgarService.cs"] = (1, Http),
        ["FinanceSentry.Modules.Research/Application/Services/YahooEarningsCalendarService.cs"] = (1, Http),
        ["FinanceSentry.Modules.Research/Application/Services/YahooMarketDataService.cs"] = (1, Http),
    };

    [Fact]
    public void Every_task_when_all_has_a_verdict()
    {
        var found = BackendSource.Files(["."])
            .Select(f => (f.Relative, Count: CountWhenAllCalls(File.ReadAllText(f.Full))))
            .Where(f => f.Count > 0)
            .ToDictionary(f => f.Relative, f => f.Count);

        var unlisted = found.Where(f => !Verdicts.ContainsKey(f.Key) || Verdicts[f.Key].Count != f.Value)
            .Select(f => $"{f.Key}: {f.Value} found, {(Verdicts.TryGetValue(f.Key, out var v) ? v.Count : 0)} listed")
            .Concat(Verdicts.Keys.Where(k => !found.ContainsKey(k)).Select(k => $"{k}: listed but none found"));

        unlisted.Should().BeEmpty(
            "Task.WhenAll over a scoped DbContext throws on the second operation (FIS-175): " +
            "read the operands one after another, or list the file here with why they share no context");
    }

    [Theory]
    [InlineData("var both = Task.WhenAll(readBook(), readDrift());")]
    [InlineData("await Task.WhenAll<int>(reads);")]
    [InlineData("await WhenAll(first, second);")]
    public void A_when_all_call_is_counted(string source)
    {
        CountWhenAllCalls(source).Should().Be(1);
    }

    [Theory]
    [InlineData("// Sequential, not Task.WhenAll: both reads sit behind scoped DbContexts.\nvar book = await ReadBook();")]
    [InlineData("/* Task.WhenAll(readBook(), readDrift()) was the old shape */ var book = await ReadBook();")]
    [InlineData("await Task.WhenAny(first, second);")]
    [InlineData("var label = \"Task.WhenAll\"; await ReadBook();")]
    [InlineData("await MyWhenAll(first, second);")]
    public void A_sequential_read_or_a_mention_is_not_counted(string source)
    {
        CountWhenAllCalls(source).Should().Be(0);
    }

    /// <summary>Counts the Task.WhenAll calls in a source file, ignoring comments.</summary>
    internal static int CountWhenAllCalls(string source)
    {
        var code = LineComment().Replace(BlockComment().Replace(source, string.Empty), string.Empty);
        return WhenAllCall().Matches(code).Count;
    }

    [GeneratedRegex(@"/\*[\s\S]*?\*/")]
    private static partial Regex BlockComment();

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex LineComment();

    [GeneratedRegex(@"\bWhenAll\s*[(<]")]
    private static partial Regex WhenAllCall();
}
