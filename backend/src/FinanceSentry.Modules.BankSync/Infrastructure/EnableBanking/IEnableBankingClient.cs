namespace FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;

public interface IEnableBankingClient
{
    /// <summary>Starts a consent (<c>POST /auth</c>) and returns the address the person opens to approve it.</summary>
    Task<string> StartAuthAsync(string state, string redirectUri, DateTime validUntil, CancellationToken ct = default);

    /// <summary>Exchanges the code the bank's redirect carried for a session (<c>POST /sessions</c>).</summary>
    Task<EnableBankingSession> CreateSessionAsync(string code, CancellationToken ct = default);

    Task<EnableBankingSession> GetSessionAsync(string sessionId, CancellationToken ct = default);

    Task<IReadOnlyList<EnableBankingBalance>> GetBalancesAsync(string accountUid, CancellationToken ct = default);

    /// <summary>Booked transactions from <paramref name="dateFrom"/>, every page.</summary>
    Task<IReadOnlyList<EnableBankingTransaction>> GetTransactionsAsync(
        string accountUid, DateOnly dateFrom, CancellationToken ct = default);

    Task DeleteSessionAsync(string sessionId, CancellationToken ct = default);
}
