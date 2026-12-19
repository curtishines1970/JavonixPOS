using Avalonia.Data.Converters;
using Avalonia.Media;

namespace JavonixPOS.App.Services;

/// <summary>Plain-English names for settings shown in drop-downs.</summary>
public static class Labels
{
    static readonly Dictionary<string, string> Text = new()
    {
        // printers
        ["None"] = "None",
        ["Network"] = "Network printer (IP address)",
        ["WindowsPrinter"] = "USB printer installed in Windows",
        ["Serial"] = "Serial / COM port",
        ["SystemQueue"] = "Printer queue (Mac / Linux)",
        ["ViaMainRegister"] = "Use the main register's printer",
        // drawers
        ["ThroughPrinter"] = "Plugged into the receipt printer",
        // card
        ["StripeTerminal"] = "Stripe reader (Stripe account)",
        ["ExternalReader"] = "Your own card machine (Square, Clover, bank, Tap to Pay…)",
        // tax
        ["StoreDefault"] = "Store's normal sales tax",
        ["Exempt"] = "No tax",
        ["SpecificRate"] = "A specific rate",
        // promotions
        ["PercentOff"] = "Percent off",
        ["AmountOff"] = "Dollars off",
        ["BuyXGetY"] = "Buy X, get Y",
        ["WholeOrder"] = "Whole order",
        ["Category"] = "A category",
        ["Product"] = "One item",
        // roles
        ["Cashier"] = "Cashier — sells only",
        ["Manager"] = "Manager — back office, refunds, discounts",
        ["Owner"] = "Owner — everything",
        // business
        ["RetailStore"] = "Retail store",
        ["FireworksStand"] = "Fireworks stand",
        ["FoodTruck"] = "Food truck",
        ["Restaurant"] = "Restaurant",
        ["PopUpOrMarket"] = "Pop-up / market",
        ["Other"] = "Other",
    };

    public static readonly IValueConverter Enum = new FuncValueConverter<object?, string>(v =>
        v == null ? "" : Text.TryGetValue(v.ToString()!, out var t) ? t : v.ToString()!);

    public static readonly IValueConverter Brush = new FuncValueConverter<string?, IBrush>(hex => ThemeService.BrushFrom(hex));

    public static readonly IValueConverter DimWhenTrue = new FuncValueConverter<bool, double>(b => b ? 0.55 : 1.0);

    /// <summary>Bar length for the little charts in the back office (fraction 0–1 → pixels).</summary>
    public static readonly IValueConverter BarWidth = new FuncValueConverter<double, double>(f => Math.Max(4, f * 220));
}
