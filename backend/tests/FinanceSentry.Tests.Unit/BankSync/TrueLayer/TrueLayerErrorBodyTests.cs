namespace FinanceSentry.Tests.Unit.BankSync.TrueLayer;

using System.Net;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;
using FinanceSentry.Tests.Unit.BankSync.Monobank;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

/// <summary>
/// Intent (privacy defect): TrueLayer's error body never enters the exception message, which reaches logs, sync job
/// rows and the error tracker, since no scrub rule can tell a plain-text or HTML body apart from the rest of a
/// message. What the body says about the consent still reaches the classifiers, as the exception's flags.
/// </summary>
public class TrueLayerErrorBodyTests
{
    // The /cards answer the deployed build sent to the error tracker.
    private const string NotSupported =
        """{"error_description":"Feature not supported by the provider","error":"endpoint_not_supported","error_details":{}}""";

    // TrueLayer's documented answer to a data call once the consent is gone.
    private const string AccessDenied =
        """{"error_description":"Access to a specific resource has been denied.","error":"access_denied","error_details":{}}""";

    private const string InvalidGrant = """{"error":"invalid_grant"}""";

    [Theory]
    [InlineData(Call.Token, HttpStatusCode.BadRequest, InvalidGrant, "TrueLayer token endpoint error (400).")]
    [InlineData(Call.Data, HttpStatusCode.NotImplemented, NotSupported, "TrueLayer API error (501) on /data/v1/accounts.")]
    [InlineData(Call.Delete, HttpStatusCode.Forbidden, AccessDenied, "TrueLayer delete-credentials error (403).")]
    public async Task Failure_KeepsOnlyTheStatusInTheMessage(Call call, HttpStatusCode status, string body, string expected)
    {
        var ex = await FailureAsync(call, status, body);

        ex.Message.Should().Be(expected);
        ex.StatusCode.Should().Be((int)status);
    }

    [Theory]
    [InlineData(Call.Token, HttpStatusCode.BadRequest, InvalidGrant, true, false, false)]
    [InlineData(Call.Data, HttpStatusCode.Forbidden, AccessDenied, false, false, true)]
    [InlineData(Call.Data, HttpStatusCode.Forbidden, "the consent has expired", false, true, false)]
    [InlineData(Call.Data, HttpStatusCode.Unauthorized, "access has been revoked", false, true, false)]
    [InlineData(Call.Data, HttpStatusCode.NotImplemented, NotSupported, false, false, false)]
    public async Task Failure_CarriesWhatTheBodySaysAboutTheConsent(
        Call call, HttpStatusCode status, string body, bool refreshRejected, bool consentEnded, bool accessDenied)
    {
        var ex = await FailureAsync(call, status, body);

        ex.RefreshRejected.Should().Be(refreshRejected);
        ex.ConsentEnded.Should().Be(consentEnded);
        ex.AccessDenied.Should().Be(accessDenied);
    }

    public enum Call { Token, Data, Delete }

    private static async Task<TrueLayerException> FailureAsync(Call call, HttpStatusCode status, string body)
    {
        var handler = new MonobankStubHttpHandler().Enqueue(status, body);
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(TrueLayerHttpClient.AuthClientName))
            .Returns(new HttpClient(handler) { BaseAddress = new Uri("https://auth.truelayer-sandbox.com") });
        factory.Setup(f => f.CreateClient(TrueLayerHttpClient.ApiClientName))
            .Returns(new HttpClient(handler) { BaseAddress = new Uri("https://api.truelayer-sandbox.com") });
        var client = new TrueLayerHttpClient(
            factory.Object,
            Options.Create(new TrueLayerOptions { ClientId = "sandbox-client", ClientSecret = "sandbox-secret" }),
            NullLogger<TrueLayerHttpClient>.Instance);

        Func<Task> act = call switch
        {
            Call.Token => () => client.RefreshAccessTokenAsync("refresh-token"),
            Call.Data => () => client.ListAccountsAsync("access-token"),
            _ => () => client.RevokeAccessAsync("access-token"),
        };
        return (await act.Should().ThrowAsync<TrueLayerException>()).Which;
    }
}
