using System.Globalization;
using JavonixPOS.Core.Models;

namespace JavonixPOS.Core.Services;

public enum ReceiptAlign { Left, Center, Right }

public sealed record ReceiptLine(string Text, ReceiptAlign Align = ReceiptAlign.Left, bool Bold = false, bool Large = false, bool Rule = false);

/// <summary>A receipt as plain lines; printed by the ESC/POS builder and shown on screen by the app.</summary>
public sealed class ReceiptDocument
{
    public List<ReceiptLine> Lines { get; } = new();
    public bool IncludeLogo { get; set; }
    public bool OpenDrawer { get; set; }

    public static ReceiptDocument ForSale(Sale sale, StoreProfile store, int width = 42, string? title = null)
    {
        var c = CultureInfo.GetCultureInfo("en-US");
        string M(decimal v) => v.ToString("C", c);
        var d = new ReceiptDocument { IncludeLogo = store.PrintLogoOnReceipt && store.LogoPng != null };

        d.Lines.Add(new(store.BusinessName, ReceiptAlign.Center, Bold: true, Large: true));
        foreach (var s in new[] { store.AddressLine, store.CityStateZip, store.Phone }.Where(s => !string.IsNullOrWhiteSpace(s)))
            d.Lines.Add(new(s, ReceiptAlign.Center));
        foreach (var s in store.ReceiptHeader.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            d.Lines.Add(new(s.TrimEnd('\r'), ReceiptAlign.Center));
        if (title != null) d.Lines.Add(new(title, ReceiptAlign.Center, Bold: true));
        d.Lines.Add(new("", Rule: true));

        var local = sale.CreatedUtc.ToLocalTime();
        d.Lines.Add(new(TwoCol($"Receipt {sale.Number}", local.ToString("M/d/yy h:mm tt", c), width)));
        if (!string.IsNullOrEmpty(sale.EmployeeName)) d.Lines.Add(new($"Cashier: {sale.EmployeeName}"));
        if (!string.IsNullOrEmpty(sale.CustomerName)) d.Lines.Add(new($"Customer: {sale.CustomerName}"));
        d.Lines.Add(new("", Rule: true));

        foreach (var l in sale.Lines)
        {
            var qty = l.Quantity == 1 ? "" : $"{l.Quantity.ToString("0.##", c)} x ";
            d.Lines.Add(new(TwoCol(qty + l.Name, M((l.UnitPrice + l.ModifiersTotal) * l.Quantity), width)));
            if (!string.IsNullOrEmpty(l.ModifiersText)) d.Lines.Add(new("   " + l.ModifiersText));
            if (l.Discount > 0) d.Lines.Add(new(TwoCol("   Discount", "-" + M(l.Discount), width)));
            if (!string.IsNullOrEmpty(l.Note)) d.Lines.Add(new("   Note: " + l.Note));
        }
        d.Lines.Add(new("", Rule: true));
        d.Lines.Add(new(TwoCol("Subtotal", M(sale.Subtotal), width)));
        if (sale.DiscountTotal > 0) d.Lines.Add(new(TwoCol("Discounts" + (sale.PromoCode.Length > 0 ? $" ({sale.PromoCode})" : ""), "-" + M(sale.DiscountTotal), width)));
        d.Lines.Add(new(TwoCol("Tax", M(sale.TaxTotal), width)));
        if (sale.Tip > 0) d.Lines.Add(new(TwoCol("Tip", M(sale.Tip), width)));
        d.Lines.Add(new(TwoCol("TOTAL", M(sale.Total), width / 2), Bold: true, Large: true));
        d.Lines.Add(new(""));

        foreach (var p in sale.Payments)
        {
            var label = p.Method switch
            {
                PaymentMethod.Cash => "Cash",
                PaymentMethod.Card or PaymentMethod.ExternalCard => string.IsNullOrEmpty(p.Last4) ? "Card" : $"{(p.CardBrand.Length > 0 ? p.CardBrand : "Card")} ****{p.Last4}",
                _ => string.IsNullOrEmpty(p.Provider) ? "Other" : p.Provider
            };
            d.Lines.Add(new(TwoCol(label, M(p.Method == PaymentMethod.Cash ? p.Tendered : p.Amount), width)));
            if (p.Change > 0) d.Lines.Add(new(TwoCol("Change", M(p.Change), width), Bold: true));
            if (!string.IsNullOrEmpty(p.AuthCode)) d.Lines.Add(new($"   Auth {p.AuthCode}"));
        }

        if (sale.PointsEarned > 0 || sale.PointsRedeemed > 0)
        {
            d.Lines.Add(new(""));
            if (sale.PointsRedeemed > 0) d.Lines.Add(new($"Points redeemed: {sale.PointsRedeemed}"));
            if (sale.PointsEarned > 0) d.Lines.Add(new($"Points earned: {sale.PointsEarned}"));
        }
        if (sale.Status != SaleStatus.Completed) d.Lines.Add(new($"*** {sale.Status.ToString().ToUpperInvariant()} ***", ReceiptAlign.Center, Bold: true));

        d.Lines.Add(new(""));
        foreach (var s in store.ReceiptFooter.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            d.Lines.Add(new(s.TrimEnd('\r'), ReceiptAlign.Center));
        d.OpenDrawer = sale.Payments.Any(p => p.Method == PaymentMethod.Cash);
        return d;
    }

    public static string TwoCol(string left, string right, int width)
    {
        if (left.Length + right.Length + 1 > width)
            left = left[..Math.Max(0, width - right.Length - 2)] + ".";
        return left + new string(' ', Math.Max(1, width - left.Length - right.Length)) + right;
    }
}
