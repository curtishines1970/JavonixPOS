using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;

namespace JavonixPOS.Infrastructure.Data;

public sealed class PosDbContext : DbContext
{
    /// <summary>
    /// True on the register that holds the master data (standalone or main). There every change to a shared
    /// record gets the next store-wide version number, which is how joined registers find out what changed.
    /// On joined registers local edits keep Version 0 until the main register accepts them.
    /// </summary>
    public bool AssignVersions { get; init; }

    public PosDbContext(DbContextOptions<PosDbContext> options) : base(options) { }

    public DbSet<StoreProfile> Store => Set<StoreProfile>();
    public DbSet<TaxRate> TaxRates => Set<TaxRate>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductModifier> Modifiers => Set<ProductModifier>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Station> Stations => Set<Station>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<InventoryAdjustment> Adjustments => Set<InventoryAdjustment>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<OutboxItem> Outbox => Set<OutboxItem>();
    public DbSet<SyncState> SyncStates => Set<SyncState>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<StoreProfile>().ToTable("Store");
        b.Entity<Product>(e =>
        {
            e.HasIndex(p => p.Barcode);
            e.HasIndex(p => p.Sku);
            e.HasIndex(p => p.Version);
        });
        b.Entity<Category>().HasIndex(c => c.Version);
        b.Entity<TaxRate>().HasIndex(c => c.Version);
        b.Entity<ProductModifier>().HasIndex(m => m.ProductId);
        b.Entity<Customer>(e => { e.HasIndex(c => c.Phone); e.HasIndex(c => c.Version); });
        b.Entity<Promotion>().HasIndex(p => p.Code);
        b.Entity<Employee>().HasIndex(p => p.Version);
        b.Entity<Station>().HasIndex(p => p.Version);

        b.Entity<Sale>(e =>
        {
            e.HasIndex(s => s.CreatedUtc);
            e.HasIndex(s => s.Number);
            e.HasMany(s => s.Lines).WithOne().HasForeignKey(l => l.SaleId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(s => s.Payments).WithOne().HasForeignKey(p => p.SaleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<SyncState>().HasKey(s => s.Key);
        b.Entity<OutboxItem>().HasKey(o => o.Id);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        StampVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    /// <summary>Set by the sync engine when it writes records pulled from the main register (keep their version).</summary>
    public bool ApplyingRemoteChanges { get; set; }

    void StampVersions()
    {
        if (ApplyingRemoteChanges) return;
        var changed = ChangeTracker.Entries<ISyncEntity>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .ToList();
        if (changed.Count == 0) return;

        foreach (var e in changed) e.Entity.UpdatedUtc = DateTime.UtcNow;

        if (!AssignVersions)
        {
            foreach (var e in changed) e.Entity.Version = 0;   // pending on a joined register
            return;
        }

        var counter = SyncStates.Find(SyncKeys.StoreVersion);
        if (counter == null) { counter = new SyncState { Key = SyncKeys.StoreVersion }; SyncStates.Add(counter); }
        foreach (var e in changed) e.Entity.Version = ++counter.Value;
    }
}

public static class SyncKeys
{
    public const string StoreVersion = "store-version";       // main: last version handed out
    public const string PulledVersion = "pulled-version";     // joined: last version received from main
    public const string ReceiptCounter = "receipt-counter";
}

public static class Db
{
    public static DbContextOptions<PosDbContext> Options(string? path = null) =>
        new DbContextOptionsBuilder<PosDbContext>()
            .UseSqlite($"Data Source={path ?? AppPaths.Database};Cache=Shared;Pooling=True;Default Timeout=30")
            .Options;

    /// <summary>Creates the database on first run (this is the "installed locally" SQLite store).</summary>
    public static void EnsureCreated(string? path = null)
    {
        using var db = new PosDbContext(Options(path));
        if (db.Database.GetMigrations().Any()) db.Database.Migrate();
        else db.Database.EnsureCreated();
        // write-ahead logging: faster, and the register can read while the sync engine writes
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
        db.Database.ExecuteSqlRaw("PRAGMA synchronous=NORMAL;");
    }
}
