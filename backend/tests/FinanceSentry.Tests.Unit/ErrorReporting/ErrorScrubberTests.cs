namespace FinanceSentry.Tests.Unit.ErrorReporting;

using FinanceSentry.Infrastructure.ErrorReporting;
using FluentAssertions;
using Sentry;
using Sentry.Protocol;
using Xunit;

/// <summary>
/// The ask for error reports with "no amounts or account numbers in it": amounts, account and card numbers, IBANs,
/// tokens and provider response bodies are removed from an event and its breadcrumbs before they are sent.
/// The inputs are messages and values shaped like the ones the api's sync and provider code writes.
/// </summary>
public class ErrorScrubberTests
{
    private const string Iban = "IE29 AIBK 9311 5212 3456 78";
    private const string Card = "4111 1111 1111 1111";

    [Theory]
    [InlineData("Balance mismatch: expected 1,234.56 but the provider returned 1234.50", "1,234.56", "1234.50")]
    [InlineData("Transfer of €2.500,00 to the savings account was rejected", "2.500,00", "€")]
    [InlineData("Order for 0.0415 BTC at 61250.75 USD failed", "0.0415", "61250.75")]
    public void An_amount_is_removed_from_a_message(string message, string first, string second)
    {
        var scrubbed = ErrorScrubber.Scrub(message)!;

        scrubbed.Should().NotContain(first).And.NotContain(second);
    }

    [Fact]
    public void An_iban_is_removed_with_its_spaces()
    {
        var scrubbed = ErrorScrubber.Scrub($"Cannot match transaction to {Iban} in the ledger")!;

        scrubbed.Should().Be("Cannot match transaction to [removed] in the ledger");
    }

    [Fact]
    public void A_card_number_and_an_account_number_are_removed()
    {
        var scrubbed = ErrorScrubber.Scrub($"Card {Card} declined; account 31152123 sort code 93-11-52")!;

        scrubbed.Should().NotContain("4111").And.NotContain("31152123").And.NotContain("93-11-52");
    }

    [Theory]
    [InlineData("Refresh failed: access_token=" + "ya29.a0AfH6SMBx7Qk")]
    [InlineData("Call failed with Authorization: Bearer abcDEF123456")]
    [InlineData("Rejected eyJhbGciOiJIUzI1NiJ9." + "eyJzdWIiOiIxMjM0NTY3ODkwIn0." + "dBjftJeZ4CVPmB92K27uhbUJU1p1r")]
    [InlineData("Key AbCdEfGhIjKlMnOpQrStUvWxYz0123456789 was refused")]
    public void A_token_is_removed(string message)
    {
        var scrubbed = ErrorScrubber.Scrub(message)!;

        scrubbed.Should().Contain(ErrorScrubber.Removed);
        scrubbed.Should().NotContain("ya29").And.NotContain("abcDEF123456").And.NotContain("eyJ").And.NotContain("AbCdEf");
    }

    [Fact]
    public void A_provider_response_body_is_removed_to_the_end_of_the_message()
    {
        const string message = "TrueLayer returned 500 for /data/v1/accounts: {\"results\":[{\"account_number\":{\"iban\":\"IE29AIBK93115212345678\"}}]}";

        var scrubbed = ErrorScrubber.Scrub(message)!;

        scrubbed.Should().Be("TrueLayer returned 500 for /data/v1/accounts: [removed]");
    }

    [Fact]
    public void Text_that_holds_none_of_these_is_kept()
    {
        const string message = "Sync failed for account 0f6c7f1e-52c1-4a1c-9d3e-5a1c7bb0a0aa: errorCode=PROVIDER_TIMEOUT, attempt=2";

        ErrorScrubber.Scrub(message).Should().Be(message);
    }

    [Fact]
    public void An_event_is_scrubbed_in_its_message_exception_extra_tags_and_request()
    {
        var evt = new SentryEvent(new InvalidOperationException($"Balance 1,234.56 for {Iban} is wrong"))
        {
            Message = new SentryMessage { Message = "Sync failed for {Iban} with {Amount}", Formatted = $"Sync failed for {Iban} with 99.90", Params = [Iban, 99.90m] },
        };
        evt.SentryExceptions = [new SentryException { Type = "System.InvalidOperationException", Value = $"Balance 1,234.56 for {Iban} is wrong" }];
        evt.SetExtra("Amount", 99.90m);
        evt.SetExtra("AccountId", Guid.Parse("0f6c7f1e-52c1-4a1c-9d3e-5a1c7bb0a0aa"));
        evt.SetExtra("ResponseBody", "{\"balance\":12.5}");
        evt.SetTag("provider", "truelayer");
        evt.Request = new SentryRequest { Url = "https://finance.example/api/v1/accounts?iban=IE29AIBK93115212345678", QueryString = "iban=IE29AIBK93115212345678", Data = "{\"amount\":5}" };
        evt.Request.Headers["Authorization"] = "Bearer abc";
        evt.Request.Env["REMOTE_ADDR"] = "203.0.113.7";

        var scrubbed = ErrorScrubber.Scrub(evt);

        scrubbed.Message!.Formatted.Should().Be("Sync failed for [removed] with [removed]");
        scrubbed.Message.Params.Should().BeNull();
        scrubbed.SentryExceptions!.Single().Type.Should().Be("System.InvalidOperationException");
        scrubbed.SentryExceptions!.Single().Value.Should().Be("Balance [removed] for [removed] is wrong");
        scrubbed.Extra["Amount"].Should().Be(ErrorScrubber.Removed);
        scrubbed.Extra["ResponseBody"].Should().Be(ErrorScrubber.Removed);
        scrubbed.Extra["AccountId"].Should().Be(Guid.Parse("0f6c7f1e-52c1-4a1c-9d3e-5a1c7bb0a0aa"));
        scrubbed.Tags["provider"].Should().Be("truelayer");
        scrubbed.Request!.Url.Should().Be("https://finance.example/api/v1/accounts");
        scrubbed.Request.QueryString.Should().BeNull();
        scrubbed.Request.Data.Should().BeNull();
        scrubbed.Request.Headers.Should().BeEmpty();
        scrubbed.Request.Env.Should().BeEmpty();
    }

    [Fact]
    public void A_breadcrumb_is_scrubbed_in_its_message_and_data()
    {
        var crumb = new Breadcrumb(
            $"Fetched balance 1,234.56 for {Iban}",
            "default",
            new Dictionary<string, string> { ["Balance"] = "1234.56", ["Provider"] = "truelayer" },
            "Sync",
            BreadcrumbLevel.Info);

        var scrubbed = ErrorScrubber.Scrub(crumb)!;

        scrubbed.Message.Should().Be("Fetched balance [removed] for [removed]");
        scrubbed.Data!["Balance"].Should().Be(ErrorScrubber.Removed);
        scrubbed.Data["Provider"].Should().Be("truelayer");
        scrubbed.Category.Should().Be("Sync");
        scrubbed.Level.Should().Be(BreadcrumbLevel.Info);
    }
}
