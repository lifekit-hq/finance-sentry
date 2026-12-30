namespace FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

/// <summary>
/// Calls the Enable Banking API. Every request carries a short-lived RS256 JWT the application's private key signs;
/// there is no token exchange to refresh, so the stored credential of a connection is its session id.
/// </summary>
public sealed class EnableBankingHttpClient(
    IHttpClientFactory httpClientFactory,
    IOptions<EnableBankingOptions> options,
    TimeProvider time) : IEnableBankingClient
{
    public const string ClientName = "enablebanking-api";

    private const int JwtLifetimeSeconds = 300;
    private const int MaxTransactionPages = 50;

    public async Task<string> StartAuthAsync(string state, string redirectUri, DateTime validUntil, CancellationToken ct = default)
    {
        var o = options.Value;
        var body = new
        {
            access = new { valid_until = validUntil.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) },
            aspsp = new { name = o.AspspName, country = o.AspspCountry },
            state,
            redirect_url = redirectUri,
            psu_type = "personal",
        };
        using var doc = await SendAsync(HttpMethod.Post, "/auth", body, ct);
        return Required(doc.RootElement, "url");
    }

    public async Task<EnableBankingSession> CreateSessionAsync(string code, CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Post, "/sessions", new { code }, ct);
        return ParseSession(doc.RootElement);
    }

    public async Task<EnableBankingSession> GetSessionAsync(string sessionId, CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"/sessions/{Uri.EscapeDataString(sessionId)}", null, ct);
        return ParseSession(doc.RootElement, sessionId);
    }

    public async Task<IReadOnlyList<EnableBankingBalance>> GetBalancesAsync(string accountUid, CancellationToken ct = default)
    {
        using var doc = await SendAsync(HttpMethod.Get, $"/accounts/{Uri.EscapeDataString(accountUid)}/balances", null, ct);
        return ParseBalances(doc.RootElement);
    }

    public async Task<IReadOnlyList<EnableBankingTransaction>> GetTransactionsAsync(
        string accountUid, DateOnly dateFrom, CancellationToken ct = default)
    {
        var result = new List<EnableBankingTransaction>();
        string? continuation = null;
        for (var page = 0; page < MaxTransactionPages; page++)
        {
            var path = $"/accounts/{Uri.EscapeDataString(accountUid)}/transactions?transaction_status=BOOK"
                + $"&date_from={dateFrom:yyyy-MM-dd}"
                + (continuation is null ? string.Empty : $"&continuation_key={Uri.EscapeDataString(continuation)}");
            using var doc = await SendAsync(HttpMethod.Get, path, null, ct);
            result.AddRange(ParseTransactions(doc.RootElement));
            continuation = doc.RootElement.TryGetProperty("continuation_key", out var ck) && ck.ValueKind == JsonValueKind.String
                ? ck.GetString() : null;
            if (string.IsNullOrEmpty(continuation))
                return result;
        }

        throw new EnableBankingException(
            "ENABLEBANKING_TOO_MANY_PAGES", "Enable Banking kept returning transaction pages past the page cap.", 502);
    }

    public async Task DeleteSessionAsync(string sessionId, CancellationToken ct = default)
    {
        using var _ = await SendAsync(HttpMethod.Delete, $"/sessions/{Uri.EscapeDataString(sessionId)}", null, ct);
    }

    internal static EnableBankingSession ParseSession(JsonElement root, string? sessionId = null)
    {
        var accounts = new List<EnableBankingAccount>();
        // POST /sessions lists the accounts as objects under "accounts"; a later GET /sessions/{id} lists bare uids there
        // and the objects (uid and identification hash only) under "accounts_data".
        var listName = root.TryGetProperty("accounts_data", out var data) && data.ValueKind == JsonValueKind.Array ? "accounts_data" : "accounts";
        if (root.TryGetProperty(listName, out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in list.EnumerateArray())
            {
                if (a.ValueKind != JsonValueKind.Object)
                    continue;
                accounts.Add(new EnableBankingAccount(
                    Uid: Required(a, "uid"),
                    IdentificationHash: Required(a, "identification_hash"),
                    CashAccountType: OptionalString(a, "cash_account_type") ?? string.Empty,
                    Name: OptionalString(a, "name") ?? string.Empty,
                    Currency: OptionalString(a, "currency") ?? "EUR",
                    Iban: a.TryGetProperty("account_id", out var id) && id.ValueKind == JsonValueKind.Object
                        ? OptionalString(id, "iban") : null,
                    CreditLimit: ParseAmount(a, "credit_limit")));
            }
        }

        DateTime? validUntil = null;
        if (root.TryGetProperty("access", out var access) && access.ValueKind == JsonValueKind.Object
            && OptionalString(access, "valid_until") is { } v
            && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
            validUntil = parsed;

        return new EnableBankingSession(sessionId ?? Required(root, "session_id"), accounts, validUntil);
    }

    internal static IReadOnlyList<EnableBankingBalance> ParseBalances(JsonElement root)
    {
        var result = new List<EnableBankingBalance>();
        if (!root.TryGetProperty("balances", out var list) || list.ValueKind != JsonValueKind.Array)
            return result;
        foreach (var b in list.EnumerateArray())
        {
            if (ParseAmountElement(b, "balance_amount") is not { } amount)
                continue;
            result.Add(new EnableBankingBalance(OptionalString(b, "balance_type") ?? string.Empty, amount.Amount, amount.Currency));
        }
        return result;
    }

    internal static IReadOnlyList<EnableBankingTransaction> ParseTransactions(JsonElement root)
    {
        var result = new List<EnableBankingTransaction>();
        if (!root.TryGetProperty("transactions", out var list) || list.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var t in list.EnumerateArray())
        {
            if (ParseAmountElement(t, "transaction_amount") is not { } amount)
                continue;
            var booking = ParseDate(t, "booking_date") ?? ParseDate(t, "value_date") ?? ParseDate(t, "transaction_date");
            if (booking is null)
                continue;

            var isDebit = string.Equals(OptionalString(t, "credit_debit_indicator"), "DBIT", StringComparison.OrdinalIgnoreCase);
            // The counterparty of a card payment is its creditor (the merchant); of a repayment, its debtor.
            var party = OptionalString(t.TryGetProperty(isDebit ? "creditor" : "debtor", out var p) && p.ValueKind == JsonValueKind.Object ? p : default, "name");

            var remittance = t.TryGetProperty("remittance_information", out var r) && r.ValueKind == JsonValueKind.Array
                ? string.Join(' ', r.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()))
                : string.Empty;

            string? code = t.TryGetProperty("bank_transaction_code", out var bc) && bc.ValueKind == JsonValueKind.Object
                ? OptionalString(bc, "code") : null;

            int? mcc = t.TryGetProperty("merchant_category_code", out var m)
                && m.ValueKind == JsonValueKind.String && int.TryParse(m.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var code4)
                ? code4 : null;

            result.Add(new EnableBankingTransaction(
                EntryReference: OptionalString(t, "entry_reference"),
                BookingDate: booking.Value,
                ValueDate: ParseDate(t, "value_date"),
                Amount: Math.Abs(amount.Amount),
                Currency: amount.Currency,
                IsDebit: isDebit,
                CounterpartyName: party,
                Remittance: remittance,
                BankTransactionCode: code,
                MerchantCategoryCode: mcc));
        }
        return result;
    }

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.IsConfigured)
            throw new EnableBankingException("ENABLEBANKING_NOT_CONFIGURED", "Enable Banking is not configured.", 503);

        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateJwt(o, time.GetUtcNow()));
        if (body is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await httpClientFactory.CreateClient(ClientName).SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new EnableBankingException("ENABLEBANKING_UNAVAILABLE", $"Enable Banking could not be reached: {ex.Message}", 503);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                // Only the body's error code is kept, as the exception's code. The body stays out of the message,
                // which reaches logs, sync job rows and the error tracker: a plain-text or HTML body matches no
                // scrub rule.
                throw new EnableBankingException(
                    ErrorCodeOf(text) ?? $"ENABLEBANKING_HTTP_{(int)response.StatusCode}",
                    $"Enable Banking answered {(int)response.StatusCode} on {method} {RouteTemplate(path)}.",
                    (int)response.StatusCode)
                {
                    RetryAfter = response.StatusCode == HttpStatusCode.TooManyRequests ? response.Headers.RetryAfter?.Delta : null,
                };
            }

            try
            {
                return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
            }
            catch (JsonException)
            {
                throw new EnableBankingException("ENABLEBANKING_PARSE_ERROR", "Enable Banking answered with unreadable JSON.", 502);
            }
        }
    }

    /// <summary>
    /// The request path with its session id and account uid replaced by placeholders: the session id is the stored
    /// credential, and an error message reaches logs and sync job rows.
    /// </summary>
    internal static string RouteTemplate(string path)
    {
        var segments = path.Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length >= 2)
            segments[1] = segments[0] == "sessions" ? "{sessionId}" : "{uid}";
        return "/" + string.Join('/', segments);
    }

    internal static string CreateJwt(EnableBankingOptions o, DateTimeOffset now)
    {
        var header = JsonSerializer.SerializeToUtf8Bytes(new { typ = "JWT", alg = "RS256", kid = o.ApplicationId });
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = "enablebanking.com",
            aud = "api.enablebanking.com",
            iat = now.ToUnixTimeSeconds(),
            exp = now.ToUnixTimeSeconds() + JwtLifetimeSeconds,
        });
        var signingInput = $"{Base64Url(header)}.{Base64Url(payload)}";
        using var rsa = RSA.Create();
        // An env file holds one line per variable, so the key may arrive with its line breaks written as \n.
        rsa.ImportFromPem(o.PrivateKeyPem.Replace("\\n", "\n", StringComparison.Ordinal));
        var signature = rsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{signingInput}.{Base64Url(signature)}";
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? ErrorCodeOf(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return OptionalString(doc.RootElement, "error") is { } e ? $"ENABLEBANKING_{e.ToUpperInvariant()}" : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Required(JsonElement e, string name) =>
        OptionalString(e, name) ?? throw new EnableBankingException(
            "ENABLEBANKING_PARSE_ERROR", $"Enable Banking's answer lacked '{name}'.", 502);

    private static string? OptionalString(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static DateOnly? ParseDate(JsonElement e, string name) =>
        OptionalString(e, name) is { } s && DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static decimal? ParseAmount(JsonElement e, string name) => ParseAmountElement(e, name)?.Amount;

    private static (decimal Amount, string Currency)? ParseAmountElement(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var a) || a.ValueKind != JsonValueKind.Object)
            return null;
        return OptionalString(a, "amount") is { } s
            && decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? (amount, OptionalString(a, "currency") ?? "EUR")
            : null;
    }
}
