using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;

namespace JavonixPOS.App.ViewModels;

public sealed partial class CategoryChip : ObservableObject
{
    public Category? Category { get; }
    public string Name => Category?.Name ?? "All items";
    public IBrush Brush => ThemeService.BrushFrom(Category?.Color, "#1C1B19");
    [ObservableProperty] private bool _isSelected;
    public CategoryChip(Category? c) => Category = c;
}

public sealed class ProductTile
{
    public required Product Product { get; init; }
    public required IBrush Stripe { get; init; }
    /// <summary>The button face: a soft gradient of the item/category color (or plain white when colors are off).</summary>
    public required IBrush Face { get; init; }
    public required IBrush Text { get; init; }
    public double Size { get; init; } = 140;
    public bool ShowStock { get; init; }
    public string Name => Product.Name;
    public string Price => Product.OpenPrice ? "Enter price" : Product.Price.ToString("C");
    public bool HasStock => ShowStock && Product.TrackInventory;
    public string Stock => Product.QuantityOnHand <= 0 ? "Out" : $"{Product.QuantityOnHand:0.##} left";
    public bool IsLow => Product.TrackInventory && Product.QuantityOnHand <= Product.ReorderLevel;
    public IBrush StockBrush => Product.QuantityOnHand <= 0 ? Brushes.IndianRed : IsLow ? Brushes.DarkOrange : Brushes.Gray;
    public bool IsAgeRestricted => Product.MinimumAge > 0;
    public string AgeBadge => $"{Product.MinimumAge}+";
}

public sealed partial class CartLine : ObservableObject
{
    public Guid LineId { get; } = Guid.NewGuid();
    public Product? Product { get; init; }
    public required string Name { get; init; }
    public string Sku { get; init; } = "";
    public Guid? CategoryId { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal TaxRatePercent { get; init; }
    public List<ProductModifier> Modifiers { get; init; } = new();
    public decimal ModifiersTotal => Modifiers.Sum(m => m.PriceDelta);
    public string ModifiersText => string.Join(", ", Modifiers.Select(m => m.PriceDelta == 0 ? m.Name : $"{m.Name} (+{m.PriceDelta:C})"));
    public bool HasModifiers => Modifiers.Count > 0;

    [ObservableProperty] private decimal _quantity = 1;
    [ObservableProperty] private decimal _manualDiscount;
    [ObservableProperty] private string _note = "";

    // filled in by pricing
    [ObservableProperty] private decimal _total;
    [ObservableProperty] private decimal _discount;
    [ObservableProperty] private decimal _tax;
    [ObservableProperty] private string _promotionName = "";

    public string QuantityText => Quantity == 1 ? "" : $"{Quantity:0.##} ×";
    public string UnitText => $"{UnitPrice + ModifiersTotal:C} each";
    public string GrossText => ((UnitPrice + ModifiersTotal) * Quantity).ToString("C");
    public bool HasDiscount => Discount > 0;
    public string DiscountText => PromotionName.Length > 0 ? $"{PromotionName} −{Discount:C}" : $"Discount −{Discount:C}";
    public bool HasNote => Note.Length > 0;

    partial void OnQuantityChanged(decimal value) { OnPropertyChanged(nameof(QuantityText)); OnPropertyChanged(nameof(GrossText)); }
    partial void OnDiscountChanged(decimal value) { OnPropertyChanged(nameof(HasDiscount)); OnPropertyChanged(nameof(DiscountText)); }
    partial void OnPromotionNameChanged(string value) => OnPropertyChanged(nameof(DiscountText));
    partial void OnNoteChanged(string value) => OnPropertyChanged(nameof(HasNote));

    /// <summary>Same product with the same add-ons can simply have its quantity raised.</summary>
    public bool CanMergeWith(Product p) =>
        Product?.Id == p.Id && Modifiers.Count == 0 && !p.OpenPrice && Note.Length == 0 && ManualDiscount == 0;
}

public sealed partial class ModifierChoice : ObservableObject
{
    public required ProductModifier Modifier { get; init; }
    public string Display => Modifier.PriceDelta == 0 ? Modifier.Name : $"{Modifier.Name}  +{Modifier.PriceDelta:C}";
    [ObservableProperty] private bool _isSelected;
}

/// <summary>A parked cart (customer stepped away, food order waiting…).</summary>
public sealed class HeldOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Label { get; set; } = "";
    public DateTime CreatedLocal { get; set; } = DateTime.Now;
    public Guid? CustomerId { get; set; }
    public string PromoCode { get; set; } = "";
    public List<HeldLine> Lines { get; set; } = new();
    public decimal Total { get; set; }
    public string Summary => $"{Lines.Sum(l => l.Quantity):0.##} items · {Total:C} · {CreatedLocal:h:mm tt}";
}

public sealed class HeldLine
{
    public Guid? ProductId { get; set; }
    public string Name { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal ManualDiscount { get; set; }
    public string Note { get; set; } = "";
    public List<Guid> ModifierIds { get; set; } = new();
}
