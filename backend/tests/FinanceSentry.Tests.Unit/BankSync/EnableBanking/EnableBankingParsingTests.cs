namespace FinanceSentry.Tests.Unit.BankSync.EnableBanking;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using Xunit;

/// <summary>
/// Intent (FIS-26 card-feed): the Revolut credit card is read through Enable Banking. Fixtures keep the shapes the
/// live API returned for the card (anonymised amounts and ids); the card carries no MCC and no credit limit.
/// </summary>
public class EnableBankingParsingTests
{
    private const string PostSessionBody = """
        {
          "session_id": "11111111-2222-3333-4444-555555555555",
          "accounts": [
            { "uid": "uid-card-1", "identification_hash": "hash-card", "cash_account_type": "CARD", "name": "Revolut Credit Card",
              "currency": "EUR", "credit_limit": null, "account_id": { "iban": null } },
            { "uid": "uid-cur-1", "identification_hash": "hash-current", "cash_account_type": "CACC", "name": "Main",
              "currency": "EUR", "account_id": { "iban": "IE29AIBK93115212345678" } }
          ],
          "access": { "valid_until": "2027-06-19T10:15:00.000000+00:00" }
        }
        """;

    private const string GetSessionBody = """
        {
          "accounts": ["uid-card-2", "uid-cur-2"],
          "accounts_data": [
            { "uid": "uid-card-2", "identification_hash": "hash-card" },
            { "uid": "uid-cur-2", "identification_hash": "hash-current" }
          ],
          "access": { "valid_until": "2027-06-19T10:15:00+00:00" }
        }
        """;

    private const string CardTransactionsBody = """
        {
          "transactions": [
            { "entry_reference": "e1", "booking_date": "2026-12-20", "value_date": "2026-12-19",
              "transaction_amount": { "amount": "12.40", "currency": "EUR" }, "credit_debit_indicator": "DBIT",
              "creditor": { "name": "Lidl" }, "debtor": null, "merchant_category_code": "",
              "remittance_information": ["Lidl Dublin"], "bank_transaction_code": { "code": "CARD_PAYMENT" }, "status": "BOOK" },
            { "entry_reference": "e2", "booking_date": "2026-12-21",
              "transaction_amount": { "amount": "200.00", "currency": "EUR" }, "credit_debit_indicator": "CRDT",
              "creditor": null, "debtor": null, "merchant_category_code": "",
              "remittance_information": ["To EUR"], "bank_transaction_code": { "code": "TRANSFER" }, "status": "BOOK" }
          ]
        }
        """;

    [Fact]
    public void ParseSession_PostBody_ReadsAccountsKeyedByIdentificationHashAndConsentEnd()
    {
        var session = EnableBankingHttpClient.ParseSession(Parse(PostSessionBody));

        Assert.Equal("11111111-2222-3333-4444-555555555555", session.SessionId);
        Assert.Equal(new DateTime(2027, 6, 19, 10, 15, 0, DateTimeKind.Utc), session.ValidUntil!.Value.ToUniversalTime());
        var card = Assert.Single(session.Accounts, a => a.CashAccountType == "CARD");
        Assert.Equal("hash-card", card.IdentificationHash);
        Assert.Null(card.CreditLimit);
        Assert.Null(card.Iban);
        Assert.Equal("IE29AIBK93115212345678", session.Accounts.Single(a => a.CashAccountType == "CACC").Iban);
    }

    [Fact]
    public void ParseSession_GetBody_ReadsAccountsDataSoAReApprovedUidStillMatchesItsHash()
    {
        var session = EnableBankingHttpClient.ParseSession(Parse(GetSessionBody), "stored-session");

        Assert.Equal("stored-session", session.SessionId);
        Assert.Equal(["uid-card-2", "uid-cur-2"], session.Accounts.Select(a => a.Uid));
        Assert.Equal("uid-card-2", session.Accounts.Single(a => a.IdentificationHash == "hash-card").Uid);
    }

    [Fact]
    public void ParseTransactions_CardRows_TakeTheMerchantFromTheCreditorAndKeepNoMcc()
    {
        var rows = EnableBankingHttpClient.ParseTransactions(Parse(CardTransactionsBody));

        var spend = rows[0];
        Assert.True(spend.IsDebit);
        Assert.Equal(12.40m, spend.Amount);
        Assert.Equal("Lidl", spend.CounterpartyName);
        Assert.Equal(new DateOnly(2026, 12, 20), spend.BookingDate);
        Assert.Equal(new DateOnly(2026, 12, 19), spend.ValueDate);
        Assert.Null(spend.MerchantCategoryCode);
        Assert.Equal("CARD_PAYMENT", spend.BankTransactionCode);

        var repayment = rows[1];
        Assert.False(repayment.IsDebit);
        Assert.Equal("TRANSFER", repayment.BankTransactionCode);
        Assert.Equal("To EUR", repayment.Remittance);
    }

    [Fact]
    public void PickBalance_Card_StoresTheOwedAmountAsPositiveDebt()
    {
        var itav = new EnableBankingBalance("ITAV", -183.25m, "EUR");

        Assert.Equal(183.25m, EnableBankingAdapter.PickBalance([itav], isCard: true));
        Assert.Equal(-183.25m, EnableBankingAdapter.PickBalance([itav], isCard: false));
    }

    [Fact]
    public void PickBalance_PrefersTheClosingBookedBalance()
    {
        var balances = new[] { new EnableBankingBalance("ITAV", 5m, "EUR"), new EnableBankingBalance("CLBD", 7m, "EUR") };

        Assert.Equal(7m, EnableBankingAdapter.PickBalance(balances, isCard: false));
    }

    [Fact]
    public void CreateJwt_IsRs256SignedByTheApplicationKeyWithItsIdAsKid()
    {
        using var rsa = RSA.Create(2048);
        var options = new EnableBankingOptions { ApplicationId = "app-1", PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem() };
        var now = new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

        var jwt = EnableBankingHttpClient.CreateJwt(options, now);

        var parts = jwt.Split('.');
        var header = JsonDocument.Parse(Decode(parts[0])).RootElement;
        var claims = JsonDocument.Parse(Decode(parts[1])).RootElement;
        Assert.Equal("RS256", header.GetProperty("alg").GetString());
        Assert.Equal("app-1", header.GetProperty("kid").GetString());
        Assert.Equal("enablebanking.com", claims.GetProperty("iss").GetString());
        Assert.Equal("api.enablebanking.com", claims.GetProperty("aud").GetString());
        Assert.Equal(now.ToUnixTimeSeconds(), claims.GetProperty("iat").GetInt64());
        Assert.True(rsa.VerifyData(
            Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), DecodeBytes(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void CreateJwt_AcceptsAKeyWhoseLineBreaksArriveAsBackslashN()
    {
        using var rsa = RSA.Create(2048);
        var pem = rsa.ExportPkcs8PrivateKeyPem().Replace("\n", "\\n", StringComparison.Ordinal);

        var jwt = EnableBankingHttpClient.CreateJwt(
            new EnableBankingOptions { ApplicationId = "app-1", PrivateKeyPem = pem }, DateTimeOffset.UnixEpoch);

        Assert.Equal(3, jwt.Split('.').Length);
    }

    // Intent (review of FIS-28): an error message is logged and stored, so it must not carry the session id or uid.
    [Theory]
    [InlineData("/sessions/11111111-2222-3333-4444-555555555555", "/sessions/{sessionId}")]
    [InlineData("/accounts/uid-card-1/balances", "/accounts/{uid}/balances")]
    [InlineData("/accounts/uid-card-1/transactions?continuation_key=abc", "/accounts/{uid}/transactions")]
    [InlineData("/auth", "/auth")]
    public void RouteTemplate_HidesTheSessionIdAndAccountUid(string path, string expected)
        => Assert.Equal(expected, EnableBankingHttpClient.RouteTemplate(path));

    // Intent (FIS-26 card-feed): a card repayment is the only credit counted as a transfer; a refund is not.
    [Theory]
    [InlineData("TRANSFER", "credit", "TRANSFER_IN")]
    [InlineData("TRANSFER", "debit", null)]
    [InlineData("CARD_REFUND", "credit", null)]
    [InlineData("CARD_PAYMENT", "debit", null)]
    public void ProviderCategoryOf_MarksOnlyARepaymentCreditAsATransfer(string code, string type, string? expected)
        => Assert.Equal(expected, EnableBankingAdapter.ProviderCategoryOf(code, type));

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static byte[] DecodeBytes(string b64Url)
    {
        var s = b64Url.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    private static string Decode(string b64Url) => Encoding.UTF8.GetString(DecodeBytes(b64Url));
}
