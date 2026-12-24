namespace FinanceSentry.Modules.Research.Tests;

using FinanceSentry.Core.Interfaces;

/// <summary>
/// <see cref="ICoinSymbolReader"/> over a fixed list: the coins the owner's crypto venues would have recorded. The
/// CryptoSync reader itself, over holdings, fills and transfers, is proven in <c>CoinSymbolReaderPostgresTests</c>.
/// </summary>
internal sealed class FixedCoinSymbolReader(params string[] coins) : ICoinSymbolReader
{
    /// <summary>An owner with no crypto venue: every subject reads its own ticker.</summary>
    public static readonly FixedCoinSymbolReader None = new();

    public Task<IReadOnlySet<string>> ReadAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlySet<string>>(coins.ToHashSet(StringComparer.OrdinalIgnoreCase));
}
