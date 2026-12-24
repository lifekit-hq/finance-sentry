namespace FinanceSentry.Tests.Unit.Alerts;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;

/// <summary>
/// The part of GitHub's issues REST API the sync-failure report uses, held in memory: the token's account, open issues
/// by creator, and their comments, with GitHub's own paging and field names.
/// </summary>
internal sealed class FakeGitHubIssues : HttpMessageHandler
{
    public const string TokenAccount = "owner-account";

    private readonly Channel<string> _answered = Channel.CreateUnbounded<string>();

    public List<FakeIssue> Issues { get; } = [];

    /// <summary>Every request body sent, as it went over the wire.</summary>
    public List<string> Sent { get; } = [];

    public bool Refusing { get; set; }

    /// <summary>Refuses only writes: reads answer, as in an outage that begins after the listing was read.</summary>
    public bool RefusingPosts { get; set; }

    /// <summary>
    /// As on the real API: an issue opened while this is set is missing from the open-issues listing until
    /// <see cref="Settle"/>, though it can be commented on at once.
    /// </summary>
    public bool ListingLags { get; set; }

    public void Settle() => Issues.ForEach(i => i.Listed = true);

    /// <summary>
    /// Waits until a request matching <paramref name="request"/> (<c>"POST /repos/example/app/issues"</c>) has been answered,
    /// for work the test does not call itself, such as a scan on a timer. Fails after 30 seconds.
    /// </summary>
    public async Task WaitForAsync(string request)
    {
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (await _answered.Reader.ReadAsync(bound.Token) != request)
        {
        }
    }

    public sealed record FakeIssue(string Title, string Body, string[] Labels, string Creator)
    {
        public List<string> Comments { get; } = [];

        public bool Listed { get; set; } = true;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await AnswerAsync(request, cancellationToken);
        _answered.Writer.TryWrite($"{request.Method} {request.RequestUri!.AbsolutePath}");
        return response;
    }

    private async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Refusing)
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        var path = request.RequestUri!.AbsolutePath;
        var query = request.RequestUri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);

        if (request.Method == HttpMethod.Post)
        {
            if (RefusingPosts)
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

            var sent = await request.Content!.ReadAsStringAsync(cancellationToken);
            Sent.Add(sent);
            using var json = JsonDocument.Parse(sent);
            var body = json.RootElement.GetProperty("body").GetString()!;
            if (path == "/repos/example/app/issues")
            {
                Issues.Add(new FakeIssue(
                    json.RootElement.GetProperty("title").GetString()!,
                    body,
                    [.. json.RootElement.GetProperty("labels").EnumerateArray().Select(l => l.GetString()!)],
                    TokenAccount) { Listed = !ListingLags });
            }
            else
            {
                Issues[Number(path) - 1].Comments.Add(body);
            }

            return new HttpResponseMessage(HttpStatusCode.Created);
        }

        if (path == "/user")
            return Json(new { login = TokenAccount });

        var page = int.Parse(query["page"]);
        var size = int.Parse(query["per_page"]);
        var items = path == "/repos/example/app/issues"
            ? Issues.Select((i, n) => (Issue: i, Number: n + 1))
                .Where(i => i.Issue.Listed && i.Issue.Creator == query["creator"])
                .Select(i => (object)new { number = i.Number, body = i.Issue.Body })
            : Issues[Number(path) - 1].Comments.Select((c, n) => (object)new { number = n + 1, body = c });
        return Json(items.Skip((page - 1) * size).Take(size).ToList());
    }

    // /repos/{owner}/{name}/issues/{number}/comments
    private static int Number(string path) => int.Parse(path.Split('/')[5]);

    private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
}
