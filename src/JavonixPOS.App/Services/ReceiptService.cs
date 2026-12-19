using JavonixPOS.Core.Models;
using JavonixPOS.Core.Services;
using JavonixPOS.Infrastructure.Data;
using JavonixPOS.Infrastructure.Hardware;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.App.Services;

public static class ReceiptService
{
    static MonoImage? _logo;
    static byte[]? _logoSource;

    static MonoImage? Logo(StoreProfile store)
    {
        if (!ReferenceEquals(_logoSource, store.LogoPng)) { _logo = ImageTools.ToMono(store.LogoPng); _logoSource = store.LogoPng; }
        return _logo;
    }

    /// <summary>Prints a sale receipt; returns an error message for the cashier, or null when it worked.</summary>
    public static async Task<string?> PrintSaleAsync(Sale sale, bool openDrawer, string? title = null)
    {
        var station = AppServices.Station;
        if (!AppServices.Printer.IsConfigured) return openDrawer ? await OpenDrawerAsync() : "No receipt printer is set up (Back office → Hardware).";
        try
        {
            var doc = ReceiptDocument.ForSale(sale, AppServices.Store, station.CharsPerLine, title);
            bool kick = openDrawer && station.Drawer == DrawerKind.ThroughPrinter;
            var bytes = new EscPosBuilder().Receipt(doc, station.CharsPerLine, Logo(AppServices.Store), station.CutPaper, kick).ToArray();
            await AppServices.Printer.SendAsync(bytes);
            if (openDrawer && station.Drawer == DrawerKind.Serial) await AppServices.Printer.OpenDrawerAsync();
            return null;
        }
        catch (Exception e)
        {
            AppPaths.Log("Print failed: " + e);
            return "The receipt didn't print: " + e.Message;
        }
    }

    public static async Task<string?> OpenDrawerAsync()
    {
        try { await AppServices.Printer.OpenDrawerAsync(); return null; }
        catch (Exception e) { return "The cash drawer didn't open: " + e.Message; }
    }

    /// <summary>End-of-day ("Z") report on receipt paper.</summary>
    public static async Task<string?> PrintSummaryAsync(SalesSummary s, string title, Shift? shift = null, decimal? expectedCash = null)
    {
        int w = AppServices.Station.CharsPerLine;
        string M(decimal v) => v.ToString("C");
        var b = new EscPosBuilder().Init().Align(ReceiptAlign.Center).Bold(true).Large(true).Line(title).Large(false).Bold(false)
            .Line(AppServices.Store.BusinessName).Line($"{s.FromLocal:g} – {s.ToLocal:g}").Align(ReceiptAlign.Left).Line(new string('-', w));
        void Row(string l, string r) => b.Line(ReceiptDocument.TwoCol(l, r, w));
        Row("Sales", s.SaleCount.ToString());
        Row("Gross", M(s.Gross));
        Row("Discounts", "-" + M(s.Discounts));
        Row("Tax collected", M(s.Tax));
        if (s.Tips > 0) Row("Tips", M(s.Tips));
        b.Bold(true); Row("Net total", M(s.Net)); b.Bold(false);
        if (s.Refunds > 0) Row("Refunds", M(s.Refunds));
        b.Line(new string('-', w));
        foreach (var p in s.ByPayment) Row($"{p.Name} ({p.Quantity:0})", M(p.Amount));
        if (shift != null && expectedCash != null)
        {
            b.Line(new string('-', w));
            Row("Opening cash", M(shift.OpeningCash));
            Row("Expected in drawer", M(expectedCash.Value));
            if (shift.CountedCash is { } counted)
            {
                Row("Counted", M(counted));
                Row("Over / short", M(counted - expectedCash.Value));
            }
        }
        b.Line(new string('-', w)).Line("Top items");
        foreach (var t in s.TopProducts.Take(8)) Row($"{t.Quantity:0.##} {t.Name}", M(t.Amount));
        b.Feed(4);
        if (AppServices.Station.CutPaper) b.Cut();
        try { await AppServices.Printer.SendAsync(b.ToArray()); return null; }
        catch (Exception e) { return "The report didn't print: " + e.Message; }
    }

    /// <summary>Sales tax report on receipt paper (the full-page version opens in the browser).</summary>
    public static async Task<string?> PrintTaxReportAsync(TaxReport r)
    {
        int w = AppServices.Station.CharsPerLine;
        string M(decimal v) => v.ToString("C");
        var b = new EscPosBuilder().Init().Align(ReceiptAlign.Center).Bold(true).Large(true).Line("SALES TAX").Large(false).Bold(false)
            .Line(AppServices.Store.BusinessName).Line(r.PeriodText).Align(ReceiptAlign.Left).Line(new string('-', w));
        void Row(string l, string rt) => b.Line(ReceiptDocument.TwoCol(l, rt, w));
        Row("Sales", r.SaleCount.ToString());
        Row("Net sales (pre-tax)", M(r.NetSales));
        Row("Taxable sales", M(r.TaxableSales));
        Row("Non-taxable sales", M(r.NonTaxableSales));
        b.Bold(true); Row("Tax collected", M(r.TaxCollected)); b.Bold(false);
        b.Line(new string('-', w)).Line("By rate");
        foreach (var x in r.ByRate) Row($"{x.RatePercent:0.###}% {x.Label}", M(x.Tax));
        if (r.ByAuthority.Count > 1)
        {
            b.Line(new string('-', w)).Line("By rate you file");
            foreach (var x in r.ByAuthority) Row(x.Name, M(x.Tax));
        }
        b.Line(new string('-', w));
        foreach (var x in r.ByMonth) Row(x.Month, M(x.Tax));
        if (r.RefundedCount > 0) { b.Line(new string('-', w)); Row("Refunded (not counted)", r.RefundedCount.ToString()); }
        b.Feed(4);
        if (AppServices.Station.CutPaper) b.Cut();
        try { await AppServices.Printer.SendAsync(b.ToArray()); return null; }
        catch (Exception e) { return "The report didn't print: " + e.Message; }
    }
}
