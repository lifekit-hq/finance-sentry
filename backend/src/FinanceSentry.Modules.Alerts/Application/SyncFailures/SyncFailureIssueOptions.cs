namespace FinanceSentry.Modules.Alerts.Application.SyncFailures;

/// <summary>Where a failing sync or data source is filed as an issue, bound from <c>SyncFailureIssues</c>. Off without a token and a repository.</summary>
public sealed class SyncFailureIssueOptions
{
    public const string SectionName = "SyncFailureIssues";

    /// <summary>A GitHub token allowed to read and write issues of <see cref="Repository"/>. A secret.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>The repository as <c>owner/name</c>.</summary>
    public string Repository { get; set; } = string.Empty;

    /// <summary>The GitHub REST API's base address.</summary>
    public string ApiBaseUrl { get; set; } = "https://api.github.com/";

    public bool Enabled => !string.IsNullOrWhiteSpace(Token) && !string.IsNullOrWhiteSpace(Repository);
}
