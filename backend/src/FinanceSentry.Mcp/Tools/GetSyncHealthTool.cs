using System.ComponentModel;
using System.Text.Json.Serialization;
using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Mcp.Abstractions;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.Persistence;
using FinanceSentry.Modules.CryptoSync.Domain;
using FinanceSentry.Modules.CryptoSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace FinanceSentry.Mcp.Tools;

[McpServerToolType]
public sealed class GetSyncHealthTool(
    BankSyncDbContext bankSyncDbContext,
    CryptoSyncDbContext cryptoSyncDbContext,
    BrokerageSyncDbContext brokerageSyncDbContext,
    IIdentityResolver identity,
    ILogger<GetSyncHealthTool> logger,
    IEnumerable<IConnectionHealthReader> healthReaders,
    IOptionsMonitor<ConnectionHealthOptions> healthOptions,
    IEnumerable<IDataSourceHealthReader> dataSourceReaders)
{
    private readonly BankSyncDbContext _bankSync = bankSyncDbContext;
    private readonly CryptoSyncDbContext _cryptoSync = cryptoSyncDbContext;
    private readonly BrokerageSyncDbContext _brokerageSync = brokerageSyncDbContext;
    private readonly IIdentityResolver _identity = identity;
    private readonly ILogger<GetSyncHealthTool> _logger = logger;

    private const string DataSourceKind = "data_source";
    private const string ReauthRequiredStatus = "reauth_required";
    private const string ExpiredConnectionStatus = "EXPIRED";
    private const string ReauthRequiredMessage = "Reconnection required.";
    private const string RetryingMessage = "The provider keeps failing; it is retried automatically and needs nothing from you.";

    [McpServerTool(Name = "get_sync_health")]
    [Description("Returns the last sync timestamp, status, and error for each provider (Monobank, TrueLayer, Enable Banking once linked, Binance, Revolut X, IBKR). " +
        "For a provider whose connection health is policy-driven it also returns health: healthy, retrying (failing, retried " +
        "automatically, nothing to do), reconnect_needed (only the user can fix it by reconnecting) or dormant (failing for days, " +
        "possibly closed); status is then error only for a failure the user is told about. " +
        "For every provider, one failed request is not an error until a later attempt fails too. " +
        "It also lists the external data sources behind fundamentals and filings (kind data_source, e.g. sec-edgar): status ok, " +
        "error or never_synced, health healthy, stale (refresh failing, an older copy is still served) or unavailable (nothing " +
        "usable: dependent reads such as get_fundamentals fail with map_unavailable), lastSyncAt = last successful refresh.")]
    public async Task<IReadOnlyList<SyncHealthEntry>> ExecuteAsync(
        CancellationToken cancellationToken = default)
    {
        var effective = _identity.GetUserId();
        if (effective is null) return [];
        var userIdVal = effective.Value;

        IReadOnlyList<SyncHealthEntry> entries =
        [
            await GetMonobankHealthAsync(userIdVal, cancellationToken),
            await GetTrueLayerHealthAsync(userIdVal, cancellationToken),
            await GetExchangeHealthAsync(userIdVal, CryptoExchangeProvider.Binance, cancellationToken),
            await GetExchangeHealthAsync(userIdVal, CryptoExchangeProvider.RevolutX, cancellationToken),
            await GetIbkrHealthAsync(userIdVal, cancellationToken),
        ];

        if (await GetEnableBankingHealthAsync(userIdVal, cancellationToken) is { } enableBanking)
            entries = [.. entries, enableBanking];

        return [.. await WithConnectionHealthAsync(userIdVal, entries, cancellationToken), .. DataSourceEntries()];
    }

    /// <summary>
    /// The external data sources, beside the account providers (#1375): a source that is down is named here instead of only
    /// surfacing as empty results from the tools that read it. Read from in-process state, so it never calls the provider.
    /// </summary>
    private List<SyncHealthEntry> DataSourceEntries()
    {
        var entries = new List<SyncHealthEntry>();
        foreach (var reader in dataSourceReaders)
        {
            try
            {
                entries.Add(FromDataSource(reader.Read()));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read data source health from {Reader}.", reader.GetType().Name);
                entries.Add(new SyncHealthEntry(reader.GetType().Name, null, "error", "Health check unavailable.", Kind: DataSourceKind));
            }
        }

        return entries;
    }

    private static SyncHealthEntry FromDataSource(DataSourceHealth health)
    {
        var status = health.State switch
        {
            DataSourceHealthState.NeverChecked => "never_synced",
            DataSourceHealthState.Healthy => "ok",
            _ => "error",
        };

        return new SyncHealthEntry(
            health.Source, health.LastSuccessAt?.UtcDateTime, status, health.Detail,
            Health: health.State == DataSourceHealthState.NeverChecked ? null : health.State,
            Kind: DataSourceKind);
    }

    /// <summary>
    /// For a provider in <see cref="ConnectionHealthOptions.ActiveProviders"/>, the entry is read from the connection health its
    /// module stores (<see cref="IConnectionHealthReader"/>, labelled by <see cref="ConnectionHealthSurface"/>, as the app's
    /// Accounts page is): a failure the policy has not told the user about (Degraded, or one of ours) is not an error. Every
    /// other provider's entry is returned as its own columns give it, where one failed request is not an error yet either,
    /// with no health field.
    /// </summary>
    private async Task<IReadOnlyList<SyncHealthEntry>> WithConnectionHealthAsync(
        Guid userId, IReadOnlyList<SyncHealthEntry> entries, CancellationToken ct)
    {
        var options = healthOptions.CurrentValue;
        if (!options.ActiveProviders.Any(p => entries.Any(e => IsInstitution(e.Provider, p))))
            return entries;

        List<ConnectionHealthEntry> rows;
        try
        {
            rows = [];
            foreach (var reader in healthReaders)
                rows.AddRange(await reader.GetForUserAsync(userId, ct));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Failed to read connection health for user {UserId}; reporting sync columns only.", userId);
            return entries;
        }

        var active = rows.Where(r => options.IsActive(r.Provider)).ToList();
        return [.. entries.Select(e => ProviderState(active, e.Provider) is { } state ? FromHealth(e, state) : e)];
    }

    private static bool IsInstitution(string entryProvider, string rowProvider) =>
        string.Equals(ConnectionHealthSurface.InstitutionOf(rowProvider), entryProvider, StringComparison.OrdinalIgnoreCase);

    // The provider's state as its Accounts row shows it, from the rows of the listed providers: each account reads its
    // connection's state while the person is told about it, else its own, and one Dormant account stays quiet beside
    // working siblings.
    private static ConnectionHealthState? ProviderState(IReadOnlyList<ConnectionHealthEntry> rows, string provider)
    {
        var mine = rows.Where(r => IsInstitution(provider, r.Provider)).ToList();
        var connections = mine.Where(r => !r.IsAccount).ToDictionary(r => r.Id, r => r.Health.State);
        var accounts = mine.Where(r => r.IsAccount).Select(r => ConnectionHealthSurface.Effective(
            r.ConnectionId is { } id && connections.TryGetValue(id, out var shared) ? shared : null, r.Health.State));

        var withAccounts = mine.Where(r => r.IsAccount && r.ConnectionId is not null).Select(r => r.ConnectionId!.Value).ToHashSet();
        var bare = connections.Where(c => !withAccounts.Contains(c.Key)).Select(c => c.Value);

        return ConnectionHealthSurface.Worst([.. accounts.OfType<ConnectionHealthState>(), .. bare]);
    }

    private static SyncHealthEntry FromHealth(SyncHealthEntry entry, ConnectionHealthState state)
    {
        var health = ConnectionHealthSurface.StatusFor(state) ?? "healthy";
        return state switch
        {
            ConnectionHealthState.ActionRequired => entry with { Status = "error", ErrorMessage = ReauthRequiredMessage, Health = health },
            ConnectionHealthState.Failing => entry with
            {
                Status = "error", ErrorMessage = entry.ErrorMessage ?? RetryingMessage, Health = health,
            },
            ConnectionHealthState.Dormant => entry with
            {
                Status = "error", ErrorMessage = "Failing for days; the connection or account may be closed.", Health = health,
            },
            _ => entry with
            {
                Status = entry.LastSyncAt is null ? "never_synced" : "ok", ErrorMessage = null, Health = health,
            },
        };
    }

    private async Task<SyncHealthEntry> GetMonobankHealthAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var credential = await _bankSync.MonobankCredentials
                .AsNoTracking()
                .FirstOrDefaultAsync(mc => mc.UserId == userId, ct);

            if (credential is null)
                return new SyncHealthEntry("monobank", null, "never_synced", null);

            // MonobankCredential has no LastSyncError; derive error state from associated accounts.
            // A closed account is no longer synced, so the failure it was left with is history, not health.
            var failedAccount = await _bankSync.BankAccounts
                .AsNoTracking()
                .Where(a => a.UserId == userId && a.Provider == "monobank" && a.ClosedAt == null
                    && (a.SyncStatus == "failed" || a.SyncStatus == ReauthRequiredStatus))
                .Select(a => new { a.SyncStatus, a.LastSyncError })
                .FirstOrDefaultAsync(ct);

            if (failedAccount is not null)
                return new SyncHealthEntry(
                    "monobank", credential.LastSyncAt, "error",
                    failedAccount.LastSyncError ?? (failedAccount.SyncStatus == ReauthRequiredStatus ? ReauthRequiredMessage : null));

            if (credential.LastSyncAt is null)
                return new SyncHealthEntry("monobank", null, "never_synced", null);

            return new SyncHealthEntry("monobank", credential.LastSyncAt, "ok", null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to retrieve Monobank sync health for user {UserId}.", userId);
            return new SyncHealthEntry("monobank", null, "error", "Health check unavailable.");
        }
    }

    // A query filter can only be ignored at the query root, so the removed accounts are read on their own.
    private async Task<bool> HasLapsedTrueLayerConnectionAsync(Guid userId, CancellationToken ct)
    {
        var expiredIds = await _bankSync.TrueLayerConnections
            .AsNoTracking()
            .Where(c => c.UserId == userId && c.Status == ExpiredConnectionStatus)
            .Select(c => (Guid?)c.Id)
            .ToListAsync(ct);
        if (expiredIds.Count == 0)
            return false;

        var accounts = await _bankSync.BankAccounts
            .IgnoreQueryFilters([BankSyncDbContext.AccountActiveFilterName])
            .AsNoTracking()
            .Where(a => a.UserId == userId && expiredIds.Contains(a.TrueLayerConnectionId))
            .Select(a => new { a.TrueLayerConnectionId, Live = a.IsActive && a.ClosedAt == null })
            .ToListAsync(ct);

        return expiredIds.Any(id =>
        {
            var owned = accounts.Where(a => a.TrueLayerConnectionId == id).ToList();
            return owned.Count == 0 || owned.Any(a => a.Live);
        });
    }

    /// <summary>The Enable Banking feed, listed only for a person who has linked it.</summary>
    private async Task<SyncHealthEntry?> GetEnableBankingHealthAsync(Guid userId, CancellationToken ct)
    {
        var accounts = await _bankSync.BankAccounts
            .AsNoTracking()
            .Where(a => a.UserId == userId && a.Provider == "enablebanking" && a.ClosedAt == null)
            .Select(a => new { a.SyncStatus, a.LastSyncError, a.UpdatedAt })
            .ToListAsync(ct);
        if (accounts.Count == 0)
            return null;

        var synced = accounts.Where(a => a.SyncStatus is "active" or "failed").ToList();
        DateTime? lastSyncAt = synced.Count > 0 ? synced.Max(a => a.UpdatedAt) : null;

        if (synced.Where(a => a.SyncStatus == "failed").OrderByDescending(a => a.UpdatedAt).FirstOrDefault() is { } failed)
            return new SyncHealthEntry("enablebanking", lastSyncAt, "error", failed.LastSyncError);
        if (accounts.Any(a => a.SyncStatus == ReauthRequiredStatus))
            return new SyncHealthEntry("enablebanking", lastSyncAt, "error", ReauthRequiredMessage);
        if (accounts.All(a => a.SyncStatus == "pending"))
            return new SyncHealthEntry("enablebanking", null, "never_synced", null);
        return new SyncHealthEntry("enablebanking", lastSyncAt, "ok", null);
    }

    private async Task<SyncHealthEntry> GetTrueLayerHealthAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var accounts = await _bankSync.BankAccounts
                .AsNoTracking()
                .Where(a => a.UserId == userId && a.Provider == "truelayer" && a.ClosedAt == null)
                .Select(a => new { a.SyncStatus, a.LastSyncError, a.UpdatedAt })
                .ToListAsync(ct);

            var syncedAccounts = accounts.Where(a => a.SyncStatus is "active" or "failed").ToList();
            DateTime? lastSyncAt = syncedAccounts.Count > 0 ? syncedAccounts.Max(a => a.UpdatedAt) : null;

            var latestFailed = syncedAccounts
                .Where(a => a.SyncStatus == "failed")
                .OrderByDescending(a => a.UpdatedAt)
                .FirstOrDefault();

            if (latestFailed is not null)
                return new SyncHealthEntry("truelayer", lastSyncAt, "error", latestFailed.LastSyncError);

            // A lapsed consent surfaces as reauth_required accounts and/or an EXPIRED connection;
            // neither is "active" or "failed", so check them explicitly. A connection can expire
            // before its first discovery leaves any account behind, so this precedes never_synced.
            // An expired connection whose accounts were all removed or closed is retired, not lapsed:
            // reconnecting it would bring back nothing the person still keeps.
            var hasExpiredConnection = await HasLapsedTrueLayerConnectionAsync(userId, ct);

            if (hasExpiredConnection || accounts.Any(a => a.SyncStatus == ReauthRequiredStatus))
                return new SyncHealthEntry("truelayer", lastSyncAt, "error", ReauthRequiredMessage);

            if (accounts.Count == 0 || accounts.All(a => a.SyncStatus == "pending"))
                return new SyncHealthEntry("truelayer", null, "never_synced", null);

            return new SyncHealthEntry("truelayer", lastSyncAt, "ok", null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to retrieve TrueLayer sync health for user {UserId}.", userId);
            return new SyncHealthEntry("truelayer", null, "error", "Health check unavailable.");
        }
    }

    private async Task<SyncHealthEntry> GetExchangeHealthAsync(Guid userId, string provider, CancellationToken ct)
    {
        try
        {
            var credential = await _cryptoSync.ExchangeCredentials
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == userId && c.Provider == provider, ct);

            if (credential is null)
                return new SyncHealthEntry(provider, null, "never_synced", null);

            // MarkSyncFailed sets LastSyncError without updating LastSyncAt, so an error can exist
            // before a first successful sync. One failed request is not an error until a later attempt fails too,
            // the same wait the venue's own alert keeps.
            if (credential.LastSyncError is not null && !ConnectionHealthPolicy.HoldsUnconfirmedFailure(credential.Health))
                return new SyncHealthEntry(provider, credential.LastSyncAt, "error", credential.LastSyncError);

            if (credential.LastSyncAt is null)
                return new SyncHealthEntry(provider, null, "never_synced", null);

            return new SyncHealthEntry(provider, credential.LastSyncAt, "ok", null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to retrieve {Provider} sync health for user {UserId}.", provider, userId);
            return new SyncHealthEntry(provider, null, "error", "Health check unavailable.");
        }
    }

    private async Task<SyncHealthEntry> GetIbkrHealthAsync(Guid userId, CancellationToken ct)
    {
        try
        {
            var credential = await _brokerageSync.IBKRCredentials
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == userId, ct);

            if (credential is null)
                return new SyncHealthEntry("ibkr", null, "never_synced", null);

            // RecordSyncError sets LastSyncError without updating LastSyncAt, matching ExchangeCredential, and one
            // failed request is not an error yet there either.
            if (credential.LastSyncError is not null && !ConnectionHealthPolicy.HoldsUnconfirmedFailure(credential.Health))
                return new SyncHealthEntry("ibkr", credential.LastSyncAt, "error", credential.LastSyncError);

            if (credential.LastSyncAt is null)
                return new SyncHealthEntry("ibkr", null, "never_synced", null);

            return new SyncHealthEntry("ibkr", credential.LastSyncAt, "ok", null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to retrieve IBKR sync health for user {UserId}.", userId);
            return new SyncHealthEntry("ibkr", null, "error", "Health check unavailable.");
        }
    }
}

/// <param name="Health">
/// The connection-health label (<c>healthy</c>, <c>retrying</c>, <c>reconnect_needed</c>, <c>dormant</c>) for a provider
/// the policy drives; omitted for every other provider. For a data source it is the source's state (<c>healthy</c>,
/// <c>stale</c>, <c>unavailable</c>).
/// </param>
/// <param name="Kind"><c>data_source</c> for an external data source (EDGAR); omitted for an account provider.</param>
public sealed record SyncHealthEntry(
    string Provider,
    DateTime? LastSyncAt,
    string Status,
    string? ErrorMessage,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Health = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Kind = null);
