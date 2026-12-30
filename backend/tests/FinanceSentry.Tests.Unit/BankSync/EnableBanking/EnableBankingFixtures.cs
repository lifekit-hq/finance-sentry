namespace FinanceSentry.Tests.Unit.BankSync.EnableBanking;

using System.Security.Cryptography;
using FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;
using Microsoft.Extensions.Options;
using Moq;

/// <summary>Enable Banking readings that several test classes feed in.</summary>
internal static class EnableBankingFixtures
{
    /// <summary>
    /// The account identification hash in Enable Banking's own API example (enablebanking.com/accounts-api): a base64
    /// field path, a dot and a base64 SHA-256, 97 characters.
    /// </summary>
    public const string DocumentedIdentificationHash =
        "WwpbCiJhY2NvdW50IiwKImFjY291bnRfaWQiLAoiaWJhbiIKXQpd.E8GzhnnsFC7K+4e3YMYYKpyM83Zx6toXrjgcvPP/Lqc=";

    /// <summary>
    /// The id an account with <see cref="DocumentedIdentificationHash"/> is stored under: its SHA-256 as lowercase hex,
    /// worked out with <c>sha256sum</c>. <see cref="EnableBankingAccountIdTests"/> owns it.
    /// </summary>
    public const string DocumentedHashStoredId = "1a732b875a4bcd952958d59ed3fbd41e8553252a4556d934d47e9725f22273b6";

    /// <summary>The real client, configured with a fresh signing key, answering through <paramref name="handler"/>.</summary>
    public static EnableBankingHttpClient Client(HttpMessageHandler handler)
    {
        using var rsa = RSA.Create(2048);
        var options = new EnableBankingOptions { ApplicationId = "app-1", PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem() };
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(EnableBankingHttpClient.ClientName))
            .Returns(() => new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.enablebanking.com") });
        return new EnableBankingHttpClient(factory.Object, Options.Create(options), TimeProvider.System);
    }
}
