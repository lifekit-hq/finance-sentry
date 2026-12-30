namespace FinanceSentry.Tests.Integration.Alerts;

using FinanceSentry.Modules.Alerts.Domain;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence;
using FinanceSentry.Modules.Alerts.Infrastructure.Persistence.Repositories;
using FinanceSentry.Tests.Integration.Shared;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

/// <summary>049: the by-types read is non-dismissed, type-filtered, newest first, paged.</summary>
public sealed class AlertRepositoryByTypesTests : IDisposable
{
    private static readonly Guid User = Guid.NewGuid();
    private readonly AlertsDbContext _db;
    private readonly AlertRepository _repo;

    public AlertRepositoryByTypesTests()
    {
        _db = new AlertsDbContext(new DbContextOptionsBuilder<AlertsDbContext>()
            .UseInMemoryDatabase($"alerts-{Guid.NewGuid():N}").Options, new FixedCurrentUser(User));
        _repo = new AlertRepository(_db);
    }

    private Alert Add(
        string type, int minutesAgo, bool dismissed = false, Guid? user = null,
        bool isRead = false, bool isResolved = false, string severity = AlertSeverity.Warning)
    {
        var a = new Alert
        {
            UserId = user ?? User, Type = type, Severity = severity, Title = type, Message = "m",
            IsDismissed = dismissed, IsRead = isRead, IsResolved = isResolved,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo),
        };
        _db.Alerts.Add(a);
        return a;
    }

    [Fact]
    public async Task Filters_by_type_and_user_excludes_dismissed_and_orders_newest_first()
    {
        var older = Add(AlertType.NewsCluster, 60);
        var newer = Add(AlertType.EarningsAhead, 5);
        Add(AlertType.SyncFailure, 1);
        Add(AlertType.NewsCluster, 2, dismissed: true);
        Add(AlertType.NewsCluster, 3, user: Guid.NewGuid());
        await _db.SaveChangesAsync();

        var (items, total) = await _repo.GetByTypesPagedAsync(User, [AlertType.NewsCluster, AlertType.EarningsAhead], 1, 10);

        total.Should().Be(2);
        items.Select(a => a.Id).Should().Equal(newer.Id, older.Id);
    }

    [Fact]
    public async Task Pages_with_a_total_that_spans_pages()
    {
        for (var i = 0; i < 5; i++) Add(AlertType.BudgetBreach, i);
        await _db.SaveChangesAsync();

        var (page2, total) = await _repo.GetByTypesPagedAsync(User, [AlertType.BudgetBreach], 2, 2);

        total.Should().Be(5);
        page2.Should().HaveCount(2);
    }

    [Fact]
    public async Task Feed_blocks_a_MarketStructure_alert_but_keeps_the_stored_row_and_still_shows_a_PolicyViolation()
    {
        var blocked = Add(AlertType.MarketStructure, 5);
        var news = Add(AlertType.NewsCluster, 4);
        var allowed = Add(AlertType.PolicyViolation, 3);
        await _db.SaveChangesAsync();

        var (items, total, unread) = await _repo.GetPagedAsync(User, filter: "all", page: 1, pageSize: 10);
        var unreadCount = await _repo.GetUnreadCountAsync(User);

        items.Select(a => a.Id).Should().Equal(allowed.Id);
        total.Should().Be(1);
        unread.Should().Be(1);
        unreadCount.Should().Be(1);
        // Not deleted or rewritten: the rows are still stored (and still reach the digest through capture).
        var stored = await _db.Alerts.ToListAsync();
        stored.Select(a => a.Id).Should().BeEquivalentTo([blocked.Id, news.Id, allowed.Id]);
        stored.Should().OnlyContain(a => !a.IsRead && !a.IsDismissed);
        (await _repo.GetByTypesPagedAsync(User, AlertType.DigestOnly, 1, 10)).TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task Ledger_alert_read_can_include_the_digest_only_types()
    {
        Add(AlertType.MarketStructure, 5);
        Add(AlertType.NewsCluster, 4);
        Add(AlertType.PolicyViolation, 3);
        await _db.SaveChangesAsync();

        var (items, total, unread) = await _repo.GetPagedAsync(
            User, filter: "unread", page: 1, pageSize: 10, includeDigestOnly: true);

        items.Select(a => a.Type).Should().BeEquivalentTo(
            [AlertType.MarketStructure, AlertType.NewsCluster, AlertType.PolicyViolation]);
        total.Should().Be(3);
        unread.Should().Be(3);
    }

    [Theory]
    [InlineData("ThesisBroken")]
    [InlineData("Opportunity")]
    [InlineData("EarningsAhead")]
    [InlineData("FilingLanded")]
    [InlineData("ThesisReviewDue")]
    [InlineData("CandidateReviewDue")]
    [InlineData("AnalystRatingChange")]
    [InlineData("MacroEventAhead")]
    [InlineData("MacroEventReleased")]
    public async Task A_research_alert_stays_out_of_the_feed_and_its_count_but_Ledger_reads_it(string type)
    {
        var research = Add(type, 5);
        var money = Add(AlertType.LowBalance, 3);
        await _db.SaveChangesAsync();

        var (feed, _, unread) = await _repo.GetPagedAsync(User, filter: "all", page: 1, pageSize: 10);
        var (ledger, _, _) = await _repo.GetPagedAsync(User, filter: "unread", page: 1, pageSize: 10, includeDigestOnly: true);

        feed.Select(a => a.Id).Should().Equal(money.Id);
        unread.Should().Be(1);
        (await _repo.GetUnreadCountAsync(User)).Should().Be(1);
        ledger.Select(a => a.Id).Should().Equal(money.Id, research.Id);
    }

    [Fact]
    public async Task GetUnreadCountAsync_excludes_resolved_alerts()
    {
        Add(AlertType.LowBalance, 10, isRead: false, isResolved: false);
        Add(AlertType.SyncFailure, 5, isRead: false, isResolved: true);
        await _db.SaveChangesAsync();

        var count = await _repo.GetUnreadCountAsync(User);

        count.Should().Be(1);
    }

    // Alerts restyle: the Alerts badge counts only the alerts that need the owner (Error and Warning).
    [Fact]
    public async Task Unread_count_leaves_out_informational_alerts_in_both_reads()
    {
        Add(AlertType.LowBalance, 10, severity: AlertSeverity.Error);
        Add(AlertType.BudgetBreach, 9, severity: AlertSeverity.Warning);
        Add(AlertType.AccountRetired, 8, severity: AlertSeverity.Info);
        await _db.SaveChangesAsync();

        var (_, _, pagedUnread) = await _repo.GetPagedAsync(User, filter: "all", page: 1, pageSize: 10);

        pagedUnread.Should().Be(2);
        (await _repo.GetUnreadCountAsync(User)).Should().Be(2);
    }

    [Fact]
    public async Task GetPagedAsync_lists_open_error_and_warning_alerts_first_then_the_rest_newest_first()
    {
        var info = Add(AlertType.AccountRetired, 1, severity: AlertSeverity.Info);
        var resolved = Add(AlertType.SyncFailure, 2, isResolved: true, severity: AlertSeverity.Error);
        var oldWarning = Add(AlertType.BudgetBreach, 300, severity: AlertSeverity.Warning);
        var newError = Add(AlertType.LowBalance, 200, severity: AlertSeverity.Error);
        await _db.SaveChangesAsync();

        var (items, _, _) = await _repo.GetPagedAsync(User, filter: "all", page: 1, pageSize: 10);

        items.Select(a => a.Id).Should().Equal(newError.Id, oldWarning.Id, info.Id, resolved.Id);
    }

    [Fact]
    public async Task GetPagedAsync_unread_count_leg_excludes_resolved_alerts()
    {
        Add(AlertType.LowBalance, 10, isRead: false, isResolved: false);
        Add(AlertType.SyncFailure, 5, isRead: false, isResolved: true);
        await _db.SaveChangesAsync();

        var (_, _, unreadCount) = await _repo.GetPagedAsync(User, filter: "all", page: 1, pageSize: 10);

        unreadCount.Should().Be(1);
    }

    [Fact]
    public async Task GetPagedAsync_open_filter_keeps_only_unread_unresolved_alerts()
    {
        var open = Add(AlertType.LowBalance, 10);
        Add(AlertType.SyncFailure, 5, isResolved: true);
        Add(AlertType.BudgetBreach, 3, isRead: true);
        await _db.SaveChangesAsync();

        var (items, total, unread) = await _repo.GetPagedAsync(User, filter: "open", page: 1, pageSize: 10);

        items.Select(a => a.Id).Should().Equal(open.Id);
        total.Should().Be(1);
        unread.Should().Be(1);
    }

    [Fact]
    public async Task GetPagedAsync_search_matches_title_message_or_reference_label_ignoring_case()
    {
        var byTitle = Add(AlertType.LowBalance, 10);
        byTitle.Title = "Rent account is low";
        var byMessage = Add(AlertType.SyncFailure, 5);
        byMessage.Message = "Monthly RENT payment failed";
        var byLabel = Add(AlertType.BudgetBreach, 3);
        byLabel.ReferenceLabel = "Rent budget";
        Add(AlertType.PriceHike, 1);
        await _db.SaveChangesAsync();

        var (items, total, unread) = await _repo.GetPagedAsync(User, filter: "all", page: 1, pageSize: 10, search: "  rent ");

        total.Should().Be(3);
        items.Select(a => a.Id).Should().Equal(byLabel.Id, byMessage.Id, byTitle.Id);
        unread.Should().Be(4);
    }

    [Fact]
    public async Task GetPagedAsync_blank_search_keeps_every_alert()
    {
        Add(AlertType.LowBalance, 10);
        Add(AlertType.SyncFailure, 5);
        await _db.SaveChangesAsync();

        var (_, total, _) = await _repo.GetPagedAsync(User, filter: "all", page: 1, pageSize: 10, search: "   ");

        total.Should().Be(2);
    }

    public void Dispose() => _db.Dispose();
}
