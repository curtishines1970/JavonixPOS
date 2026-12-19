using System.Globalization;
using System.Net;
using System.Text;
using JavonixPOS.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace JavonixPOS.Infrastructure.Data;

/// <summary>One combined tax rate charged during the period (e.g. 8.25% = state + city), or 0% = not taxed.</summary>
public sealed record TaxRateRow(decimal RatePercent, string Label, decimal Sales, decimal Tax, int Lines);

/// <summary>The part of the tax that belongs to one rate you file separately (state, county, city…).</summary>
public sealed record TaxAuthorityRow(string Name, decimal RatePercent, decimal TaxableSales, decimal Tax);

public sealed record TaxMonthRow(string Month, int Sales, decimal NetSales, decimal TaxableSales, decimal NonTaxableSales, decimal Tax);

/// <summary>
/// Everything a store owner needs to file sales tax for a period (usually a quarter).
/// Only completed sales count. Refunded and voided sales are listed separately and are not in the totals.
/// </summary>
public sealed class TaxReport
{
    public DateTime FromLocal { get; set; }
    public DateTime ToLocal { get; set; }          // exclusive
    public bool PricesIncludeTax { get; set; }
    public int SaleCount { get; set; }
    public decimal GrossSales { get; set; }        // before discounts, before tax
    public decimal Discounts { get; set; }
    public decimal NetSales { get; set; }          // after discounts, before tax  (= taxable + non-taxable)
    public decimal TaxableSales { get; set; }
    public decimal NonTaxableSales { get; set; }
    public decimal TaxCollected { get; set; }
    public decimal Tips { get; set; }              // not sales; shown so the deposits reconcile
    public decimal TotalCollected { get; set; }    // net + tax + tips
    public int RefundedCount { get; set; }
    public decimal RefundedTax { get; set; }
    public decimal RefundedTotal { get; set; }
    public List<TaxRateRow> ByRate { get; set; } = new();
    public List<TaxAuthorityRow> ByAuthority { get; set; } = new();
    public List<TaxMonthRow> ByMonth { get; set; } = new();
    public List<string> Notes { get; set; } = new();

    public string PeriodText => $"{FromLocal:MMM d, yyyy} – {ToLocal.AddDays(-1):MMM d, yyyy}";
    static string M(decimal v) => v.ToString("C", CultureInfo.GetCultureInfo("en-US"));
    static string P(decimal v) => v.ToString("0.###", CultureInfo.InvariantCulture) + "%";

    // ------------------------------------------------------------------ build
    public static async Task<TaxReport> BuildAsync(PosData data, DateTime fromLocal, DateTime toLocalExclusive)
    {
        var from = fromLocal.ToUniversalTime();
        var to = toLocalExclusive.ToUniversalTime();
        var (sales, rates, store) = await data.ReadAsync(async db => (
            await db.Sales.AsNoTracking().Include(s => s.Lines).Where(s => s.CreatedUtc >= from && s.CreatedUtc < to).ToListAsync(),
            await db.TaxRates.AsNoTracking().Where(t => !t.IsDeleted).ToListAsync(),
            await db.Store.AsNoTracking().FirstOrDefaultAsync()));

        var done = sales.Where(s => s.Status == SaleStatus.Completed).ToList();
        var lines = done.SelectMany(s => s.Lines).ToList();
        static decimal Net(SaleLine l) => l.LineTotal - l.Tax;            // works for tax-included and tax-added prices

        var r = new TaxReport
        {
            FromLocal = fromLocal, ToLocal = toLocalExclusive,
            PricesIncludeTax = store?.PricesIncludeTax ?? false,
            SaleCount = done.Count,
            GrossSales = done.Sum(s => s.Subtotal),
            Discounts = done.Sum(s => s.DiscountTotal),
            NetSales = lines.Sum(Net),
            TaxableSales = lines.Where(l => l.TaxRatePercent > 0).Sum(Net),
            NonTaxableSales = lines.Where(l => l.TaxRatePercent <= 0).Sum(Net),
            TaxCollected = done.Sum(s => s.TaxTotal),
            Tips = done.Sum(s => s.Tip),
            TotalCollected = done.Sum(s => s.Total),
            RefundedCount = sales.Count(s => s.Status is SaleStatus.Refunded or SaleStatus.Voided),
            RefundedTax = sales.Where(s => s.Status is SaleStatus.Refunded or SaleStatus.Voided).Sum(s => s.TaxTotal),
            RefundedTotal = sales.Where(s => s.Status is SaleStatus.Refunded or SaleStatus.Voided).Sum(s => s.Total),
        };

        // ---- by combined rate
        var defaults = rates.Where(t => t.IsActive && t.IsDefault && t.RatePercent > 0).ToList();
        decimal defaultSum = defaults.Sum(t => t.RatePercent);
        string LabelFor(decimal pct)
        {
            if (pct <= 0) return "Not taxed (tax-free items)";
            if (defaults.Count > 0 && pct == defaultSum)
                return defaults.Count == 1 ? defaults[0].Name : string.Join(" + ", defaults.Select(d => $"{d.Name} {P(d.RatePercent)}"));
            var single = rates.FirstOrDefault(t => t.RatePercent == pct);
            return single?.Name ?? $"{P(pct)} rate";
        }
        r.ByRate = lines.GroupBy(l => l.TaxRatePercent).OrderByDescending(g => g.Key)
            .Select(g => new TaxRateRow(g.Key, LabelFor(g.Key), g.Sum(Net), g.Sum(l => l.Tax), g.Count())).ToList();

        // ---- split the tax by the rates you file (state, county, city…), using today's tax setup
        var authority = new Dictionary<string, (decimal Rate, decimal Sales, decimal Tax)>();
        void Add(string name, decimal rate, decimal sales, decimal tax)
        {
            var cur = authority.GetValueOrDefault(name);
            authority[name] = (rate, cur.Sales + sales, cur.Tax + tax);
        }
        foreach (var row in r.ByRate.Where(x => x.RatePercent > 0))
        {
            if (defaults.Count > 1 && row.RatePercent == defaultSum)
            {
                decimal assigned = 0;
                for (int i = 0; i < defaults.Count; i++)
                {
                    var share = i == defaults.Count - 1 ? row.Tax - assigned : Math.Round(row.Tax * defaults[i].RatePercent / defaultSum, 2);
                    assigned += share;
                    Add(defaults[i].Name, defaults[i].RatePercent, row.Sales, share);
                }
            }
            else
            {
                var name = row.RatePercent == defaultSum && defaults.Count == 1 ? defaults[0].Name
                         : rates.FirstOrDefault(t => t.RatePercent == row.RatePercent)?.Name ?? $"{P(row.RatePercent)} rate";
                Add(name, row.RatePercent, row.Sales, row.Tax);
            }
        }
        r.ByAuthority = authority.Select(kv => new TaxAuthorityRow(kv.Key, kv.Value.Rate, kv.Value.Sales, kv.Value.Tax))
            .OrderByDescending(a => a.Tax).ToList();
        if (r.ByRate.Any(x => x.RatePercent > 0 && x.RatePercent != defaultSum && rates.All(t => t.RatePercent != x.RatePercent)))
            r.Notes.Add("Some sales used a tax rate that is no longer set up (it was changed or deleted during the period). They are listed under their percentage.");
        if (defaults.Count > 1)
            r.Notes.Add("Tax for stacked rates is split between them in proportion to each rate, using today's rates in Back office → Taxes.");

        // ---- by month (quarterly filers can check each month)
        r.ByMonth = done.GroupBy(s => new DateTime(s.CreatedUtc.ToLocalTime().Year, s.CreatedUtc.ToLocalTime().Month, 1)).OrderBy(g => g.Key)
            .Select(g =>
            {
                var ls = g.SelectMany(s => s.Lines).ToList();
                return new TaxMonthRow(g.Key.ToString("MMMM yyyy"), g.Count(), ls.Sum(Net),
                    ls.Where(l => l.TaxRatePercent > 0).Sum(Net), ls.Where(l => l.TaxRatePercent <= 0).Sum(Net), g.Sum(s => s.TaxTotal));
            }).ToList();

        if (r.RefundedCount > 0)
            r.Notes.Add($"{r.RefundedCount} refunded or voided sale(s) in this period are left out of the totals ({M(r.RefundedTotal)}, of which {M(r.RefundedTax)} tax).");
        return r;
    }

    // ------------------------------------------------------------------ CSV (for the accountant / spreadsheet)
    public string ToCsv(string businessName)
    {
        var sb = new StringBuilder();
        void L(params object[] cells) => sb.AppendLine(string.Join(",", cells.Select(c => Csv(Convert.ToString(c, CultureInfo.InvariantCulture) ?? ""))));
        L("Sales tax report", businessName);
        L("Period", PeriodText);
        L("Prices include tax", PricesIncludeTax ? "Yes" : "No");
        L();
        L("Summary", "Amount");
        L("Sales (count)", SaleCount);
        L("Gross sales", GrossSales); L("Discounts", -Discounts); L("Net sales (before tax)", NetSales);
        L("Taxable sales", TaxableSales); L("Non-taxable sales", NonTaxableSales);
        L("Sales tax collected", TaxCollected); L("Tips (not sales)", Tips); L("Total collected", TotalCollected);
        L("Refunded/voided sales left out", RefundedCount); L("Refunded/voided total", RefundedTotal); L("Refunded/voided tax", RefundedTax);
        L();
        L("Tax by rate", "Rate %", "Sales (before tax)", "Tax", "Lines");
        foreach (var x in ByRate) L(x.Label, x.RatePercent, x.Sales, x.Tax, x.Lines);
        L();
        L("Tax by rate you file", "Rate %", "Taxable sales", "Tax");
        foreach (var x in ByAuthority) L(x.Name, x.RatePercent, x.TaxableSales, x.Tax);
        L();
        L("Month", "Sales", "Net sales", "Taxable", "Non-taxable", "Tax");
        foreach (var x in ByMonth) L(x.Month, x.Sales, x.NetSales, x.TaxableSales, x.NonTaxableSales, x.Tax);
        if (Notes.Count > 0) { L(); foreach (var n in Notes) L("Note", n); }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ printable page (opens in the browser → Print / Save as PDF)
    public string ToHtml(StoreProfile store, string generatedBy)
    {
        static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        var address = string.Join(", ", new[] { store.AddressLine, store.CityStateZip }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var taxType = PricesIncludeTax ? "include" : "exclude";
        sb.Append($$"""
            <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>Sales tax report — {{H(store.BusinessName)}} — {{H(PeriodText)}}</title>
            <style>
              body{font:14px/1.5 "Segoe UI",system-ui,-apple-system,sans-serif;color:#15171C;max-width:880px;margin:32px auto;padding:0 24px}
              h1{font-size:26px;margin:0}h2{font-size:15px;text-transform:uppercase;letter-spacing:.08em;color:#6E6B66;margin:28px 0 8px}
              .sub{color:#6E6B66;margin:4px 0 20px}.kpis{display:grid;grid-template-columns:repeat(4,1fr);gap:10px}
              .k{border:1px solid #E3DFD7;border-radius:10px;padding:12px}.k b{display:block;font-size:20px}.k span{color:#6E6B66;font-size:12px}
              .k.hl{background:#1F4D3A;color:#fff;border-color:#1F4D3A}.k.hl span{color:#cfe3d8}
              table{width:100%;border-collapse:collapse}th,td{padding:8px 10px;border-bottom:1px solid #E3DFD7;text-align:right}
              th:first-child,td:first-child{text-align:left}th{font-size:12px;color:#6E6B66;text-transform:uppercase;letter-spacing:.06em}
              tr.total td{font-weight:700;border-top:2px solid #15171C}.note{background:#FBF0DC;border-radius:8px;padding:10px 12px;margin:6px 0;font-size:13px}
              .foot{margin-top:28px;color:#6E6B66;font-size:12px}@media print{body{margin:0}.noprint{display:none} }
              button{font:600 14px inherit;padding:10px 16px;border-radius:10px;border:0;background:#1F4D3A;color:#fff;cursor:pointer}
            </style></head><body>
            <p class="noprint" style="text-align:right"><button onclick="print()">Print or save as PDF</button></p>
            <h1>Sales tax report</h1>
            <p class="sub"><b>{{H(store.BusinessName)}}</b> · {{H(address)}}<br>{{H(PeriodText)}} · prices {{taxType}} tax</p>
            <div class="kpis">
              <div class="k"><span>Net sales (before tax)</span><b>{{M(NetSales)}}</b></div>
              <div class="k"><span>Taxable sales</span><b>{{M(TaxableSales)}}</b></div>
              <div class="k"><span>Non-taxable sales</span><b>{{M(NonTaxableSales)}}</b></div>
              <div class="k hl"><span>Sales tax collected</span><b>{{M(TaxCollected)}}</b></div>
            </div>
            <h2>Summary</h2><table>
            <tr><td>Sales</td><td>{{SaleCount}}</td></tr>
            <tr><td>Gross sales</td><td>{{M(GrossSales)}}</td></tr>
            <tr><td>Discounts</td><td>−{{M(Discounts)}}</td></tr>
            <tr><td>Net sales (before tax)</td><td>{{M(NetSales)}}</td></tr>
            <tr><td>Sales tax collected</td><td>{{M(TaxCollected)}}</td></tr>
            <tr><td>Tips (not sales, not taxed)</td><td>{{M(Tips)}}</td></tr>
            <tr class="total"><td>Total collected</td><td>{{M(TotalCollected)}}</td></tr></table>
            <h2>Tax by rate</h2><table><tr><th>Rate</th><th>%</th><th>Sales before tax</th><th>Tax</th></tr>
            """);
        foreach (var x in ByRate) sb.Append($"<tr><td>{H(x.Label)}</td><td>{P(x.RatePercent)}</td><td>{M(x.Sales)}</td><td>{M(x.Tax)}</td></tr>");
        sb.Append($"<tr class=\"total\"><td>Total</td><td></td><td>{M(NetSales)}</td><td>{M(TaxCollected)}</td></tr></table>");
        if (ByAuthority.Count > 0)
        {
            sb.Append("<h2>Tax by rate you file</h2><table><tr><th>Tax</th><th>%</th><th>Taxable sales</th><th>Tax due</th></tr>");
            foreach (var x in ByAuthority) sb.Append($"<tr><td>{H(x.Name)}</td><td>{P(x.RatePercent)}</td><td>{M(x.TaxableSales)}</td><td>{M(x.Tax)}</td></tr>");
            sb.Append($"<tr class=\"total\"><td>Total</td><td></td><td></td><td>{M(ByAuthority.Sum(a => a.Tax))}</td></tr></table>");
        }
        sb.Append("<h2>By month</h2><table><tr><th>Month</th><th>Sales</th><th>Net sales</th><th>Taxable</th><th>Non-taxable</th><th>Tax</th></tr>");
        foreach (var x in ByMonth) sb.Append($"<tr><td>{H(x.Month)}</td><td>{x.Sales}</td><td>{M(x.NetSales)}</td><td>{M(x.TaxableSales)}</td><td>{M(x.NonTaxableSales)}</td><td>{M(x.Tax)}</td></tr>");
        sb.Append($"<tr class=\"total\"><td>Total</td><td>{SaleCount}</td><td>{M(NetSales)}</td><td>{M(TaxableSales)}</td><td>{M(NonTaxableSales)}</td><td>{M(TaxCollected)}</td></tr></table>");
        if (Notes.Count > 0) { sb.Append("<h2>Notes</h2>"); foreach (var n in Notes) sb.Append($"<div class=\"note\">{H(n)}</div>"); }
        sb.Append($"<p class=\"foot\">Made by JavonixPOS on {DateTime.Now:MMMM d, yyyy h:mm tt} by {H(generatedBy)}. Only completed sales are counted. " +
                  "JavonixPOS charges the rates you set up; check them and your filing with your state tax office or accountant.</p></body></html>");
        return sb.ToString();
    }

    static string Csv(string v) => v.Contains(',') || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
}
