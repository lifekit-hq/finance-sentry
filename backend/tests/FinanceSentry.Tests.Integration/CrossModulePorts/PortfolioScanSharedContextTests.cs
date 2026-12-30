namespace FinanceSentry.Tests.Integration.CrossModulePorts;

using FinanceSentry.Core.Auth;
using FinanceSentry.Core.Domain;
using FinanceSentry.Core.Interfaces;
using FinanceSentry.Core.Services;
using FinanceSentry.Integration;
using FinanceSentry.Modules.BankSync.Domain;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence;
using FinanceSentry.Modules.BankSync.Infrastructure.Persistence.Repositories;
using FinanceSentry.Modules.BankSync.Infrastructure.Services;
using FinanceSentry.Modules.Research.Application.Queries;
using FinanceSentry.Modules.Research.Application.Services;
using FinanceSentry.Modules.Research.Domain;
using FinanceSentry.Modules.Research.Domain.Repositories;
using FinanceSentry.Modules.Risk.Application.Services;
using FinanceSentry.Modules.Risk.Domain.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

/// <summary>
/// The error tracker reported the daily portfolio scan failing with EF Core's "A second operation was started on this
/// context instance" on <see cref="BankSyncDbContext"/>. The scan reads the book and the allocation drift, and the drift
/// reads the book again, through services that share the job's one scope and so one context per module. A DbContext
/// allows a single operation at a time: read in parallel, the second banking read throws, the book service turns that
/// into a stale "banking" source, and the drift signals are computed as if the bank balance were zero. The in-memory
/// provider completes every query synchronously and never overlaps two, so this needs real Postgres.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PortfolioScanSharedContextTests : IAsyncLifetime
{
    private const int Scans = 5;
    private const decimal CurrentAccountBalanceUsd = 2_500m;

    private readonly Guid _user = Guid.NewGuid();
    private TestDatabase? _database;
    private BankSyncDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _database = await PostgresServer.Postgres16.ReserveDatabaseAsync();
        _db = new BankSyncDbContext(
            new DbContextOptionsBuilder<BankSyncDbContext>().UseNpgsql(_database.ConnectionString).Options,
            NoCurrentUser.Instance);
        await _db.Database.MigrateAsync();

        var account = new BankAccount(_user, Guid.NewGuid().ToString(), "Revolut", "current", "3725", "Owner", "USD",
            _user, "truelayer")
        {
            CurrentBalance = CurrentAccountBalanceUsd,
            SyncStatus = "active",
        };
        _db.BankAccounts.Add(account);
        _db.SyncJobs.Add(new SyncJob(account.Id, _user)
        {
            Status = "success",
            StartedAt = DateTime.UtcNow.AddHours(-3),
            CompletedAt = DateTime.UtcNow.AddHours(-3),
        });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
            await _db.DisposeAsync();
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [DockerRequiredFact]
    public async Task Read_BookAndDriftSharingOneContext_DriftCountsTheBankBalanceInEveryScan()
    {
        // The job's scope as the container builds it: one book service, used by the scan and by the drift query.
        var book = new BookFiguresService(
            [new BankingWealthSource(new BankingAccountsReader(
                new BankAccountRepository(_db), new SyncJobRepository(_db), Mock.Of<IClosedAccountsReader>()))],
            NullLogger<BookFiguresService>.Instance);
        var ips = new Mock<IIpsRepository>();
        ips.Setup(r => r.GetCurrentUnscopedAsync(_user, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InvestmentPolicyStatement
            {
                UserId = _user,
                AllocationTargets = [new AllocationTarget("Cash", 10m, 0m, 0m), new AllocationTarget("Equity", 90m, 0m, 0m)],
            });
        var reader = new PortfolioScanDataReader(
            book,
            new AllocationDriftReader(
                new GetAllocationDriftQueryHandler(ips.Object, book, NullLogger<GetAllocationDriftQueryHandler>.Instance),
                ips.Object),
            new RiskLimitsReader(Mock.Of<IRiskRuleSetRepository>()));

        for (var i = 0; i < Scans; i++)
        {
            var data = await reader.ReadAsync(_user, CancellationToken.None);

            data.Should().NotBeNull($"scan {i}");
            data!.IsStale.Should().BeFalse($"scan {i}");
            data.StaleSources.Should().BeEmpty($"scan {i}");
            data.CashUsd.Should().Be(CurrentAccountBalanceUsd, $"scan {i}");
            // The bank balance is the whole book, so the drift's cash sleeve holds all of it.
            data.DriftRows.Should().ContainSingle(r => r.AssetClass == AssetClassNormalizer.Cash)
                .Which.ActualPct.Should().Be(100m, $"scan {i}");
        }
    }
}
