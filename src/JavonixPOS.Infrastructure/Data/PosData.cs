using System.Text.Json;
using JavonixPOS.Core.Models;
using JavonixPOS.Core.Services;
using JavonixPOS.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;

namespace JavonixPOS.Infrastructure.Data;

/// <summary>
/// Entry point for all database work on this register. Writes are serialized so the store-wide
/// version counter never hands out numbers out of order (important for sync).
/// </summary>
public sealed class PosData
{
    readonly StationConfig _station;
    readonly SemaphoreSlim _write = new(1, 1);

    public PosData(StationConfig station) => _station = station;

    public event Action? Changed;               // UI refreshes when anything shared changes (local edit or sync)
    public void RaiseChanged() => Changed?.Invoke();

    public PosDbContext Open() => new(Db.Options()) { AssignVersions = _station.HostsDatabase };

    public async Task<T> ReadAsync<T>(Func<PosDbContext, Task<T>> work)
    {
        await using var db = Open();
        return await work(db);
    }

    public async Task<T> WriteAsync<T>(Func<PosDbContext, Task<T>> work, bool notify = true)
    {
        await _write.WaitAsync();
        try
        {
            await using var db = Open();
            var result = await work(db);
            await db.SaveChangesAsync();
            return result;
        }
        finally
        {
            _write.Release();
            if (notify) RaiseChanged();
        }
    }

    public Task WriteAsync(Func<PosDbContext, Task> work, bool notify = true) =>
        WriteAsync<bool>(async db => { await work(db); return true; }, notify);

    // ------------------------------------------------------------------ shared-record saves
    /// <summary>
    /// Saves a shared record (product, tax, promo…). On a joined register the change is also queued
    /// for the main register, so edits made while offline are not lost.
    /// </summary>
    public Task SaveAsync<T>(T entity) where T : class, ISyncEntity =>
        WriteAsync(async db =>
        {
            var existing = await db.Set<T>().FindAsync(entity.Id);
            if (existing == null) db.Set<T>().Add(entity);
            else
            {
                // stock, points and promo usage only change through sales and adjustments;
                // an edit screen opened a minute ago must not overwrite them
                switch (existing, (object)entity)
                {
                    case (Product old, Product edited): edited.QuantityOnHand = old.QuantityOnHand; break;
                    case (Customer old, Customer edited): edited.Points = old.Points; edited.LifetimeSpend = old.LifetimeSpend; break;
                    case (Promotion old, Promotion edited): edited.Uses = old.Uses; break;
                }
                db.Entry(existing).CurrentValues.SetValues(entity);
            }
            if (_station.Role == StationRole.Joined) QueueUpsert(db, entity);
        });

    public Task DeleteAsync<T>(Guid id) where T : class, ISyncEntity =>
        WriteAsync(async db =>
        {
            var existing = await db.Set<T>().FindAsync(id);
            if (existing == null) return;
            existing.IsDeleted = true;            // soft delete so other registers hear about it
            if (_station.Role == StationRole.Joined) QueueUpsert(db, existing);
        });

    internal static void QueueUpsert<T>(PosDbContext db, T entity) where T : ISyncEntity =>
        db.Outbox.Add(new OutboxItem { Kind = "upsert", TypeName = typeof(T).Name, Json = JsonSerializer.Serialize(entity) });

    /// <summary>Manual loyalty correction (main or only register).</summary>
    public Task AdjustPointsAsync(Guid customerId, int delta) => WriteAsync(async db =>
    {
        if (!_station.HostsDatabase) throw new InvalidOperationException("Adjust points on the main register.");
        if (await db.Customers.FindAsync(customerId) is { } c) c.Points = Math.Max(0, c.Points + delta);
    });

    // ------------------------------------------------------------------ common reads
    public Task<StoreProfile> GetStoreAsync() => ReadAsync(async db =>
        await db.Store.AsNoTracking().FirstOrDefaultAsync() ?? new StoreProfile { Id = StoreProfile.SingletonId });

    public Task<List<Category>> GetCategoriesAsync() => ReadAsync(db =>
        db.Categories.AsNoTracking().Where(c => !c.IsDeleted).OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync());

    public Task<List<Product>> GetProductsAsync(bool includeInactive = false) => ReadAsync(db =>
        db.Products.AsNoTracking().Where(p => !p.IsDeleted && (includeInactive || p.IsActive))
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync());

    public Task<List<TaxRate>> GetTaxRatesAsync() => ReadAsync(db =>
        db.TaxRates.AsNoTracking().Where(t => !t.IsDeleted).OrderByDescending(t => t.IsDefault).ThenBy(t => t.Name).ToListAsync());

    public Task<List<Promotion>> GetPromotionsAsync() => ReadAsync(db =>
        db.Promotions.AsNoTracking().Where(p => !p.IsDeleted).OrderBy(p => p.Name).ToListAsync());

    public Task<List<ProductModifier>> GetModifiersAsync(Guid productId) => ReadAsync(db =>
        db.Modifiers.AsNoTracking().Where(m => m.ProductId == productId && !m.IsDeleted).OrderBy(m => m.SortOrder).ToListAsync());

    public Task<List<Employee>> GetEmployeesAsync() => ReadAsync(db =>
        db.Employees.AsNoTracking().Where(e => !e.IsDeleted).OrderByDescending(e => e.Role).ThenBy(e => e.Name).ToListAsync());

    public Task<Product?> FindByCodeAsync(string code) => ReadAsync(db =>
        db.Products.AsNoTracking().FirstOrDefaultAsync(p => !p.IsDeleted && p.IsActive && (p.Barcode == code || p.Sku == code)));

    public Task<List<Customer>> SearchCustomersAsync(string text) => ReadAsync(db =>
    {
        var digits = new string(text.Where(char.IsDigit).ToArray());
        var q = db.Customers.AsNoTracking().Where(c => !c.IsDeleted);
        var like = $"%{text.Trim()}%";
        q = digits.Length >= 3
            ? q.Where(c => c.Phone.Contains(digits) || EF.Functions.Like(c.Name, like))
            : q.Where(c => EF.Functions.Like(c.Name, like) || EF.Functions.Like(c.Email, like));
        return q.OrderBy(c => c.Name).Take(25).ToListAsync();
    });

    public async Task<Employee?> SignInAsync(string pin)
    {
        var all = await GetEmployeesAsync();
        // PBKDF2 is deliberately slow: keep it off the UI thread
        return await Task.Run(() => all.FirstOrDefault(e => e.IsActive && PinHasher.Verify(pin, e.PinHash)));
    }

    // ------------------------------------------------------------------ first-run data
    /// <summary>Creates the store, a default tax rate, sample categories for the business type, and the owner.</summary>
    public Task SeedAsync(StoreProfile store, string ownerName, string ownerPin, decimal taxPercent, string taxName) =>
        WriteAsync(async db =>
        {
            store.Id = StoreProfile.SingletonId;
            if (await db.Store.AnyAsync()) db.Store.Update(store); else db.Store.Add(store);

            if (!await db.TaxRates.AnyAsync())
                db.TaxRates.Add(new TaxRate { Name = taxName, RatePercent = taxPercent, IsDefault = true });

            if (!await db.Categories.AnyAsync())
            {
                var palette = new[] { "#2F6F4E", "#B3412E", "#2E5E8C", "#C08A1E", "#6B4C8A", "#3E7C7A", "#8A5A3C", "#4A4A4A" };
                var names = store.BusinessType switch
                {
                    BusinessType.FireworksStand => new[] { "Assortments", "Aerials", "Fountains", "Firecrackers", "Novelties", "Sparklers", "Specials" },
                    BusinessType.FoodTruck => new[] { "Mains", "Sides", "Drinks", "Desserts", "Extras" },
                    BusinessType.Restaurant => new[] { "Starters", "Entrees", "Sides", "Drinks", "Desserts" },
                    BusinessType.PopUpOrMarket => new[] { "Featured", "Goods", "Merch", "Bundles" },
                    _ => new[] { "General", "Featured", "Clearance" }
                };
                for (int i = 0; i < names.Length; i++)
                    db.Categories.Add(new Category { Name = names[i], Color = palette[i % palette.Length], SortOrder = i });
                await db.SaveChangesAsync();

                // a "Custom item" button so the register is usable before any inventory is loaded
                db.Products.Add(new Product
                {
                    Name = "Custom item", OpenPrice = true, TrackInventory = false, Color = "#4A4A4A",
                    CategoryId = (await db.Categories.OrderBy(c => c.SortOrder).FirstAsync()).Id, SortOrder = 999
                });
            }

            if (!await db.Employees.AnyAsync())
                db.Employees.Add(new Employee { Name = ownerName, PinHash = PinHasher.Hash(ownerPin), Role = EmployeeRole.Owner });
        });

    // ------------------------------------------------------------------ backups
    /// <summary>Consistent copy of the live database (safe while selling). Keeps the newest 14.</summary>
    public async Task<string> BackupAsync()
    {
        var file = Path.Combine(AppPaths.Backups, $"javonixpos-{DateTime.Now:yyyyMMdd-HHmmss}.db");
        await using (var db = Open())
            await db.Database.ExecuteSqlRawAsync("VACUUM INTO {0}", file);
        foreach (var old in new DirectoryInfo(AppPaths.Backups).GetFiles("javonixpos-*.db").OrderByDescending(f => f.Name).Skip(14))
            try { old.Delete(); } catch { }
        return file;
    }
}
