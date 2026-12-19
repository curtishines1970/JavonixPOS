using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using JavonixPOS.App.Services;

namespace JavonixPOS.App.ViewModels;

public sealed record DisplayLine(string Name, string Detail, string Amount);

/// <summary>What the customer sees on a second screen facing them: their items, the total, and a thank-you.</summary>
public sealed partial class CustomerDisplayViewModel : ObservableObject
{
    public ObservableCollection<DisplayLine> Lines { get; } = new();
    [ObservableProperty] private string _storeName = "";
    [ObservableProperty] private Bitmap? _logo;
    [ObservableProperty] private string _headline = "Welcome";
    [ObservableProperty] private string _total = "";
    [ObservableProperty] private string _savings = "";
    [ObservableProperty] private string _tax = "";
    [ObservableProperty] private bool _isIdle = true;
}

public static class CustomerDisplay
{
    public static CustomerDisplayViewModel Model { get; } = new();

    public static void Update(SellViewModel sell)
    {
        var m = Model;
        m.StoreName = AppServices.Store.BusinessName;
        m.Logo ??= ImageTools.ToBitmap(AppServices.Store.LogoPng);
        m.Lines.Clear();
        foreach (var l in sell.Cart)
            m.Lines.Add(new DisplayLine(l.Name, (l.Quantity != 1 ? $"{l.Quantity:0.##} × {l.UnitPrice + l.ModifiersTotal:C}" : "") + (l.HasModifiers ? "  " + l.ModifiersText : ""), l.Total.ToString("C")));
        m.IsIdle = sell.Cart.Count == 0;
        m.Headline = m.IsIdle ? $"Welcome to {m.StoreName}" : "Your order";
        m.Total = sell.Total.ToString("C");
        m.Tax = sell.TaxTotal > 0 ? $"Includes {sell.TaxTotal:C} tax" : "";
        m.Savings = sell.DiscountTotal > 0 ? $"You saved {sell.DiscountTotal:C}" : "";
    }

    public static void ShowTotal(decimal remaining)
    {
        Model.Headline = "Amount due";
        Model.Total = remaining.ToString("C");
    }

    public static void ThankYou(decimal change)
    {
        Model.Lines.Clear();
        Model.IsIdle = true;
        Model.Headline = "Thank you!";
        Model.Total = change > 0 ? $"Change {change:C}" : "";
        Model.Savings = "";
        Model.Tax = "";
    }
}
