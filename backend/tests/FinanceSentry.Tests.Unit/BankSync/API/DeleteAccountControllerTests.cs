using System.Security.Claims;
using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Connections;
using FinanceSentry.Core.Cqrs;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Modules.Alerts.Domain;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.API.Controllers;
using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Application.Queries;
using FinanceSentry.Modules.BankSync.Application.Services;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Domain.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.Jobs;
using Hangfire;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;
using Microsoft.Extensions.Options;
using FinanceSentry.Modules.BankSync.Infrastructure.TrueLayer;

namespace FinanceSentry.Tests.Unit.BankSync.API;

public class DeleteAccountControllerTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Mock<IBankAccountRepository> _accounts = new();
    private readonly Mock<IRecurringJobManager> _recurringJobs = new();
    private readonly Mock<IAccountLifecycle> _lifecycle = new();
    private readonly Mock<IBackgroundJobClient> _jobs = new();
    private readonly Mock<ICommandHandler<DisconnectInstitutionCommand, DisconnectInstitutionResult>> _disconnect = new();

    private BankSyncController Controller(ISyncDayRecorder? syncDays = null, TimeProvider? time = null)
    {
        var controller = new BankSyncController(
            new Mock<ICommandHandler<ConnectMonobankAccountCommand, ConnectMonobankResult>>().Object,
            new Mock<IQueryHandler<GetAccountsQuery, GetAccountsResult>>().Object,
            new Mock<IQueryHandler<GetAllTransactionsQuery, AllTransactionsResult>>().Object,
            new Mock<IQueryHandler<ListTrueLayerProvidersQuery, IReadOnlyList<TrueLayerProviderDto>>>().Object,
            new Mock<ICommandHandler<BeginTrueLayerConnectCommand, BeginTrueLayerConnectResult>>().Object,
            new Mock<ICommandHandler<FinalizeTrueLayerConnectCommand, FinalizeTrueLayerConnectResult>>().Object,
            _disconnect.Object,
            Options.Create(new TrueLayerOptions()),
            new Mock<ICommandHandler<BeginEnableBankingConnectCommand, BeginEnableBankingConnectResult>>().Object,
            new Mock<ICommandHandler<FinalizeEnableBankingConnectCommand, FinalizeEnableBankingConnectResult>>().Object,
            Options.Create(new FinanceSentry.Modules.BankSync.Infrastructure.EnableBanking.EnableBankingOptions()),
            _accounts.Object,
            new Mock<ITransactionRepository>().Object,
            _jobs.Object,
            _recurringJobs.Object,
            new Mock<ISyncJobRepository>().Object,
            new Mock<ITransactionSyncCoordinator>().Object,
            new Mock<IAlertGeneratorService>().Object,
            _lifecycle.Object,
            syncDays is null ? null : [syncDays],
            time);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, _userId.ToString())], "test")),
            },
        };
        return controller;
    }

    [Fact]
    public async Task Deleting_an_account_removes_its_recurring_sync_job()
    {
        var account = new BankAccount { UserId = _userId };
        _accounts.Setup(a => a.GetByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);

        var result = await Controller().DeleteAccount(account.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        _recurringJobs.Verify(m => m.RemoveIfExists(SyncAccountJob.IdFor(account.Id)), Times.Once);
    }

    [Fact]
    public async Task A_database_failure_while_removing_a_link_is_not_answered_as_a_missing_link()
    {
        // Tracker issue 17 (finance-sentry-api): a removal that timed out in the database answered 404 INSTITUTION_NOT_FOUND
        // for a link that existed. The failure goes on to the API's error handler, which answers and reports it as one.
        var timeout = new InvalidOperationException("An exception has been raised that is likely due to a transient failure.");
        _disconnect.Setup(h => h.Handle(It.IsAny<DisconnectInstitutionCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(timeout);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Controller().DisconnectInstitution("truelayer", Guid.NewGuid(), CancellationToken.None));

        Assert.Same(timeout, thrown);
    }

    [Fact]
    public async Task Deleting_someone_elses_account_leaves_the_job_alone()
    {
        var account = new BankAccount { UserId = Guid.NewGuid() };
        _accounts.Setup(a => a.GetByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);

        var result = await Controller().DeleteAccount(account.Id, CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
        _recurringJobs.Verify(m => m.RemoveIfExists(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Reopening_a_retired_account_restores_it_and_syncs_it_now()
    {
        var account = new BankAccount { UserId = _userId };
        account.Retire(DateTimeOffset.UtcNow, AccountClosedReasons.AbsentFromList);
        _accounts.Setup(a => a.GetByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);

        var result = await Controller().ReopenAccount(account.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        _lifecycle.Verify(l => l.ReopenAsync(account, It.IsAny<CancellationToken>()), Times.Once);
        _jobs.Verify(j => j.Create(It.IsAny<Hangfire.Common.Job>(), It.IsAny<Hangfire.States.IState>()), Times.Once);
    }

    [Fact]
    public async Task Reopening_a_retired_account_is_a_data_fix_that_ends_its_sync_streak()
    {
        // VISION.md, Done measure 1: a manual data fix resets the count. Reopening says the sync was wrong to retire it.
        var database = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddDbContext<AlertsDbContext>(o => o.UseInMemoryDatabase(database));
        services.AddSingleton(Mock.Of<ICurrentUser>());
        await using var sp = services.BuildServiceProvider();
        var account = new BankAccount { UserId = _userId, Provider = "monobank" };
        account.Retire(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero), AccountClosedReasons.AbsentFromList);
        _accounts.Setup(a => a.GetByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);
        await using (var scope = sp.CreateAsyncScope())
        {
            // Synced every day Dec 1..9 before the sync retired it.
            var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
            for (var day = 1; day <= 9; day++)
            {
                db.SyncDays.Add(new SyncDayRecord
                {
                    UserId = _userId,
                    Provider = "monobank",
                    Kind = nameof(BankAccount),
                    SubjectId = account.Id,
                    Day = new DateOnly(2026, 12, day),
                    Succeeded = true,
                });
            }

            await db.SaveChangesAsync();
        }

        var reopenedAt = new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        var result = await Controller(new SyncDayRecorder(sp.GetRequiredService<IServiceScopeFactory>()), reopenedAt)
            .ReopenAccount(account.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        await using var read = sp.CreateAsyncScope();
        var streaks = await new SyncStreakReader(read.ServiceProvider.GetRequiredService<AlertsDbContext>()).GetAsync(
            _userId,
            [new ConnectionHealthEntry("monobank", nameof(BankAccount), account.Id, new ConnectionHealth(), IsAccount: true)],
            new DateOnly(2026, 12, 12));
        // Dec 1..9 = 9 days; Dec 10 missed (retired), then the reopen on Dec 11 is the last reset, with no sync since;
        // Dec 12 is still open.
        Assert.Equal(
            new SyncStreak(0, 9, "data_fix", new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 1), AwaitingOwner: true),
            streaks.Single().Streak);
    }

    [Fact]
    public async Task A_data_fix_that_cannot_be_recorded_fails_the_reopen_and_leaves_the_account_retired()
    {
        // finance-sentry#1625: a failure reaches its owner. A reopen whose fix went unrecorded would leave the streak counting.
        var account = new BankAccount { UserId = _userId, Provider = "monobank" };
        account.Retire(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero), AccountClosedReasons.AbsentFromList);
        _accounts.Setup(a => a.GetByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);
        var recorder = new Mock<ISyncDayRecorder>();
        recorder.Setup(r => r.RecordDataFixAsync(It.IsAny<ConnectionHealthSubject>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("sync_days is unavailable"));

        await Assert.ThrowsAsync<DbUpdateException>(() => Controller(recorder.Object).ReopenAccount(account.Id, CancellationToken.None));

        _lifecycle.Verify(l => l.ReopenAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.Never);
        _jobs.Verify(j => j.Create(It.IsAny<Hangfire.Common.Job>(), It.IsAny<Hangfire.States.IState>()), Times.Never);
    }

    [Fact]
    public async Task Reopening_an_account_that_is_not_retired_is_a_conflict()
    {
        var account = new BankAccount { UserId = _userId };
        _accounts.Setup(a => a.GetByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);

        var result = await Controller().ReopenAccount(account.Id, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        _lifecycle.Verify(l => l.ReopenAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reopening_someone_elses_account_is_not_found()
    {
        var account = new BankAccount { UserId = Guid.NewGuid() };
        account.Retire(DateTimeOffset.UtcNow, AccountClosedReasons.AbsentFromList);
        _accounts.Setup(a => a.GetByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);

        var result = await Controller().ReopenAccount(account.Id, CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
        _lifecycle.Verify(l => l.ReopenAsync(It.IsAny<BankAccount>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Triggering_a_sync_on_a_retired_account_is_a_conflict()
    {
        var account = new BankAccount { UserId = _userId };
        account.Retire(DateTimeOffset.UtcNow, AccountClosedReasons.AbsentFromList);
        _accounts.Setup(a => a.GetByIdAsync(account.Id, It.IsAny<CancellationToken>())).ReturnsAsync(account);

        var result = await Controller().TriggerSync(account.Id, CancellationToken.None);

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        Assert.Contains("ACCOUNT_CLOSED", System.Text.Json.JsonSerializer.Serialize(conflict.Value));
    }
}
