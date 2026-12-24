using Microsoft.EntityFrameworkCore;
using SkinAuto.Client.Application.Profiles;
using SkinAuto.Client.Domain;
using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Custody;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using SkinAuto.Client.Infrastructure.Operators.Steam;
using SkinAuto.Client.Infrastructure.Operators.Tm;
using SkinAuto.Client.Infrastructure.Persistence.Configurations;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class ClientDbContext : DbContext
{
    internal const string OwnerColumn = "OwnerProfileId";

    private readonly ProfileScope? _profile;

    // Design-time factory + tests that supply an explicit provider.
    public ClientDbContext(DbContextOptions<ClientDbContext> options) : base(options)
    {
    }

    public ClientDbContext(DbContextOptions<ClientDbContext> options, ProfileScope profile)
        : base(options)
    {
        _profile = profile;
    }

    private Guid? CurrentOwner => _profile?.Current;

    internal Guid ActiveOwner => _profile?.Current
        ?? throw new InvalidOperationException("No profile is in scope; cannot persist profile-scoped data.");

    public DbSet<Profile> Profiles => Set<Profile>();

    public DbSet<BuyItem> BuyItems => Set<BuyItem>();

    public DbSet<SellItem> SellItems => Set<SellItem>();

    public DbSet<Settings> Settings => Set<Settings>();

    // TM-owned: the name_id dictionary its websocket needs. Exposed here because the DbContext is the one place
    // that must see every table, not because the domain knows about it.
    internal DbSet<NameIdCache> NameIdCache => Set<NameIdCache>();

    public DbSet<PurchaseLog> PurchaseLogs => Set<PurchaseLog>();

    public DbSet<SteamAuthenticator> SteamAuthenticators => Set<SteamAuthenticator>();

    public DbSet<TradeLog> TradeLogs => Set<TradeLog>();

    public DbSet<DeliveryAttempt> DeliveryAttempts => Set<DeliveryAttempt>();

    // TM-owned, like the name_id dictionary above: each venue keeps its settings in its own table.
    internal DbSet<TmConfig> TmConfig => Set<TmConfig>();

    internal DbSet<SteamMarketConfig> SteamMarketConfig => Set<SteamMarketConfig>();

    internal DbSet<SteamItemFacts> SteamItemFacts => Set<SteamItemFacts>();

    internal DbSet<ProtectedSecret> ProtectedSecrets => Set<ProtectedSecret>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampOwner();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampOwner();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // One conversion for the whole model, so no Currency property can be left mapped as an owned entity.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<Currency>().HaveConversion<CurrencyConverter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClientDbContext).Assembly);

        // A profile pending deletion is gone to everything but the purge that finishes it (IProfileStore.ListPendingDeletionAsync).
        modelBuilder.Entity<Profile>().HasQueryFilter(p => p.DeletionRequestedAt == null);

        OwnEntity<BuyItem>(modelBuilder);
        OwnEntity<SellItem>(modelBuilder);
        OwnEntity<PurchaseLog>(modelBuilder);

        OwnEntity<SteamAuthenticator>(modelBuilder, nameof(SteamAuthenticator.Id));
        OwnEntity<TradeLog>(modelBuilder, nameof(TradeLog.TradeOfferId));
        OwnEntity<DeliveryAttempt>(modelBuilder, nameof(DeliveryAttempt.AssetId));
        OwnEntity<ProtectedSecret>(modelBuilder, nameof(ProtectedSecret.Name));
        OwnEntity<TmConfig>(modelBuilder, nameof(Operators.Tm.TmConfig.Id));
        OwnEntity<SteamMarketConfig>(modelBuilder, nameof(Operators.Steam.SteamMarketConfig.Id));

        // NameIdCache is deliberately not owned: it is a public name->id dictionary the market publishes, not account
        // data. Per-profile copies would be N x the rows and N x the seeding for identical content.
    }

    private void OwnEntity<TEntity>(ModelBuilder modelBuilder, params string[] keyMembers)
        where TEntity : class
    {
        var builder = modelBuilder.Entity<TEntity>();
        builder.Property<Guid>(OwnerColumn).IsRequired();
        if (keyMembers.Length > 0)
        {
            string[] keyProperties = [OwnerColumn, .. keyMembers];
            builder.HasKey(keyProperties);
        }

        // A unique index on an owned row has to be unique within the profile, not across the account: two profiles
        // listing the same skin is the ordinary case, and a global constraint would refuse the second one's insert.
        foreach (var index in builder.Metadata.GetIndexes().Where(i => i.IsUnique).ToList())
        {
            string[] members = [.. index.Properties.Select(p => p.Name)];
            builder.Metadata.RemoveIndex(index);
            string[] columns = [OwnerColumn, .. members];
            builder.HasIndex(columns).IsUnique();
        }

        // Deleting a profile is a full wipe, and the database is what guarantees it: an application-layer sweep that
        // forgets one table leaves a Steam secret behind after the user was told everything was gone.
        builder.HasOne<Profile>().WithMany().HasForeignKey(OwnerColumn).OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(e => EF.Property<Guid>(e, OwnerColumn) == CurrentOwner);
    }

    // Stamped here rather than by a value generator: declaring the owner column as a foreign key to profiles takes
    // its generator away, because EF does not generate values for foreign keys. Same moment, same result.
    private void StampOwner()
    {
        foreach (var entry in ChangeTracker.Entries().Where(e => e.State == EntityState.Added))
        {
            if (entry.Metadata.FindProperty(OwnerColumn) is null)
            {
                continue;
            }

            var owner = entry.Property(OwnerColumn);
            if (owner.CurrentValue is not Guid set || set == Guid.Empty)
            {
                owner.CurrentValue = ActiveOwner;
            }
        }
    }
}