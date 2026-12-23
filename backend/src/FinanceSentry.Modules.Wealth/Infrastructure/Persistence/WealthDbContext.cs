namespace FinanceSentry.Modules.Wealth.Infrastructure.Persistence;

using FinanceSentry.Core.Auth;
using FinanceSentry.Infrastructure.Encryption;
using FinanceSentry.Infrastructure.Persistence;
using FinanceSentry.Infrastructure.Persistence.Conventions;
using FinanceSentry.Modules.Wealth.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

/// <summary>
/// The encryption service is the process's credential service, which only the worker host (the API) holds; a host
/// without it (the MCP host, issue #613) passes none. No mapped column is encrypted since the manual holdings, income,
/// career and tax tables were dropped (M004), so the service is carried only for <see cref="IFieldEncryptedContext"/>.
/// </summary>
public class WealthDbContext : OwnerScopedDbContext, IFieldEncryptedContext
{
    private readonly ICredentialEncryptionService? _encryption;

    /// <summary>A host without the key: the one DI picks when no encryption service is registered.</summary>
    public WealthDbContext(DbContextOptions<WealthDbContext> options, ICurrentUser currentUser)
        : this(options, currentUser, null)
    {
    }

    public WealthDbContext(
        DbContextOptions<WealthDbContext> options, ICurrentUser currentUser, ICredentialEncryptionService? encryption)
        : base(options, currentUser)
        => _encryption = encryption;

    private const int MoneyPrecision = 18;
    private const int MoneyScale = 2;

    public DbSet<NetWorthSnapshot> NetWorthSnapshots { get; set; } = null!;

    public DbSet<NetWorthSnapshotSource> NetWorthSnapshotSources { get; set; } = null!;

    public ICredentialEncryptionService Encryption => _encryption ?? KeylessFieldEncryption.Instance;

    /// <summary>Whether this host holds the key to the encrypted columns.</summary>
    public bool HoldsEncryptionKey => _encryption is not null;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);

        // The encrypted columns' converter binds the encryption service when the model is built; keep one model per service.
        optionsBuilder.ReplaceService<IModelCacheKeyFactory, FieldEncryptionModelCacheKeyFactory>();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.HaveGeneratedGuidKeyDefault().HaveDecimalPrecision(MoneyPrecision, MoneyScale);
    }

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        var e = modelBuilder.Entity<NetWorthSnapshot>();
        e.ToTable("net_worth_snapshots");
        e.HasKey(s => s.Id);
        e.Property(s => s.UserId).IsRequired();
        e.Property(s => s.SnapshotDate).IsRequired();
        e.Property(s => s.BankingTotal).IsRequired();
        e.Property(s => s.BrokerageTotal).IsRequired();
        e.Property(s => s.CryptoTotal).IsRequired();
        e.Property(s => s.TotalNetWorth).IsRequired();
        e.Property(s => s.Currency).IsRequired().HasMaxLength(3);
        e.Property(s => s.TakenAt).HasDefaultValueSql("now()");
        e.Property(s => s.StaleSleeves).HasColumnName("stale_sleeves").HasMaxLength(64);
        e.Property(s => s.IsApproximate).HasColumnName("is_approximate").HasDefaultValue(false).IsRequired();
        e.Property(s => s.CashTotal).HasColumnName("cash_total");
        e.Property(s => s.BrokerageInvested).HasColumnName("brokerage_invested");
        e.Property(s => s.CryptoInvested).HasColumnName("crypto_invested");
        // Stored as its ordinal (the worst status is the maximum), not under the enum-to-string convention.
        e.Property(s => s.FxStatus).HasColumnName("fx_status").HasConversion<int>();

        e.HasIndex(s => new { s.UserId, s.SnapshotDate })
            .IsDescending(false, true)
            .HasDatabaseName("idx_net_worth_snapshot_user_date");

        e.HasIndex(s => new { s.UserId, s.SnapshotDate })
            .IsUnique()
            .HasDatabaseName("idx_net_worth_snapshot_user_date_unique");

        // One row per registered source per snapshot (framework §5.6, step 2). Amounts take the precision of the
        // snapshot's own totals and are in its Currency; kind and health are stored by name (the enum convention).
        var source = modelBuilder.Entity<NetWorthSnapshotSource>();
        source.ToTable("net_worth_snapshot_sources");
        source.HasKey(x => x.Id);
        source.Property(x => x.SnapshotId).HasColumnName("snapshot_id").IsRequired();
        source.Property(x => x.SourceId).HasColumnName("source_id").IsRequired().HasMaxLength(64);
        source.Property(x => x.Kind).HasColumnName("kind").IsRequired().HasMaxLength(32);
        source.Property(x => x.Total).HasColumnName("total");
        source.Property(x => x.Cash).HasColumnName("cash");
        source.Property(x => x.Invested).HasColumnName("invested");
        source.Property(x => x.Health).HasColumnName("health").IsRequired().HasMaxLength(16);
        source.Property(x => x.Reasons).HasColumnName("reasons").HasColumnType("text[]").IsRequired();
        source.HasOne<NetWorthSnapshot>()
            .WithMany()
            .HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Cascade);
        source.HasIndex(x => new { x.SnapshotId, x.SourceId })
            .IsUnique()
            .HasDatabaseName("idx_net_worth_snapshot_sources_snapshot_source");

        // A source row carries no UserId of its own (so it is not IUserOwned); it belongs to whoever owns its snapshot.
        source.HasQueryFilter(
            OwnerQueryFilter.Name,
            x => NetWorthSnapshots.Any(s => s.Id == x.SnapshotId && s.UserId == CurrentUserId));
    }
}
