namespace FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking;

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

/// <summary>
/// The <c>EnableBanking</c> configuration section. The integration is optional: with no application id and key the host
/// still starts and the client reports "not configured" on first use. The application id and the RSA private key come
/// together, because every API call is a JWT the key signs.
/// </summary>
public sealed class EnableBankingOptions
{
    public const string SectionName = "EnableBanking";

    /// <summary>The application's id from the Enable Banking control panel; it is the JWT <c>kid</c>.</summary>
    public string ApplicationId { get; set; } = string.Empty;

    /// <summary>The application's RSA private key, PEM text (PKCS#8). Never logged.</summary>
    public string PrivateKeyPem { get; set; } = string.Empty;

    [Url]
    public string ApiBaseUrl { get; set; } = "https://api.enablebanking.com";

    [RegularExpression("^/.*", ErrorMessage = "EnableBanking:CallbackPath must start with '/'.")]
    public string CallbackPath { get; set; } = "/api/v1/accounts/enablebanking/callback";

    /// <summary>The bank the consent is asked from. Revolut is the one the card lives at.</summary>
    [Required]
    public string AspspName { get; set; } = "Revolut";

    [Required]
    public string AspspCountry { get; set; } = "IE";

    [Url]
    public string FrontendRedirectBase { get; set; } = "http://localhost:4200";

    /// <summary>Root key <c>PublicApiBaseUrl</c>, copied in at registration; not part of the section.</summary>
    [Url]
    public string PublicApiBaseUrl { get; set; } = "http://localhost:5001";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApplicationId) && !string.IsNullOrWhiteSpace(PrivateKeyPem);

    /// <summary>The address the bank sends the person back to; it must be registered on the application.</summary>
    public string RedirectUri => $"{PublicApiBaseUrl.TrimEnd('/')}{CallbackPath}";
}

/// <summary>An application id without a key (or the reverse) can never sign a call; refuse it at startup.</summary>
public sealed class EnableBankingOptionsValidator : IValidateOptions<EnableBankingOptions>
{
    public ValidateOptionsResult Validate(string? name, EnableBankingOptions options) =>
        string.IsNullOrWhiteSpace(options.ApplicationId) != string.IsNullOrWhiteSpace(options.PrivateKeyPem)
            ? ValidateOptionsResult.Fail("EnableBanking:ApplicationId and EnableBanking:PrivateKeyPem must be set together.")
            : ValidateOptionsResult.Success;
}
