namespace FinanceSentry.Tests.Unit.Alerts;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Infrastructure.Connections;
using FinanceSentry.Modules.Alerts.Application.SyncFailures;
using FinanceSentry.Modules.Alerts.Infrastructure;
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
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

/// <summary>
/// A sync that fails past retrying reports one tracker issue per account and failure class, adds an occurrence to it for each
/// later failure, makes no GitHub call, and sends no secret or account number (#1630, moved from GitHub issues to the shared
/// tracker). Attempts go through the real recorder and policy; the queued job runs against an in-memory tracker.
/// </summary>
public class SyncFailureIssueTests
{
    private static readonly DateTimeOffset Dec1 = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
    private readonly Guid _user = Guid.NewGuid();
    private readonly FakeTimeProvider _time = new(Dec1);
    private readonly RecordingTracker _tracker = new();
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
        _reporter = new SyncFailureReporter(_tracker, _sp.GetRequiredService<IServiceScopeFactory>());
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
        await using var scope = _sp.CreateAsyncScope();
        var service = new SyncFailureIssueService(
            _tracker, new SyncStreakReader(scope.ServiceProvider.GetRequiredService<AlertsDbContext>()), _time);
        await new SyncFailureIssueJob(service).ExecuteAsync(report, CancellationToken.None);
    }

    [Fact]
    public async Task FailingPastRetries_ReportsOneIssue_WithErrorKindAndStreak()
    {
        var account = Guid.Parse("0b9f6a3e-1111-4222-8333-944455556666");
        await Success(account);
        _time.Advance(TimeSpan.FromDays(1));
        await Success(account);
        _time.Advance(TimeSpan.FromHours(1));

        await FailHourly(account, 2);
        await RunJobs();
        _tracker.Events.Should().BeEmpty("two failures are still retries");

        await FailHourly(account, 4);
        await RunJobs();

        var issue = _tracker.Issues.Should().ContainSingle().Subject;
        issue.Title.Should().Be("Sync failing: binance ExchangeCredential 0b9f6a3e (Transient)");
        var evt = issue.Occurrences.Should().ContainSingle().Subject;
        evt.Fingerprint.Should().Be("sync-failure:binance:ExchangeCredential:0b9f6a3e-1111-4222-8333-944455556666:Transient");
        evt.Tags.Should().Contain("provider", "binance")
            .And.Contain("account_kind", "ExchangeCredential")
            .And.Contain("error_class", "Transient")
            .And.Contain("error_code", "HTTP_503");
        evt.Facts.Should().Contain("consecutive_failures", "3")
            .And.Contain("streak_current_days", "2")
            .And.Contain("streak_longest_days", "2");
    }

    [Fact]
    public async Task FailingAgainAfterRecovery_AddsAnOccurrenceToTheSameIssue()
    {
        var account = Guid.NewGuid();
        await FailHourly(account, 3);
        await RunJobs();

        await Success(account);
        await FailHourly(account, 3);
        await RunJobs();

        _tracker.Issues.Should().ContainSingle().Which.Occurrences.Should().HaveCount(2);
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

        _tracker.Issues.Should().HaveCount(3);
    }

    [Fact]
    public async Task ARejectedKey_ReportsNothingOnOneRequest_OnlyOnceTheNextAttemptIsRejectedToo()
    {
        // The owner's ask: one failed request is never reported, a rejected key included.
        var account = Guid.NewGuid();
        await Fail(account, ProviderFailure.CredentialDefinitive("-2015"));
        await RunJobs();
        _tracker.Events.Should().BeEmpty();

        _time.Advance(TimeSpan.FromHours(1));
        await Fail(account, ProviderFailure.CredentialDefinitive("-2015"));
        await RunJobs();

        _tracker.Issues.Should().ContainSingle().Which.Title.Should().EndWith("(Credential)");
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

        var evt = _tracker.Events.Should().ContainSingle().Subject;
        evt.Tags.Should().Contain("error_code", "withheld");
        evt.Tags.Values.Concat(evt.Facts.Values).Should().NotContain(v => v.Contains(code, StringComparison.Ordinal));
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
    public async Task WithoutATracker_NothingIsQueued()
    {
        _tracker.IsEnabled = false;

        await FailHourly(Guid.NewGuid(), 4);

        _queued.Should().BeEmpty();
    }
}
