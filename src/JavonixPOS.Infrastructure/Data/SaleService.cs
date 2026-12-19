using System.Text.Json;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;

namespace JavonixPOS.Infrastructure.Data;

/// <summary>Completing, refunding and voiding sales, plus cash-drawer shifts.</summary>
public sealed class SaleService(PosData data, StationConfig station)
{
    /// <summary>Saves a finished sale: stock, loyalty points and promo usage are updated in the same transaction.</summary>
    public async Task<Sale> CompleteAsync(Sale sale)
    {
        await data.WriteAsync(async db =>
        {
            sale.StationId = station.StationId;
            sale.Number = await NextNumberAsync(db);
            await ApplySaleAsync(db, sale, isNew: true);
            if (station.Role == StationRole.Joined)
                db.Outbox.Add(new OutboxItem { Kind = "sale", TypeName = nameof(Sale), Json = JsonSerializer.Serialize(sale) });
            else
                sale.SyncedUtc = DateTime.UtcNow;
        });
        return sale;
    }

    async Task<string> NextNumberAsync(PosDbContext db)
    {
        var counter = await db.SyncStates.FindAsync(SyncKeys.ReceiptCounter);
        if (counter == null) { counter = new SyncState { Key = SyncKeys.ReceiptCounter }; db.SyncStates.Add(counter); }
        counter.Value++;
        return $"{station.StationCode}-{counter.Value:00000}";
    }

    /// <summary>
    /// Shared by this register and by the main register when a joined register sends its sales.
    /// Idempotent: a sale that already exists is ignored (sync may deliver it twice).
    /// </summary>
    public static async Task<bool> ApplySaleAsync(PosDbContext db, Sale sale, bool isNew)
    {
        if (!isNew && await db.Sales.AnyAsync(s => s.Id == sale.Id)) return false;
        foreach (var l in sale.Lines) l.SaleId = sale.Id;
        foreach (var p in sale.Payments) p.SaleId = sale.Id;
        db.Sales.Add(sale);

        // stock
        var ids = sale.Lines.Where(l => l.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToListAsync();
        foreach (var line in sale.Lines)
        {
            var p = products.FirstOrDefault(x => x.Id == line.ProductId);
            if (p is { TrackInventory: true }) p.QuantityOnHand -= line.Quantity;
        }

        // loyalty
        if (sale.CustomerId is { } cid && await db.Customers.FindAsync(cid) is { } customer)
        {
            customer.Points = Math.Max(0, customer.Points + sale.PointsEarned - sale.PointsRedeemed);
            customer.LifetimeSpend += sale.Total;
        }

        // promo usage
        if (sale.PromoCode.Length > 0)
        {
            var promo = await db.Promotions.FirstOrDefaultAsync(p => p.Code == sale.PromoCode);
            if (promo != null) promo.Uses++;
        }
        return true;
    }

    /// <summary>Full refund: marks the sale refunded, puts stock back, takes back points.</summary>
    public Task RefundAsync(Guid saleId, string employeeName, bool restock = true) =>
        data.WriteAsync(async db =>
        {
            await ApplyRefundAsync(db, saleId, restock, SaleStatus.Refunded, employeeName);
            if (station.Role == StationRole.Joined)
                db.Outbox.Add(new OutboxItem { Kind = "refund", TypeName = nameof(Sale), Json = JsonSerializer.Serialize(new RefundMessage(saleId, restock, employeeName)) });
        });

    public sealed record RefundMessage(Guid SaleId, bool Restock, string EmployeeName);

    public static async Task ApplyRefundAsync(PosDbContext db, Guid saleId, bool restock, SaleStatus status, string employeeName)
    {
        var sale = await db.Sales.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == saleId);
        if (sale == null || sale.Status != SaleStatus.Completed) return;
        sale.Status = status;
        sale.Note = $"{status} by {employeeName} {DateTime.Now:g}";

        if (restock)
        {
            var ids = sale.Lines.Where(l => l.ProductId != null).Select(l => l.ProductId!.Value).ToList();
            foreach (var p in await db.Products.Where(p => ids.Contains(p.Id) && p.TrackInventory).ToListAsync())
                p.QuantityOnHand += sale.Lines.Where(l => l.ProductId == p.Id).Sum(l => l.Quantity);
        }
        if (sale.CustomerId is { } cid && await db.Customers.FindAsync(cid) is { } c)
        {
            c.Points = Math.Max(0, c.Points - sale.PointsEarned + sale.PointsRedeemed);
            c.LifetimeSpend -= sale.Total;
        }
    }

    /// <summary>Receive stock, count corrections, damage… recorded as adjustments so registers never overwrite each other's counts.</summary>
    public Task AdjustStockAsync(Guid productId, decimal delta, string reason, string employeeName) =>
        data.WriteAsync(async db =>
        {
            var adj = new InventoryAdjustment { ProductId = productId, Delta = delta, Reason = reason, StationId = station.StationId, EmployeeName = employeeName };
            await ApplyAdjustmentAsync(db, adj);
            if (station.Role == StationRole.Joined)
                db.Outbox.Add(new OutboxItem { Kind = "adjust", TypeName = nameof(InventoryAdjustment), Json = JsonSerializer.Serialize(adj) });
        });

    public static async Task<bool> ApplyAdjustmentAsync(PosDbContext db, InventoryAdjustment adj)
    {
        if (await db.Adjustments.AnyAsync(a => a.Id == adj.Id)) return false;
        db.Adjustments.Add(adj);
        if (await db.Products.FindAsync(adj.ProductId) is { } p) p.QuantityOnHand += adj.Delta;
        return true;
    }

    // ------------------------------------------------------------------ history
    public Task<List<Sale>> RecentAsync(int take = 100, string? search = null) => data.ReadAsync(db =>
    {
        var q = db.Sales.AsNoTracking().Include(s => s.Lines).Include(s => s.Payments).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(s => s.Number.Contains(search) || s.CustomerName.Contains(search));
        return q.OrderByDescending(s => s.CreatedUtc).Take(take).ToListAsync();
    });

    // ------------------------------------------------------------------ shifts (cash drawer)
    public Task<Shift?> CurrentShiftAsync() => data.ReadAsync(db =>
        db.Shifts.AsNoTracking().Where(s => s.StationId == station.StationId && s.ClosedUtc == null)
            .OrderByDescending(s => s.OpenedUtc).FirstOrDefaultAsync());

    public Task<Shift> OpenShiftAsync(decimal openingCash, string employee) => data.WriteAsync(db =>
    {
        var s = new Shift { StationId = station.StationId, OpenedBy = employee, OpeningCash = openingCash };
        db.Shifts.Add(s);
        return Task.FromResult(s);
    });

    public async Task<decimal> ExpectedCashAsync(Shift shift)
    {
        var cash = await data.ReadAsync(db => db.Payments.AsNoTracking()
            .Where(p => p.Method == PaymentMethod.Cash)
            .Join(db.Sales.Where(s => s.StationId == station.StationId && s.CreatedUtc >= shift.OpenedUtc && s.Status == SaleStatus.Completed),
                  p => p.SaleId, s => s.Id, (p, s) => p.Amount)
            .ToListAsync());
        return shift.OpeningCash + cash.Sum();
    }

    public Task CloseShiftAsync(Guid shiftId, decimal counted, decimal expected, string employee) => data.WriteAsync(async db =>
    {
        var s = await db.Shifts.FindAsync(shiftId);
        if (s == null) return;
        s.ClosedUtc = DateTime.UtcNow;
        s.CountedCash = counted;
        s.ExpectedCash = expected;
        s.ClosedBy = employee;
    });
}
