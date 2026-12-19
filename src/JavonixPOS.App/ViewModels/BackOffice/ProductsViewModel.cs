using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;

namespace JavonixPOS.App.ViewModels.BackOffice;

public sealed record ProductRow(Product Product, string CategoryName)
{
    public string Name => Product.Name;
    public string Detail => string.Join(" · ", new[] { CategoryName, Product.Sku, Product.TrackInventory ? $"{Product.QuantityOnHand:0.##} on hand" : "" }.Where(s => s.Length > 0));
    public string Price => Product.OpenPrice ? "Open price" : Product.Price.ToString("C");
    public bool IsInactive => !Product.IsActive;
}

public sealed partial class ProductsViewModel : ViewModelBase
{
    List<Product> _all = new();
    public ObservableCollection<ProductRow> Rows { get; } = new();
    public ObservableCollection<Category> Categories { get; } = new();
    public ObservableCollection<TaxRate> Taxes { get; } = new();
    public ObservableCollection<ProductModifier> Modifiers { get; } = new();
    public IReadOnlyList<TaxMode> TaxModes { get; } = Enum.GetValues<TaxMode>();
    public IReadOnlyList<string> Swatches => ThemeService.Swatches;
    public IReadOnlyList<string> Reasons { get; } = ["Received", "Count correction", "Damaged", "Returned to vendor", "Used in store"];

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private Category? _filterCategory;
    [ObservableProperty] private ProductRow? _selectedRow;
    [ObservableProperty] private Product? _edit;
    [ObservableProperty] private bool _isNew;
    [ObservableProperty] private Category? _editCategory;
    [ObservableProperty] private TaxRate? _editTax;
    [ObservableProperty] private TaxMode _editTaxMode;
    [ObservableProperty] private decimal? _startingStock;
    [ObservableProperty] private decimal? _adjustBy;
    [ObservableProperty] private string _adjustReason = "Received";
    [ObservableProperty] private string _newModName = "";
    [ObservableProperty] private decimal? _newModPrice = 0;

    public bool HasEdit => Edit != null;
    public bool ShowSpecificTax => EditTaxMode == TaxMode.SpecificRate;
    public bool ShowStockAdjust => Edit is { TrackInventory: true } && !IsNew;
    public string OnHandText => Edit == null ? "" : $"{Edit.QuantityOnHand:0.##} on hand";

    public ProductsViewModel() => _ = LoadAsync();

    async Task LoadAsync(Guid? select = null)
    {
        _all = await AppServices.Data.GetProductsAsync(includeInactive: true);
        var cats = await AppServices.Data.GetCategoriesAsync();
        Categories.Clear();
        foreach (var c in cats) Categories.Add(c);
        Taxes.Clear();
        foreach (var t in await AppServices.Data.GetTaxRatesAsync()) Taxes.Add(t);
        Filter();
        if (select != null) SelectedRow = Rows.FirstOrDefault(r => r.Product.Id == select);
    }

    partial void OnSearchChanged(string value) => Filter();
    partial void OnFilterCategoryChanged(Category? value) => Filter();

    void Filter()
    {
        var names = Categories.ToDictionary(c => c.Id, c => c.Name);
        IEnumerable<Product> q = _all;
        if (Search.Trim().Length > 0)
            q = q.Where(p => p.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) || p.Sku.Contains(Search, StringComparison.OrdinalIgnoreCase) || p.Barcode.Contains(Search));
        if (FilterCategory != null) q = q.Where(p => p.CategoryId == FilterCategory.Id);
        Rows.Clear();
        foreach (var p in q.OrderBy(p => p.Name))
            Rows.Add(new ProductRow(p, p.CategoryId is { } id && names.TryGetValue(id, out var n) ? n : ""));
    }

    [RelayCommand] void ClearFilter() { Search = ""; FilterCategory = null; }

    partial void OnSelectedRowChanged(ProductRow? value)
    {
        if (value == null) return;
        IsNew = false;
        BeginEdit(Clone(value.Product));
    }

    void BeginEdit(Product p)
    {
        Edit = p;
        EditCategory = Categories.FirstOrDefault(c => c.Id == p.CategoryId);
        EditTaxMode = p.TaxMode;
        EditTax = Taxes.FirstOrDefault(t => t.Id == p.TaxRateId);
        StartingStock = null;
        AdjustBy = null;
        _ = LoadModifiersAsync();
        foreach (var n in new[] { nameof(HasEdit), nameof(ShowStockAdjust), nameof(OnHandText) }) OnPropertyChanged(n);
    }

    async Task LoadModifiersAsync()
    {
        Modifiers.Clear();
        if (Edit == null || IsNew) return;
        foreach (var m in await AppServices.Data.GetModifiersAsync(Edit.Id)) Modifiers.Add(m);
    }

    static Product Clone(Product p) => JsonSerializer.Deserialize<Product>(JsonSerializer.Serialize(p))!;

    partial void OnEditTaxModeChanged(TaxMode value) => OnPropertyChanged(nameof(ShowSpecificTax));

    [RelayCommand]
    void New()
    {
        SelectedRow = null;
        IsNew = true;
        BeginEdit(new Product { CategoryId = FilterCategory?.Id ?? Categories.FirstOrDefault()?.Id, TrackInventory = true });
    }

    [RelayCommand] void PickColor(string hex) { if (Edit != null) { Edit.Color = hex; OnPropertyChanged(nameof(Edit)); var e = Edit; Edit = null; Edit = e; } }

    [RelayCommand]
    async Task SaveAsync()
    {
        if (Edit == null) return;
        if (Edit.Name.Trim().Length == 0) { ShellViewModel.Instance.ShowToast("Give the item a name.", true); return; }
        if (Edit.Barcode.Length > 0 && _all.Any(p => p.Id != Edit.Id && p.Barcode == Edit.Barcode))
        { ShellViewModel.Instance.ShowToast("Another item already uses that barcode.", true); return; }

        Edit.Name = Edit.Name.Trim();
        Edit.CategoryId = EditCategory?.Id;
        Edit.TaxMode = EditTaxMode;
        Edit.TaxRateId = EditTaxMode == TaxMode.SpecificRate ? EditTax?.Id : null;
        var id = Edit.Id;
        bool wasNew = IsNew;
        var starting = StartingStock;
        await AppServices.Data.SaveAsync(Edit);
        if (wasNew && Edit.TrackInventory && starting is > 0)
            await AppServices.Sales.AdjustStockAsync(id, starting.Value, "Starting stock", AppServices.CurrentEmployee?.Name ?? "");
        ShellViewModel.Instance.ShowToast($"Saved {Edit.Name}.");
        IsNew = false;
        await LoadAsync(id);
    }

    [RelayCommand]
    async Task DeleteAsync()
    {
        if (Edit == null || IsNew) return;
        await AppServices.Data.DeleteAsync<Product>(Edit.Id);
        ShellViewModel.Instance.ShowToast($"Removed {Edit.Name}. Past sales keep their history.");
        Edit = null;
        OnPropertyChanged(nameof(HasEdit));
        await LoadAsync();
    }

    [RelayCommand]
    async Task AdjustAsync()
    {
        if (Edit == null || AdjustBy is null or 0) return;
        await AppServices.Sales.AdjustStockAsync(Edit.Id, AdjustBy.Value, AdjustReason, AppServices.CurrentEmployee?.Name ?? "");
        ShellViewModel.Instance.ShowToast($"Stock {(AdjustBy > 0 ? "added" : "removed")}: {Math.Abs(AdjustBy.Value):0.##}.");
        await LoadAsync(Edit.Id);
    }

    [RelayCommand]
    async Task AddModifierAsync()
    {
        if (Edit == null || IsNew) { ShellViewModel.Instance.ShowToast("Save the item first, then add add-ons.", true); return; }
        if (NewModName.Trim().Length == 0) return;
        var m = new ProductModifier { ProductId = Edit.Id, Name = NewModName.Trim(), PriceDelta = NewModPrice ?? 0, SortOrder = Modifiers.Count };
        await AppServices.Data.SaveAsync(m);
        Modifiers.Add(m);
        NewModName = "";
        NewModPrice = 0;
    }

    [RelayCommand]
    async Task RemoveModifierAsync(ProductModifier m)
    {
        await AppServices.Data.DeleteAsync<ProductModifier>(m.Id);
        Modifiers.Remove(m);
    }
}
