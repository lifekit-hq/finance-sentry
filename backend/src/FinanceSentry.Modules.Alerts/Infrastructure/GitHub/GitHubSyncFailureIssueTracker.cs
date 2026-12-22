namespace FinanceSentry.Modules.Alerts.Infrastructure.GitHub;

using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using FinanceSentry.Modules.Alerts.Domain.Ports;
using Microsoft.Extensions.Options;

/// <summary>
/// GitHub issues over the REST API. Open issues are listed, not searched, because the search index lags by up to a
/// minute; the listing lags too, by seconds (a repeat two seconds after an issue was opened did not see it), so a miss
/// here does not prove there is no issue. <see cref="Application.SyncFailures.SyncFailureFilings"/> covers that window.
/// </summary>
public sealed class GitHubSyncFailureIssueTracker(HttpClient http, IOptionsMonitor<SyncFailureIssueOptions> options)
    : ISyncFailureIssueTracker
{
    private const int PageSize = 100;

    private string Repo => $"repos/{options.CurrentValue.Repository}";

    public async Task<TrackedIssue?> FindOpenAsync(string marker, CancellationToken ct = default)
    {
        var self = await http.GetFromJsonAsync<Account>("user", ct)
            ?? throw new InvalidOperationException("GitHub named no account for the issues token.");
        var path = $"{Repo}/issues?state=open&creator={Uri.EscapeDataString(self.Login)}";
        var issue = await FirstAsync<Issue>(path, i => i.Body?.Contains(marker, StringComparison.Ordinal) == true, ct);
        return issue is null ? null : new TrackedIssue(issue.Number, issue.Body!);
    }

    public async Task OpenAsync(string title, string body, string label, CancellationToken ct = default) =>
        await PostAsync($"{Repo}/issues", new { title, body, labels = new[] { label } }, ct);

    public async Task<bool> HasCommentAsync(int number, string marker, CancellationToken ct = default) =>
        await FirstAsync<Issue>(
            $"{Repo}/issues/{number}/comments?", c => c.Body?.Contains(marker, StringComparison.Ordinal) == true, ct) is not null;

    public async Task CommentAsync(int number, string body, CancellationToken ct = default) =>
        await PostAsync($"{Repo}/issues/{number}/comments", new { body }, ct);

    private async Task<T?> FirstAsync<T>(string path, Func<T, bool> matches, CancellationToken ct)
        where T : class
    {
        for (var page = 1; ; page++)
        {
            var items = await http.GetFromJsonAsync<List<T>>($"{path}&per_page={PageSize}&page={page}", ct) ?? [];
            var found = items.FirstOrDefault(matches);
            if (found is not null || items.Count < PageSize)
                return found;
        }
    }

    private async Task PostAsync(string path, object payload, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(path, payload, ct);
        response.EnsureSuccessStatusCode();
    }

    private sealed record Account([property: JsonPropertyName("login")] string Login);

    private sealed record Issue(
        [property: JsonPropertyName("number")] int Number,
        [property: JsonPropertyName("body")] string? Body);
}
