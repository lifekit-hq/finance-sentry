namespace FinanceSentry.Tests.Unit.BankSync.EnableBanking;

using System.Net;
using System.Security.Cryptography;
using System.Text;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

/// <summary>
/// Intent (FIS-26 card-feed, approved plan: "paged transactions"): the card's booked rows are read page by page
/// through the continuation key, and reading stops when the bank sends no key.
/// </summary>
public class EnableBankingPagingTests
{
    private const string FirstPage = """
        { "continuation_key": "page-2/key",
          "transactions": [ { "entry_reference": "e1", "booking_date": "2026-12-20",
            "transaction_amount": { "amount": "12.40", "currency": "EUR" }, "credit_debit_indicator": "DBIT",
            "creditor": { "name": "Lidl" }, "remittance_information": ["Lidl Dublin"],
            "bank_transaction_code": { "code": "CARD_PAYMENT" }, "status": "BOOK" } ] }
        """;

    private const string LastPage = """
        { "continuation_key": null,
          "transactions": [ { "entry_reference": "e2", "booking_date": "2026-12-21",
            "transaction_amount": { "amount": "200.00", "currency": "EUR" }, "credit_debit_indicator": "CRDT",
            "remittance_information": ["To EUR"], "bank_transaction_code": { "code": "TRANSFER" }, "status": "BOOK" } ] }
        """;

    [Fact]
    public async Task GetTransactionsAsync_FollowsTheContinuationKeyAndStopsWhenItIsEmpty()
    {
        var handler = new PagesHandler(FirstPage, LastPage);
        var client = BuildClient(handler);

        var rows = await client.GetTransactionsAsync("uid-card-1", new DateOnly(2026, 8, 29));

        Assert.Equal(["e1", "e2"], rows.Select(r => r.EntryReference!).ToArray());
        Assert.Equal(2, handler.Requests.Count);
        Assert.DoesNotContain("continuation_key", handler.Requests[0]);
        Assert.Contains("continuation_key=page-2%2Fkey", handler.Requests[1]);
    }

    private static EnableBankingHttpClient BuildClient(HttpMessageHandler handler)
    {
        using var rsa = RSA.Create(2048);
        var options = new EnableBankingOptions { ApplicationId = "app-1", PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem() };
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(EnableBankingHttpClient.ClientName))
            .Returns(() => new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.enablebanking.com") });
        return new EnableBankingHttpClient(factory.Object, Options.Create(options), TimeProvider.System);
    }

    private sealed class PagesHandler(params string[] pages) : HttpMessageHandler
    {
        private int _next;
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(pages[_next++], Encoding.UTF8, "application/json"),
            });
        }
    }
}
