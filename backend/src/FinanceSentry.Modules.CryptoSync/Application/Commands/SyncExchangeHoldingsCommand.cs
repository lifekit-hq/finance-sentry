using FinanceSentry.Core.Cqrs;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.CryptoSync.Application.Services;
using FinanceSentry.Modules.CryptoSync.Domain;
using FinanceSentry.Modules.CryptoSync.Domain.Exceptions;
using FinanceSentry.Modules.CryptoSync.Domain.Interfaces;
using FinanceSentry.Modules.CryptoSync.Domain.Repositories;
using Microsoft.Extensions.Logging;

namespace FinanceSentry.Modules.CryptoSync.Application.Commands;

public sealed record SyncExchangeHoldingsCommand(Guid UserId, string Provider) : ICommand<SyncExchangeHoldingsResult>;

public sealed record SyncExchangeHoldingsResult(int HoldingsCount, DateTime SyncedAt);

/// <summary>
/// Syncs one venue's holdings for one user. Everything it reads, writes, reconciles or deletes is
/// scoped to <see cref="SyncExchangeHoldingsCommand.Provider"/>, so two venues holding the same
/// asset never overwrite each other (#472).
/// </summary>
public sealed class SyncExchangeHoldingsCommandHandler(
    IExchangeCredentialRepository credentialRepository,
    ICryptoHoldingRepository holdingRepository,
    ICryptoTradeRepository tradeRepository,
    ICryptoFlowEventRepository flowRepository,
    CryptoExchangeAdapterRegistry adapters,
    ICredentialEncryptionService encryption,
    CostBasisCalculator costBasisCalculator,
    ForwardCostBasisLedger forwardLedger,
    TimeProvider timeProvider,
    ILogger<SyncExchangeHoldingsCommandHandler> logger)
    : ICommandHandler<SyncExchangeHoldingsCommand, SyncExchangeHoldingsResult>
{
    private const decimal QuantityTolerance = 0.01m;
    private const decimal MaximumTrustedCostToValueRatio = 20m;

    // The fiat history Binance serves is heavily weighted; the flows of the last hour can wait for the next walk.
    private static readonly TimeSpan MinFlowWalkInterval = TimeSpan.FromHours(1);

    public async Task<SyncExchangeHoldingsResult> Handle(SyncExchangeHoldingsCommand request, CancellationToken ct)
    {
        var adapter = adapters.Get(request.Provider);
        var credential = await credentialRepository.GetUnscopedAsync(request.UserId, request.Provider, ct);
        if (credential is not { IsActive: true })
        {
            throw new ExchangeAccountNotFoundException(request.Provider);
        }

        string apiKey;
        string apiSecret;

        try
        {
            apiKey = encryption.Decrypt(
                credential.EncryptedApiKey,
                credential.ApiKeyIv,
                credential.ApiKeyAuthTag,
                credential.KeyVersion);

            apiSecret = encryption.Decrypt(
                credential.EncryptedApiSecret,
                credential.ApiSecretIv,
                credential.ApiSecretAuthTag,
                credential.KeyVersion);
        }
        catch (Exception ex)
        {
            credential.MarkSyncFailed("Failed to decrypt credentials.");
            credentialRepository.Update(credential);
            await credentialRepository.SaveChangesAsync(ct);
            throw new ExchangeCredentialUnreadableException(request.Provider, ex);
        }

        try
        {
            // Taken before the balances are read: the fills the ledger applies are then the ones
            // that snapshot already reflects.
            var walk = new CryptoTradeWalk(credential.CreatedAt, timeProvider.GetUtcNow().UtcDateTime);
            var readAt = DateTime.UtcNow;
            var balances = await adapter.GetHoldingsAsync(apiKey, apiSecret, ct);

            var holdings = balances
                .Select(b => CryptoHolding.Create(
                    request.UserId,
                    request.Provider,
                    b.Asset,
                    b.FreeQuantity,
                    b.LockedQuantity,
                    b.UsdValue,
                    b.IsFiat))
                .ToList();

            // A disconnect that landed while the venue was being read removed this venue's holdings; storing them now
            // would bring them back.
            IReadOnlySet<string> justClosed = new HashSet<string>();
            var connected = await credentialRepository.WriteWhileConnectedUnscopedAsync(request.UserId, request.Provider, async () =>
            {
                await holdingRepository.UpsertRangeAsync(holdings, ct);
                await holdingRepository.SaveChangesAsync(ct);

                // Reconcile: the adapter only returns assets the user still holds on this venue (dust
                // and zero balances are already dropped), so anything this venue held but did not
                // return was sold out — soft-close it (#435 S2) so its cursor and realized totals
                // survive; a later reappearance reopens the same row via the upsert above.
                var freshAssets = holdings
                    .Select(h => h.Asset)
                    .ToHashSet(StringComparer.Ordinal);

                // Conditional on the row not having been refreshed since this run began reading the venue (the clock
                // as of just before the read): a sync that read the venue after this one and still saw the asset must
                // not have it closed under it.
                justClosed = await holdingRepository.CloseMissingUnscopedAsync(
                    request.UserId, request.Provider, freshAssets, readAt, ct);
            }, ct);
            if (!connected)
            {
                return new SyncExchangeHoldingsResult(0, DateTime.UtcNow);
            }

            await WalkFlowsAsync(adapter, credential, apiKey, apiSecret, walk.AsOf, ct);
            if (adapter.WalksChainFlows)
            {
                await WalkChainFlowsAsync(adapter, credential, apiKey, apiSecret, walk.AsOf, ct);
            }

            if (adapter.TradeHistoryStartsAtConnect)
            {
                await UpdateForwardLedgerAsync(adapter, request, apiKey, apiSecret, walk, justClosed, ct);
            }
            else
            {
                await UpdateCostBasisAsync(adapter, request, apiKey, apiSecret, walk, justClosed, ct);
            }

            var syncedAt = DateTime.UtcNow;
            credential.MarkSynced(syncedAt);
            credentialRepository.Update(credential);
            await credentialRepository.SaveChangesAsync(ct);

            return new SyncExchangeHoldingsResult(holdings.Count, syncedAt);
        }
        catch (CryptoExchangeException ex)
        {
            credential.MarkSyncFailed(ex.Message);
            credentialRepository.Update(credential);
            await credentialRepository.SaveChangesAsync(ct);
            throw;
        }
    }

    /// <summary>
    /// Reads the venue's money movements since the last walk (since connect, the first time), records each at once
    /// (insert, skipping one already stored) and then saves the new cursor. A failed cursor save leaves the movements
    /// stored, and the next walk adds none of them twice. Best-effort: a refused call leaves the cursor where it was
    /// and the holdings sync carries on, so the movements are read again next run rather than lost.
    /// </summary>
    private async Task WalkFlowsAsync(
        ICryptoExchangeAdapter adapter,
        ExchangeCredential credential,
        string apiKey,
        string apiSecret,
        DateTime asOf,
        CancellationToken ct)
    {
        if (credential.FlowsWalkedTo is { } walkedTo && asOf - walkedTo < MinFlowWalkInterval)
        {
            return;
        }

        var from = credential.FlowsWalkedTo?.AddMilliseconds(1) ?? credential.FirstLinkedAt;
        CryptoFlowPage page;
        try
        {
            page = await adapter.GetFlowsAsync(apiKey, apiSecret, new CryptoFlowWalk(from, asOf, credential.FlowsWalkLane), ct);
        }
        catch (CryptoExchangeException ex)
        {
            logger.LogWarning(ex,
                "Flow history fetch failed on {Provider} (user {UserId}); the walk resumes from {From} next run.",
                credential.Provider, credential.UserId, from);
            return;
        }

        await flowRepository.AddNewUnscopedAsync(
            credential.UserId, credential.Provider, page.Flows, timeProvider.GetUtcNow().UtcDateTime, ct);
        credential.MarkFlowsWalked(page.WalkedTo, page.NextLane);
        credentialRepository.Update(credential);
        await credentialRepository.SaveChangesAsync(ct);
    }

    /// <summary>
    /// <see cref="WalkFlowsAsync"/> for a venue whose on-chain deposits and withdrawals are read on a cursor of their
    /// own (<see cref="ExchangeCredential.ChainFlowsWalkedTo"/>), with the same interval, failure and save rules.
    /// </summary>
    private async Task WalkChainFlowsAsync(
        ICryptoExchangeAdapter adapter,
        ExchangeCredential credential,
        string apiKey,
        string apiSecret,
        DateTime asOf,
        CancellationToken ct)
    {
        if (credential.ChainFlowsWalkedTo is { } walkedTo && asOf - walkedTo < MinFlowWalkInterval)
        {
            return;
        }

        var from = credential.ChainFlowsWalkedTo?.AddMilliseconds(1) ?? credential.FirstLinkedAt;
        CryptoFlowPage page;
        try
        {
            page = await adapter.GetChainFlowsAsync(apiKey, apiSecret, new CryptoFlowWalk(from, asOf), ct);
        }
        catch (CryptoExchangeException ex)
        {
            logger.LogWarning(ex,
                "On-chain flow history fetch failed on {Provider} (user {UserId}); the walk resumes from {From} next run.",
                credential.Provider, credential.UserId, from);
            return;
        }

        await flowRepository.AddNewUnscopedAsync(
            credential.UserId, credential.Provider, page.Flows, timeProvider.GetUtcNow().UtcDateTime, ct);
        credential.MarkChainFlowsWalked(page.WalkedTo);
        credentialRepository.Update(credential);
        await credentialRepository.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Open holdings plus those closed by this run: their last fills are still unwalked. Holdings
    /// closed by an earlier run are left alone until they reopen and resume from their cursor.
    /// </summary>
    private async Task<IReadOnlyList<CryptoHolding>> WalkableHoldingsAsync(
        SyncExchangeHoldingsCommand request,
        IReadOnlySet<string> justClosed,
        CancellationToken ct)
    {
        var all = await holdingRepository.GetAllByUserAndProviderUnscopedAsync(request.UserId, request.Provider, ct);
        return all.Where(h => !h.IsClosed || justClosed.Contains(h.Asset)).ToList();
    }

    private async Task UpdateCostBasisAsync(
        ICryptoExchangeAdapter adapter,
        SyncExchangeHoldingsCommand request,
        string apiKey,
        string apiSecret,
        CryptoTradeWalk walk,
        IReadOnlySet<string> justClosed,
        CancellationToken ct)
    {
        var persisted = await WalkableHoldingsAsync(request, justClosed, ct);

        foreach (var holding in persisted)
        {
            CryptoTradePage page;
            try
            {
                page = await adapter.GetTradesAsync(apiKey, apiSecret, holding.Asset, holding.TradeCursor, walk, ct);
            }
            catch (CryptoExchangeException ex)
            {
                logger.LogWarning(ex,
                    "Trade history fetch failed for {Asset} on {Provider} (user {UserId}); cost basis left unchanged.",
                    holding.Asset, request.Provider, request.UserId);
                continue;
            }

            var trades = page.Trades;
            if (trades.Count == 0)
            {
                // Nothing new; the cursor may still have been normalised by the adapter.
                holding.AdvanceTradeCursor(page.NextCursor);
                continue;
            }

            await tradeRepository.AddNewAsync(request.UserId, request.Provider, trades, ct);

            var seed = holding.TradeCount > 0
                ? new CostBasisResult(
                    CostBasisUsd: holding.CostBasisUsd ?? 0m,
                    AverageBuyPriceUsd: holding.AverageBuyPriceUsd ?? 0m,
                    RemainingQuantity: holding.AverageBuyPriceUsd is > 0m && holding.CostBasisUsd is not null
                        ? holding.CostBasisUsd.Value / holding.AverageBuyPriceUsd.Value
                        : 0m,
                    RealizedPnlUsd: holding.RealizedPnlUsd ?? 0m,
                    LastTradeAt: holding.LastTradeAt,
                    TradeCount: holding.TradeCount)
                : null;

            var result = costBasisCalculator.Compute(trades, seed);

            var currentQuantity = holding.FreeQuantity + holding.LockedQuantity;
            var costBasis = TrustCostBasisForCurrentPosition(result, currentQuantity, holding.UsdValue);

            holding.SetCostBasis(
                costBasis,
                costBasis is null ? null : result.AverageBuyPriceUsd,
                result.RealizedPnlUsd,
                result.LastTradeAt,
                result.TradeCount);

            // Advanced only together with the trades it covers, so a fill is never counted twice.
            holding.AdvanceTradeCursor(page.NextCursor);
        }

        await holdingRepository.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Forward cost basis for a venue whose fills start at connect (#472). A holding whose walk
    /// fails keeps its ledger and cursor, and the failure fails the sync once every other holding
    /// has been walked: the next run resumes from the same cursor, and the failed run reaches the
    /// consecutive-failure gauge instead of silently freezing cost basis.
    /// </summary>
    private async Task UpdateForwardLedgerAsync(
        ICryptoExchangeAdapter adapter,
        SyncExchangeHoldingsCommand request,
        string apiKey,
        string apiSecret,
        CryptoTradeWalk walk,
        IReadOnlySet<string> justClosed,
        CancellationToken ct)
    {
        var persisted = await WalkableHoldingsAsync(request, justClosed, ct);
        var failed = new List<string>();
        CryptoExchangeException? firstFailure = null;

        foreach (var holding in persisted.Where(h => !h.IsFiat))
        {
            CryptoTradePage page;
            try
            {
                page = await WalkForwardTradesAsync(adapter, apiKey, apiSecret, holding, walk, ct);
            }
            catch (CryptoExchangeException ex)
            {
                logger.LogWarning(ex,
                    "Trade history fetch failed for {Asset} on {Provider} (user {UserId}); cost basis resumes next run.",
                    holding.Asset, request.Provider, request.UserId);
                failed.Add(holding.Asset);
                firstFailure ??= ex;
                continue;
            }

            if (page.Trades.Count > 0)
            {
                await tradeRepository.AddNewAsync(request.UserId, request.Provider, page.Trades, ct);
            }

            if (holding.TrackedQuantity is null && !page.IsComplete)
            {
                continue;
            }

            var state = holding.TrackedQuantity is null
                ? ForwardLedgerState.Empty
                : new ForwardLedgerState(
                    holding.TrackedQuantity.Value,
                    holding.TrackedCostUsd ?? 0m,
                    holding.UntrackedQuantity ?? 0m,
                    holding.RealizedPnlUsd ?? 0m,
                    holding.LastTradeAt,
                    holding.TradeCount);

            var next = forwardLedger.Apply(
                state,
                page.Trades,
                holding.FreeQuantity + holding.LockedQuantity,
                reconcile: page.IsComplete);

            holding.SetForwardLedger(next.TrackedQuantity, next.TrackedCostUsd, next.UntrackedQuantity);
            holding.SetCostBasis(
                next.CostBasisUsd,
                next.AverageBuyPriceUsd,
                next.RealizedPnlUsd,
                next.LastTradeAt,
                next.TradeCount);

            // Advanced only together with the fills it covers, so a fill is never counted twice.
            holding.AdvanceTradeCursor(page.NextCursor);
        }

        await holdingRepository.SaveChangesAsync(ct);

        if (firstFailure is not null)
        {
            throw new CryptoTradeHistoryException(request.Provider, failed, firstFailure);
        }
    }

    /// <summary>
    /// A holding's fills since its cursor. A never-walked holding is paged all the way to
    /// <see cref="CryptoTradeWalk.AsOf"/> in one run: its first ledger pass must reconcile the
    /// position held at connect, or a sell in it would realize P&amp;L against a cost never seen.
    /// A walk that stops advancing comes back incomplete and the holding is left for the next run.
    /// </summary>
    private static async Task<CryptoTradePage> WalkForwardTradesAsync(
        ICryptoExchangeAdapter adapter,
        string apiKey,
        string apiSecret,
        CryptoHolding holding,
        CryptoTradeWalk walk,
        CancellationToken ct)
    {
        var page = await adapter.GetTradesAsync(apiKey, apiSecret, holding.Asset, holding.TradeCursor, walk, ct);
        if (holding.TrackedQuantity is not null)
        {
            return page;
        }

        var trades = new List<CryptoTrade>(page.Trades);
        var cursor = holding.TradeCursor;
        while (!page.IsComplete && page.NextCursor is not null && page.NextCursor != cursor)
        {
            cursor = page.NextCursor;
            page = await adapter.GetTradesAsync(apiKey, apiSecret, holding.Asset, cursor, walk, ct);
            trades.AddRange(page.Trades);
        }

        return page with { Trades = trades };
    }

    private static decimal? TrustCostBasisForCurrentPosition(
        CostBasisResult result,
        decimal currentQuantity,
        decimal currentValueUsd)
    {
        if (currentQuantity <= 0m)
        {
            return 0m;
        }

        if (result.AverageBuyPriceUsd <= 0m || result.RemainingQuantity <= 0m)
        {
            return null;
        }

        var quantityDelta = Math.Abs(result.RemainingQuantity - currentQuantity);
        var tolerance = Math.Max(currentQuantity, result.RemainingQuantity) * QuantityTolerance;

        decimal costBasis;
        if (quantityDelta <= tolerance)
        {
            costBasis = result.CostBasisUsd;
        }
        else if (result.RemainingQuantity > currentQuantity)
        {
            costBasis = result.AverageBuyPriceUsd * currentQuantity;
        }
        else
        {
            return null;
        }

        if (currentValueUsd > 0m && costBasis / currentValueUsd > MaximumTrustedCostToValueRatio)
        {
            return null;
        }

        return Math.Round(costBasis, 4);
    }
}
