using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;
using JavonixPOS.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace JavonixPOS.App.ViewModels.BackOffice;

/// <summary>List on the left, form on the right — the pattern every simple back-office page shares.</summary>
public abstract partial class ListEditorViewModel<T> : ViewModelBase where T : class, ISyncEntity, new()
{
    public ObservableCollection<T> Items { get; } = new();
    [ObservableProperty] private T? _selected;
    [ObservableProperty] private T? _edit;
    [ObservableProperty] private bool _isNew;
    public bool HasEdit => Edit != null;

    protected ListEditorViewModel() => _ = ReloadAsync();

    protected abstract Task<List<T>> LoadAsync();
    protected virtual string? Validate(T item) => null;
    protected virtual string Describe(T item) => "item";
    protected virtual T CreateNew() => new();
    protected virtual void OnEditing(T item) { }
    protected virtual Task BeforeSaveAsync(T item) => Task.CompletedTask;

    public async Task ReloadAsync(Guid? select = null)
    {
        Items.Clear();
        foreach (var i in await LoadAsync()) Items.Add(i);
        if (select != null) Selected = Items.FirstOrDefault(i => i.Id == select);
    }

    partial void OnSelectedChanged(T? value)
    {
        if (value == null) return;
        IsNew = false;
        Edit = JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value));
        OnEditing(Edit!);
    }

    partial void OnEditChanged(T? value) => OnPropertyChanged(nameof(HasEdit));

    [RelayCommand]
    void New()
    {
        Selected = null;
        IsNew = true;
        Edit = CreateNew();
        OnEditing(Edit);
    }

    [RelayCommand]
    async Task SaveAsync()
    {
        if (Edit == null) return;
        if (Validate(Edit) is { } problem) { ShellViewModel.Instance.ShowToast(problem, true); return; }
        var id = Edit.Id;
        try
        {
            await BeforeSaveAsync(Edit);
            await AppServices.Data.SaveAsync(Edit);
        }
        catch (Exception e) { ShellViewModel.Instance.ShowToast(e.Message, true); return; }
        ShellViewModel.Instance.ShowToast($"Saved {Describe(Edit)}.");
        IsNew = false;
        await ReloadAsync(id);
    }

    [RelayCommand]
    async Task DeleteAsync()
    {
        if (Edit == null || IsNew) return;
        await AppServices.Data.DeleteAsync<T>(Edit.Id);
        ShellViewModel.Instance.ShowToast($"Removed {Describe(Edit)}.");
        Edit = null;
        await ReloadAsync();
    }

    /// <summary>Re-show the form after a field changed in code (plain model objects don't announce changes).</summary>
    protected void RefreshEdit() { var e = Edit; Edit = null; Edit = e; }
}

// ---------------------------------------------------------------------- categories
public sealed partial class CategoriesViewModel : ListEditorViewModel<Category>
{
    public IReadOnlyList<string> Swatches => ThemeService.Swatches;
    protected override Task<List<Category>> LoadAsync() => AppServices.Data.GetCategoriesAsync();
    protected override string? Validate(Category c) => c.Name.Trim().Length == 0 ? "Give the category a name." : null;
    protected override string Describe(Category c) => c.Name;
    protected override Category CreateNew() => new() { SortOrder = Items.Count, Color = ThemeService.Swatches[Items.Count % ThemeService.Swatches.Length] };

    [RelayCommand] void PickColor(string hex) { if (Edit != null) { Edit.Color = hex; RefreshEdit(); } }
}

// ---------------------------------------------------------------------- taxes
public sealed partial class TaxesViewModel : ListEditorViewModel<TaxRate>
{
    protected override Task<List<TaxRate>> LoadAsync() => AppServices.Data.GetTaxRatesAsync();
    protected override string? Validate(TaxRate t) =>
        t.Name.Trim().Length == 0 ? "Name the tax (it prints on receipts)." : t.RatePercent is < 0 or > 30 ? "The rate should be between 0 and 30%." : null;
    protected override string Describe(TaxRate t) => t.Name;
    protected override TaxRate CreateNew() => new() { Name = "New tax", IsDefault = Items.Count == 0 };
}

// ---------------------------------------------------------------------- promotions
public sealed partial class PromotionsViewModel : ListEditorViewModel<Promotion>
{
    public IReadOnlyList<PromotionType> Types { get; } = Enum.GetValues<PromotionType>();
    public IReadOnlyList<PromotionScope> Scopes { get; } = Enum.GetValues<PromotionScope>();
    public ObservableCollection<Category> Categories { get; } = new();
    public ObservableCollection<Product> Products { get; } = new();

    [ObservableProperty] private PromotionType _editType;
    [ObservableProperty] private PromotionScope _editScope;
    [ObservableProperty] private Category? _editCategory;
    [ObservableProperty] private Product? _editProduct;
    [ObservableProperty] private DateTimeOffset? _startDate;
    [ObservableProperty] private DateTimeOffset? _endDate;

    public bool IsBuyGet => EditType == PromotionType.BuyXGetY;
    public bool ShowCategory => EditScope == PromotionScope.Category;
    public bool ShowProduct => EditScope == PromotionScope.Product;
    public string ValueLabel => EditType switch
    {
        PromotionType.PercentOff => "PERCENT OFF",
        PromotionType.AmountOff => "DOLLARS OFF",
        _ => "PERCENT OFF THE FREE ITEMS (100 = FREE)"
    };

    public PromotionsViewModel() => _ = LoadPickersAsync();

    async Task LoadPickersAsync()
    {
        foreach (var c in await AppServices.Data.GetCategoriesAsync()) Categories.Add(c);
        foreach (var p in await AppServices.Data.GetProductsAsync()) Products.Add(p);
    }

    protected override Task<List<Promotion>> LoadAsync() => AppServices.Data.GetPromotionsAsync();
    protected override string Describe(Promotion p) => p.Name;
    protected override Promotion CreateNew() => new() { Name = "New promotion", Value = 10 };
    protected override string? Validate(Promotion p) =>
        p.Name.Trim().Length == 0 ? "Name the promotion."
        : EditScope == PromotionScope.Category && EditCategory == null ? "Pick the category it applies to."
        : EditScope == PromotionScope.Product && EditProduct == null ? "Pick the item it applies to."
        : EditType == PromotionType.BuyXGetY && EditScope == PromotionScope.WholeOrder ? "Buy X get Y needs a category or an item."
        : null;

    protected override void OnEditing(Promotion p)
    {
        EditType = p.Type;
        EditScope = p.Scope;
        EditCategory = Categories.FirstOrDefault(c => c.Id == p.CategoryId);
        EditProduct = Products.FirstOrDefault(x => x.Id == p.ProductId);
        StartDate = p.StartsUtc?.ToLocalTime() is { } s ? new DateTimeOffset(s) : null;
        EndDate = p.EndsUtc?.ToLocalTime() is { } e ? new DateTimeOffset(e) : null;
    }

    protected override Task BeforeSaveAsync(Promotion p)
    {
        p.Type = EditType;
        p.Scope = EditScope;
        p.CategoryId = EditScope == PromotionScope.Category ? EditCategory?.Id : null;
        p.ProductId = EditScope == PromotionScope.Product ? EditProduct?.Id : null;
        p.Code = p.Code.Trim().ToUpperInvariant();
        p.StartsUtc = StartDate?.Date.ToUniversalTime();
        p.EndsUtc = EndDate?.Date.AddDays(1).AddSeconds(-1).ToUniversalTime();   // through the end of that day
        return Task.CompletedTask;
    }

    partial void OnEditTypeChanged(PromotionType value) { OnPropertyChanged(nameof(IsBuyGet)); OnPropertyChanged(nameof(ValueLabel)); }
    partial void OnEditScopeChanged(PromotionScope value) { OnPropertyChanged(nameof(ShowCategory)); OnPropertyChanged(nameof(ShowProduct)); }
}

// ---------------------------------------------------------------------- customers & loyalty
public sealed partial class CustomersViewModel : ListEditorViewModel<Customer>
{
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private StoreProfile _store = AppServices.Store;
    [ObservableProperty] private decimal? _pointsDelta;
    public bool CanAdjustPoints => AppServices.Station.HostsDatabase;

    protected override async Task<List<Customer>> LoadAsync() =>
        Search.Trim().Length >= 2
            ? await AppServices.Data.SearchCustomersAsync(Search.Trim())
            : await AppServices.Data.ReadAsync(db => db.Customers.AsNoTracking().Where(c => !c.IsDeleted).OrderByDescending(c => c.UpdatedUtc).Take(200).ToListAsync());

    protected override string Describe(Customer c) => c.Name.Length > 0 ? c.Name : c.Phone;
    protected override string? Validate(Customer c) => c.Name.Trim().Length == 0 && c.Phone.Length < 7 ? "Enter a name or phone number." : null;
    protected override Task BeforeSaveAsync(Customer c) { c.Phone = new string(c.Phone.Where(char.IsDigit).ToArray()); c.Name = c.Name.Trim(); return Task.CompletedTask; }

    partial void OnSearchChanged(string value) => _ = ReloadAsync();

    [RelayCommand]
    async Task SaveLoyaltyAsync()
    {
        await AppServices.Data.SaveAsync(Store);
        ShellViewModel.Instance.ShowToast("Rewards program saved.");
    }

    [RelayCommand]
    async Task AdjustPointsAsync()
    {
        if (Edit == null || PointsDelta is null or 0) return;
        await AppServices.Data.AdjustPointsAsync(Edit.Id, (int)PointsDelta.Value);
        PointsDelta = null;
        await ReloadAsync(Edit.Id);
    }
}

// ---------------------------------------------------------------------- employees
public sealed partial class EmployeesViewModel : ListEditorViewModel<Employee>
{
    public IReadOnlyList<EmployeeRole> Roles { get; } =
        AppServices.CurrentEmployee?.Role == EmployeeRole.Owner ? Enum.GetValues<EmployeeRole>() : new[] { EmployeeRole.Cashier, EmployeeRole.Manager };

    [ObservableProperty] private string _newPin = "";
    [ObservableProperty] private EmployeeRole _editRole;

    protected override Task<List<Employee>> LoadAsync() => AppServices.Data.GetEmployeesAsync();
    protected override string Describe(Employee e) => e.Name;
    protected override void OnEditing(Employee e) { NewPin = ""; EditRole = e.Role; }

    protected override string? Validate(Employee e)
    {
        if (e.Name.Trim().Length == 0) return "Enter the person's name.";
        if (IsNew && NewPin.Length < 4) return "Give them a PIN of at least 4 digits.";
        if (NewPin.Length > 0 && (NewPin.Length < 4 || !NewPin.All(char.IsDigit))) return "PINs are 4–8 digits.";
        if (EditRole == EmployeeRole.Owner && AppServices.CurrentEmployee?.Role != EmployeeRole.Owner) return "Only an owner can make another owner.";
        if (!IsNew && e.Role == EmployeeRole.Owner && EditRole != EmployeeRole.Owner && Items.Count(x => x.Role == EmployeeRole.Owner && x.IsActive) <= 1)
            return "Keep at least one owner.";
        return null;
    }

    protected override async Task BeforeSaveAsync(Employee e)
    {
        e.Role = EditRole;
        if (NewPin.Length > 0)
        {
            var clash = await AppServices.Data.SignInAsync(NewPin);
            if (clash != null && clash.Id != e.Id) throw new InvalidOperationException("Someone else already uses that PIN.");
            e.PinHash = PinHasher.Hash(NewPin);
        }
        NewPin = "";
    }
}
