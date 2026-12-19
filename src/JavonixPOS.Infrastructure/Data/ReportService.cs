using JavonixPOS.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace JavonixPOS.Infrastructure.Data;

public sealed record NamedAmount(string Name, decimal Amount, decimal Quantity = 0);

public sealed class SalesSummary
{
    public DateTime FromLocal { get; set; }
    public DateTime ToLocal { get; set; }
    public int SaleCount { get; set; }
    public decimal Gross { get; set; }
    public decimal Discounts { get; set; }
    public decimal Tax { get; set; }
    public decimal Tips { get; set; }
    public decimal Net { get; set; }
    public decimal Refunds { get; set; }
    public decimal AverageTicket => SaleCount == 0 ? 0 : Net / SaleCount;
    public List<NamedAmount> ByPayment { get; set; } = new();
    public List<NamedAmount> TopProducts { get; set; } = new();
    public List<NamedAmount> ByHour { get; set; } = new();
    public List<NamedAmount> ByStation { get; set; } = new();
    public List<NamedAmount> ByEmployee { get; set; } = new();
    public List<Product> LowStock { get; set; } = new();
}

/// <summary>
/// Sales figures. SQLite can't sum decimals in the database, so rows are loaded and totalled here
/// (fine for a store's day/week/month; very large ranges should be exported instead).
/// </summary>
public sealed class ReportService(PosData data)
{
    public Task<SalesSummary> SummaryAsync(DateTime fromLocal, DateTime toLocal) => data.ReadAsync(async db =>
    {
        var from = fromLocal.ToUniversalTime();
        var to = toLocal.ToUniversalTime();
        var sales = await db.Sales.AsNoTracking().Include(s => s.Lines).Include(s => s.Payments)
            .Where(s => s.CreatedUtc >= from && s.CreatedUtc < to).ToListAsync();
        var stations = await db.Stations.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);
        var done = sales.Where(s => s.Status == SaleStatus.Completed).ToList();

        var r = new SalesSummary
        {
            FromLocal = fromLocal,
            ToLocal = toLocal,
            SaleCount = done.Count,
            Gross = done.Sum(s => s.Subtotal),
            Discounts = done.Sum(s => s.DiscountTotal),
            Tax = done.Sum(s => s.TaxTotal),
            Tips = done.Sum(s => s.Tip),
            Net = done.Sum(s => s.Total),
            Refunds = sales.Where(s => s.Status == SaleStatus.Refunded).Sum(s => s.Total),
            ByPayment = done.SelectMany(s => s.Payments)
                .GroupBy(p => p.Method switch { PaymentMethod.Cash => "Cash", PaymentMethod.Card => "Card (Stripe)", PaymentMethod.ExternalCard => "Card (own reader)", _ => "Other" })
                .Select(g => new NamedAmount(g.Key, g.Sum(p => p.Amount), g.Count())).OrderByDescending(x => x.Amount).ToList(),
            TopProducts = done.SelectMany(s => s.Lines).GroupBy(l => l.Name)
                .Select(g => new NamedAmount(g.Key, g.Sum(l => l.LineTotal), g.Sum(l => l.Quantity)))
                .OrderByDescending(x => x.Amount).Take(10).ToList(),
            ByHour = done.GroupBy(s => s.CreatedUtc.ToLocalTime().Hour).OrderBy(g => g.Key)
                .Select(g => new NamedAmount(DateTime.Today.AddHours(g.Key).ToString("h tt"), g.Sum(s => s.Total), g.Count())).ToList(),
            ByStation = done.GroupBy(s => stations.GetValueOrDefault(s.StationId, "Register"))
                .Select(g => new NamedAmount(g.Key, g.Sum(s => s.Total), g.Count())).ToList(),
            ByEmployee = done.GroupBy(s => s.EmployeeName.Length == 0 ? "—" : s.EmployeeName)
                .Select(g => new NamedAmount(g.Key, g.Sum(s => s.Total), g.Count())).OrderByDescending(x => x.Amount).ToList()
        };

        var tracked = await db.Products.AsNoTracking().Where(p => !p.IsDeleted && p.IsActive && p.TrackInventory).ToListAsync();
        r.LowStock = tracked.Where(p => p.QuantityOnHand <= p.ReorderLevel).OrderBy(p => p.QuantityOnHand).Take(25).ToList();
        return r;
    });

    /// <summary>Line-level CSV of every sale in the range (for the accountant).</summary>
    public async Task ExportCsvAsync(DateTime fromLocal, DateTime toLocal, string path)
    {
        var from = fromLocal.ToUniversalTime();
        var to = toLocal.ToUniversalTime();
        var sales = await data.ReadAsync(db => db.Sales.AsNoTracking().Include(s => s.Lines).Include(s => s.Payments)
            .Where(s => s.CreatedUtc >= from && s.CreatedUtc < to).OrderBy(s => s.CreatedUtc).ToListAsync());

        await using var w = new StreamWriter(path);
        await w.WriteLineAsync("Receipt,Date,Status,Cashier,Customer,Item,SKU,Qty,UnitPrice,Discount,Tax,LineTotal,SaleTotal,Payment");
        foreach (var s in sales)
        {
            var pay = string.Join(" + ", s.Payments.Select(p => $"{p.Method} {p.Amount:0.00}"));
            foreach (var l in s.Lines)
                await w.WriteLineAsync(string.Join(",", Csv(s.Number), s.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), s.Status,
                    Csv(s.EmployeeName), Csv(s.CustomerName), Csv(l.Name), Csv(l.Sku), l.Quantity, l.UnitPrice + l.ModifiersTotal, l.Discount, l.Tax, l.LineTotal, s.Total, Csv(pay)));
        }
    }

    static string Csv(string v) => v.Contains(',') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
}
