namespace FinanceSentry.Tests.Unit.Alerts;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Connections;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using FinanceSentry.Modules.Alerts.Infrastructure;
using FinanceSentry.Modules.Alerts.Infrastructure.GitHub;
using FinanceSentry.Modules.Alerts.Infrastructure.Jobs;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.Monobank;
using FinanceSentry.Tests.Unit.Connections;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// A sync that fails past retrying files one issue per account and failure class, comments on the open one after that, and
/// publishes no secret or account number (#1630). Attempts go through the real recorder and policy; the queued job runs
/// against an in-memory GitHub.
/// </summary>
public class SyncFailureIssueTests
{
    private static readonly DateTimeOffset Dec1 = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
    private readonly Guid _user = Guid.NewGuid();
    private readonly FakeTimeProvider _time = new(Dec1);
    private readonly FakeGitHubIssues _github = new();
    private readonly SyncFailureFilings _filings = new();
    private readonly SyncFailureIssueOptions _options = new() { Token = "test-token", Repository = "example/app" };
    private readonly Queue<SyncFailureReport> _queued = new();
    private readonly ServiceProvider _sp;
    private readonly SyncFailureReporter _reporter;
    private readonly ConnectionHealthShadowRecorder _recorder;
    private readonly Dictionary<Guid, ConnectionHealth> _health = [];

    public SyncFailureIssueTests()
    {
        var db = Guid.NewGuid().ToString("N");
        var jobs = new Mock<IBackgroundJobClient>();
        jobs.Setup(j => j.Create(It.IsAny<Job>(), It.IsAny<IState>()))
            .Callback((Job job, IState _) => _queued.Enqueue((SyncFailureReport)job.Args[0]))
            .Returns("1");
        var services = new ServiceCollection();
        services.AddDbContext<AlertsDbContext>(o => o.UseInMemoryDatabase(db));
        services.AddSingleton(Mock.Of<ICurrentUser>());
        services.AddSingleton(jobs.Object);
        _sp = services.BuildServiceProvider();
        _reporter = new SyncFailureReporter(
            Mock.Of<IOptionsMonitor<SyncFailureIssueOptions>>(m => m.CurrentValue == _options),
            _sp.GetRequiredService<IServiceScopeFactory>());
        _recorder = new ConnectionHealthShadowRecorder(
            HealthOptions.Monitor(new ConnectionHealthOptions()),
            ShadowRecorders.SourceOptions(),
            _time,
            NullLogger<ConnectionHealthShadowRecorder>.Instance,
            [new SyncDayRecorder(_sp.GetRequiredService<IServiceScopeFactory>())],
            [_reporter]);
    }

    private ConnectionHealthSubject Subject(Guid id) => new("binance", "ExchangeCredential", id, _user);

    private ConnectionHealth Health(Guid id) => _health.GetValueOrDefault(id) ?? new ConnectionHealth();

    private Task Store(Guid id, ConnectionHealth health)
    {
        _health[id] = health;
        return Task.CompletedTask;
    }

    private Task Success(Guid id) => _recorder.RecordSuccessAsync(Subject(id), Health(id), (h, _) => Store(id, h));

    private Task Fail(Guid id, ProviderFailure failure) =>
        _recorder.RecordFailureAsync(Subject(id), Health(id), failure, (h, _) => Store(id, h));

    /// <summary>Failures an hour apart: the third is two hours after the first, which the policy calls Failing.</summary>
    private async Task FailHourly(Guid id, int times, string code = "HTTP_503")
    {
        for (var i = 0; i < times; i++)
        {
            await Fail(id, ProviderFailure.Transient(code));
            _time.Advance(TimeSpan.FromHours(1));
        }
    }

    private async Task RunJobs()
    {
        while (_queued.TryDequeue(out var report))
            await File(report);
    }

    private async Task File(SyncFailureReport report)
    {
        using var http = new HttpClient(_github, disposeHandler: false) { BaseAddress = new Uri("https://api.github.test/") };
        await using var scope = _sp.CreateAsyncScope();
        var service = new SyncFailureIssueService(
            new DeduplicatedIssueFiler(
                new GitHubSyncFailureIssueTracker(http, Mock.Of<IOptionsMonitor<SyncFailureIssueOptions>>(m => m.CurrentValue == _options)),
                _filings,
                _time),
            new SyncStreakReader(scope.ServiceProvider.GetRequiredService<AlertsDbContext>()),
            _time);
        await new SyncFailureIssueJob(service).ExecuteAsync(report, CancellationToken.None);
    }

    [Fact]
    public async Task FailingPastRetries_OpensOneIssue_WithErrorKindAndStreak()
    {
        var account = Guid.Parse("0b9f6a3e-1111-4222-8333-944455556666");
        await Success(account);
        _time.Advance(TimeSpan.FromDays(1));
        await Success(account);
        _time.Advance(TimeSpan.FromHours(1));

        await FailHourly(account, 2);
        await RunJobs();
        _github.Issues.Should().BeEmpty("two failures are still retries");

        await FailHourly(account, 4);
        await RunJobs();

        var issue = _github.Issues.Should().ContainSingle().Subject;
        issue.Title.Should().Be("Sync failing: binance ExchangeCredential 0b9f6a3e (Transient)");
        issue.Labels.Should().Equal("sync-failure");
        issue.Body.Should()
            .Contain("- Account kind: `ExchangeCredential`")
            .And.Contain("- Error: Transient, code `HTTP_503`")
            .And.Contain("- State: Failing after 3 failures in a row, since 2026-12-02 04:00 UTC")
            .And.Contain("- Sync streak: 2 days now, 2 at longest, tracked since 2026-12-01");
        issue.Comments.Should().BeEmpty();
    }

    [Fact]
    public async Task FailingAgainAfterRecovery_CommentsOnTheOpenIssue()
    {
        var account = Guid.NewGuid();
        await FailHourly(account, 3);
        await RunJobs();

        await Success(account);
        await FailHourly(account, 3);
        await RunJobs();

        _github.Issues.Should().ContainSingle().Which.Comments.Should().ContainSingle()
            .Which.Should().Contain("The same sync is failing.");
    }

    [Fact]
    public async Task ARetriedJob_WritesNothingTwice()
    {
        var account = Guid.NewGuid();
        await FailHourly(account, 3);
        var first = _queued.Dequeue();
        await File(first);
        await File(first);

        await Success(account);
        await FailHourly(account, 3);
        var second = _queued.Dequeue();
        await File(second);
        await File(second);

        _github.Issues.Should().ContainSingle().Which.Comments.Should().ContainSingle();
    }

    [Fact]
    public async Task AnotherFailureClass_AndAnotherAccount_GetTheirOwnIssues()
    {
        var account = Guid.NewGuid();
        await FailHourly(account, 3);
        await Fail(account, ProviderFailure.CredentialDefinitive("-2015"));
        _time.Advance(TimeSpan.FromHours(1));
        await Fail(account, ProviderFailure.CredentialDefinitive("-2015"));
        await FailHourly(Guid.NewGuid(), 3);
        await RunJobs();

        _github.Issues.Should().HaveCount(3);
    }

    [Fact]
    public async Task ARejectedKey_OpensNoIssueOnOneRequest_OnlyOnceTheNextAttemptIsRejectedToo()
    {
        // The owner's ask: one failed request is never reported, a rejected key included.
        var account = Guid.NewGuid();
        await Fail(account, ProviderFailure.CredentialDefinitive("-2015"));
        await RunJobs();
        _github.Issues.Should().BeEmpty();

        _time.Advance(TimeSpan.FromHours(1));
        await Fail(account, ProviderFailure.CredentialDefinitive("-2015"));
        await RunJobs();

        _github.Issues.Should().ContainSingle().Which.Title.Should().EndWith("(Credential)");
    }

    [Fact]
    public async Task AnIssueSomeoneElseOpened_DoesNotSilenceTheReport()
    {
        var account = Guid.NewGuid();
        _github.Issues.Add(new FakeGitHubIssues.FakeIssue(
            "copied", $"<!-- sync-failure:binance:ExchangeCredential:{account:D}:Transient -->", [], "stranger"));

        await FailHourly(account, 3);
        await RunJobs();

        _github.Issues.Should().HaveCount(2);
        _github.Issues[0].Comments.Should().BeEmpty();
    }

    [Theory]
    [InlineData("UA213223130000026007233566001")]
    [InlineData("26007233566001")]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("account 26007233566001 rejected")]
    [InlineData("uN3xT-token/with+symbols==")]
    public async Task ACodeWithLongNumbersOrOddCharacters_IsWithheld(string code)
    {
        var account = Guid.NewGuid();
        await FailHourly(account, 3, code);

        _queued.Peek().Code.Should().Be("withheld", "the queued job is stored, so it must not hold the value either");
        await RunJobs();

        _github.Issues.Should().ContainSingle().Which.Body.Should().Contain("code `withheld`");
        _github.Sent.Should().ContainSingle().Which.Should().NotContain(code);
    }

    [Fact]
    public async Task OneBrokenBankSignIn_IsReportedByTheConnection_NotByEachAccount()
    {
        var credential = new MonobankCredential(_user, [1], [1], [1], 1);
        var stored = new ConnectionHealth();
        var credentials = new Mock<IMonobankCredentialRepository>();
        ConnectionHealthStores.Back(credentials, credential.Id, () => stored, h => stored = h);
        var health = BankConnectionHealths.Create(
            Mock.Of<IBankAccountRepository>(), credentials.Object, Mock.Of<ITrueLayerConnectionRepository>(),
            Mock.Of<IAlertGeneratorService>(), Mock.Of<IUserAlertPreferencesReader>(), _time, reporter: _reporter);
        BankAccount Account() => new()
        {
            UserId = _user, Provider = "monobank", MonobankCredentialId = credential.Id, BankName = "Monobank",
        };
        BankAccount[] accounts = [Account(), Account(), Account()];

        for (var hour = 0; hour < 4; hour++)
        {
            foreach (var account in accounts)
                await health.RecordSyncFailureAsync(account, new MonobankException("MONOBANK_UNAVAILABLE", "down", 503), false);
            _time.Advance(TimeSpan.FromHours(1));
        }

        _queued.Should().ContainSingle().Which.Kind.Should().Be(nameof(MonobankCredential));
    }

    [Fact]
    public async Task WithoutAToken_NothingIsQueued()
    {
        _options.Token = string.Empty;

        await FailHourly(Guid.NewGuid(), 4);

        _queued.Should().BeEmpty();
    }

    [Fact]
    public async Task ARefusingTracker_FailsTheJob_SoItIsRetried()
    {
        await FailHourly(Guid.NewGuid(), 3);
        var report = _queued.Dequeue();
        _github.Refusing = true;

        await FluentActions.Invoking(() => File(report)).Should().ThrowAsync<HttpRequestException>();

        _github.Refusing = false;
        await File(report);
        _github.Issues.Should().ContainSingle();
    }

    // Found filing a real test issue: a repeat two seconds after the first opened a second issue, because GitHub's
    // open-issues listing did not show the first yet.
    [Fact]
    public async Task ARepeatInsideTheListingLag_OpensNoSecondIssue_AndFindsTheIssueOnceItIsListed()
    {
        _github.ListingLags = true;
        await FailHourly(Guid.NewGuid(), 3);
        var report = _queued.Dequeue();
        await File(report);

        await FluentActions.Invoking(() => File(report)).Should().ThrowAsync<InvalidOperationException>();
        _github.Issues.Should().ContainSingle();

        _github.Settle();
        await File(report);
        _github.Issues.Should().ContainSingle().Which.Comments.Should().BeEmpty();
    }

    [Fact]
    public async Task AnIssueNeverListedAfterTheLagWindow_IsOpenedAgain()
    {
        _github.ListingLags = true;
        await FailHourly(Guid.NewGuid(), 3);
        var report = _queued.Dequeue();
        await File(report);

        _time.Advance(SyncFailureFilings.ListingLag + TimeSpan.FromMinutes(1));
        await File(report);

        _github.Issues.Should().HaveCount(2, "an issue that is still unlisted after the window was closed or never opened");
    }

    // A refused write may still have created the issue (the answer can be lost), so the first retry must not file
    // while the listing could be missing it; only the first retry after the window files again.
    [Fact]
    public async Task ARefusedWrite_IsNotFiledAgainInsideTheWindow_ButIsAfterIt()
    {
        await FailHourly(Guid.NewGuid(), 3);
        var report = _queued.Dequeue();
        _github.RefusingPosts = true;
        await FluentActions.Invoking(() => File(report)).Should().ThrowAsync<HttpRequestException>();

        _github.RefusingPosts = false;
        await FluentActions.Invoking(() => File(report)).Should().ThrowAsync<InvalidOperationException>();
        _github.Sent.Should().BeEmpty();

        _time.Advance(SyncFailureFilings.ListingLag + TimeSpan.FromMinutes(1));
        await File(report);
        _github.Issues.Should().ContainSingle();
    }
}
