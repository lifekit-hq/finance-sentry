using System.Globalization;
using FinanceSentry.Core.Connections;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Modules.BrokerageSync.Application.Services;
using FinanceSentry.Modules.BrokerageSync.Domain;
using FinanceSentry.Modules.BrokerageSync.Domain.Repositories;
using FinanceSentry.Modules.BrokerageSync.Infrastructure.IBKR.Flex;
using Hangfire;
using Microsoft.Extensions.Logging;

namespace FinanceSentry.Modules.BrokerageSync.Application.Connect;

public sealed class IbkrFlexConnector(
    IIBKRFlexCredentialRepository credentialRepository,
    ICredentialEncryptionService encryption,
    IIbkrFlexClient flexClient,
    IBackgroundJobClient backgroundJobs,
    ILogger<IbkrFlexConnector> logger,
    IEnumerable<ISyncDayRecorder>? syncDays = null,
    TimeProvider? time = null) : IIbkrFlexConnector
{
    private const string WireDateFormat = "yyyyMMdd";
    private const string WireDateTimeFormat = "yyyyMMdd;HHmmss";
    private const string BaseSummaryLevel = "BASE_SUMMARY";
    private const string LotLevel = "LOT";

    public async Task ConnectAsync(Guid userId, ConnectIbkrFlexArtifacts artifacts, CancellationToken ct)
    {
        var existing = await credentialRepository.GetByUserIdAsync(userId, ct);
        var token = encryption.Encrypt(artifacts.Token);

        if (existing is not null)
        {
            var at = (time ?? TimeProvider.System).GetUtcNow();
            foreach (var recorder in syncDays ?? [])
                await recorder.RecordReconnectAsync(userId, existing.Id, null, at, ct);

            existing.Replace(artifacts.QueryId, token.Ciphertext, token.Iv, token.AuthTag, token.KeyVersion);
            credentialRepository.Update(existing);
        }
        else
        {
            var credential = new IBKRFlexCredential(
                userId, artifacts.QueryId, token.Ciphertext, token.Iv, token.AuthTag, token.KeyVersion);
            await credentialRepository.AddAsync(credential, ct);
        }

        await credentialRepository.SaveChangesAsync(ct);
        backgroundJobs.Enqueue<IIbkrFlexTradeSyncService>(
            sync => sync.SyncAsync(userId, null, CancellationToken.None));
        logger.LogInformation("IBKR Flex credential persisted for user {UserId}", userId);
    }

    public async Task<IbkrFlexPreview> PreviewAsync(Guid userId, ConnectIbkrFlexArtifacts artifacts, CancellationToken ct)
    {
        var statement = await flexClient.FetchStatementAsync(
            new IbkrFlexCredentials(userId, artifacts.Token, artifacts.QueryId), ct: ct);

        var cashCurrencies = (statement.CashReport ?? [])
            .Where(r => !string.Equals(r.LevelOfDetail, BaseSummaryLevel, StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(r.Currency))
            .Select(r => r.Currency!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

        return new IbkrFlexPreview(
            statement.AccountId,
            ParseDate(statement.FromDate),
            ParseDate(statement.ToDate),
            ParseGeneratedAt(statement.WhenGenerated),
            (statement.OpenPositions ?? []).Count(p => !string.Equals(p.LevelOfDetail, LotLevel, StringComparison.OrdinalIgnoreCase)),
            cashCurrencies,
            statement.Trades.Count,
            statement.CashTransactions.Count);
    }

    private static DateOnly? ParseDate(string value) =>
        DateOnly.TryParseExact(value, WireDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private static DateTime? ParseGeneratedAt(string? value) =>
        DateTime.TryParseExact(
            value, WireDateTimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var generated)
            ? generated
            : null;
}
