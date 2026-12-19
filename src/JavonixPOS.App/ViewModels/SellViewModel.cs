using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;
using JavonixPOS.Core.Pricing;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.App.ViewModels;

/// <summary>The register: product buttons on the left, the ticket on the right, one big Charge button.</summary>
public sealed partial class SellViewModel : ViewModelBase
{
    // ------------------------------------------------------------------ catalog
    public ObservableCollection<CategoryChip> Categories { get; } = new();
    public ObservableCollection<ProductTile> Tiles { get; } = new();
    [ObservableProperty] private CategoryChip? _selectedCategory;
    [ObservableProperty] private string _searchText = "";
    List<Product> _products = new();
    List<TaxRate> _taxes = new();
    List<Promotion> _promotions = new();

    // ------------------------------------------------------------------ ticket
    public ObservableCollection<CartLine> Cart { get; } = new();
    [ObservableProperty] private CartLine? _selectedLine;
    [ObservableProperty] private Customer? _customer;
    [ObservableProperty] private string _promoCode = "";
    [ObservableProperty] private string _promoMessage = "";
    [ObservableProperty] private decimal _orderDiscountPercent;
    [ObservableProperty] private bool _redeemReward;
    [ObservableProperty] private decimal _subtotal;
    [ObservableProperty] private decimal _discountTotal;
    [ObservableProperty] private decimal _taxTotal;
    [ObservableProperty] private decimal _total;
    int _ageVerified;

    public bool HasCart => Cart.Count > 0;
    public string ItemCountText => $"{Cart.Sum(l => l.Quantity):0.##} item{(Cart.Sum(l => l.Quantity) == 1 ? "" : "s")}";
    public string ChargeText => HasCart ? $"Charge {Total:C}" : "Charge";
    public string CashierName => AppServices.CurrentEmployee?.Name ?? "";
    public string StationName => AppServices.Station.StationName;
    public ShellViewModel Shell => ShellViewModel.Instance;
    public bool CanManage => AppServices.CanManage;

    // customer / loyalty
    public bool HasCustomer => Customer != null;
    public string CustomerText => Customer == null ? "Add customer" : Customer.Name.Length > 0 ? Customer.Name : Customer.Phone;
    public string PointsText => Customer == null || !AppServices.Store.LoyaltyEnabled ? "" : $"{Customer.Points} pts";
    public bool CanRedeem => Customer != null && AppServices.Store.LoyaltyEnabled && Customer.Points >= AppServices.Store.RewardThresholdPoints;
    public string RedeemText => $"Use {AppServices.Store.RewardThresholdPoints} pts for {AppServices.Store.RewardValue:C} off";
    public bool HasOrderDiscount => OrderDiscountPercent > 0;
    public bool HasDiscounts => DiscountTotal > 0;

    // ------------------------------------------------------------------ overlays
    [ObservableProperty] private bool _isAgeCheckOpen;
    [ObservableProperty] private string _ageCheckText = "";
    TaskCompletionSource<bool>? _ageTcs;

    [ObservableProperty] private bool _isPriceOpen;
    [ObservableProperty] private string _priceEntry = "";
    [ObservableProperty] private string _priceFor = "";
    TaskCompletionSource<decimal?>? _priceTcs;

    [ObservableProperty] private bool _isModifiersOpen;
    [ObservableProperty] private string _modifiersFor = "";
    public ObservableCollection<ModifierChoice> ModifierChoices { get; } = new();
    TaskCompletionSource<List<ProductModifier>?>? _modTcs;

    [ObservableProperty] private bool _isCustomerOpen;
    [ObservableProperty] private string _customerSearch = "";
    [ObservableProperty] private string _newCustomerName = "";
    [ObservableProperty] private string _newCustomerPhone = "";
    public ObservableCollection<Customer> CustomerResults { get; } = new();

    [ObservableProperty] private bool _isDiscountOpen;
    [ObservableProperty] private bool _isLineEditorOpen;
    [ObservableProperty] private bool _isHeldOpen;
    [ObservableProperty] private bool _isMenuOpen;
    public ObservableCollection<HeldOrder> Held { get; } = new();
    public bool NoHeld => Held.Count == 0;

    [ObservableProperty] private TenderViewModel? _tender;

    // after-sale
    [ObservableProperty] private bool _isDoneOpen;
    [ObservableProperty] private string _doneTitle = "";
    [ObservableProperty] private string _doneDetail = "";
    Sale? _lastSale;

    public SellViewModel()
    {
        AppServices.Data.Changed += () => Dispatcher.UIThread.Post(() => _ = LoadAsync());
        AppServices.Scanner.Scanned += code => Dispatcher.UIThread.Post(() => _ = ScanAsync(code));
        Cart.CollectionChanged += (_, _) => Recalculate();
        Held.CollectionChanged += (_, _) => OnPropertyChanged(nameof(NoHeld));
        LoadHeld();
        _ = LoadAsync();
    }

    public void OnShown()
    {
        OnPropertyChanged(nameof(CashierName));
        OnPropertyChanged(nameof(CanManage));
        _ = LoadAsync();
    }

    // ------------------------------------------------------------------ loading
    public async Task LoadAsync()
    {
        _products = await AppServices.Data.GetProductsAsync();
        _taxes = await AppServices.Data.GetTaxRatesAsync();
        _promotions = await AppServices.Data.GetPromotionsAsync();
        var cats = await AppServices.Data.GetCategoriesAsync();

        var selectedId = SelectedCategory?.Category?.Id;
        Categories.Clear();
        Categories.Add(new CategoryChip(null));
        foreach (var c in cats.Where(c => c.IsActive)) Categories.Add(new CategoryChip(c));
        SelectedCategory = Categories.FirstOrDefault(c => c.Category?.Id == selectedId) ?? Categories[0];
        RefreshTiles();
        Recalculate();
        CustomerDisplay.Update(this);
    }

    partial void OnSelectedCategoryChanged(CategoryChip? value)
    {
        foreach (var c in Categories) c.IsSelected = c == value;
        RefreshTiles();
    }

    partial void OnSearchTextChanged(string value) => RefreshTiles();

    void RefreshTiles()
    {
        var store = AppServices.Store;
        var catColors = Categories.Where(c => c.Category != null).ToDictionary(c => c.Category!.Id, c => c.Category!.Color);
        IEnumerable<Product> list = _products.Where(p => p.ShowOnSellScreen);
        var q = SearchText.Trim();
        if (q.Length > 0)
            list = _products.Where(p => p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Sku.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Barcode == q);
        else if (SelectedCategory?.Category is { } cat)
            list = list.Where(p => p.CategoryId == cat.Id);

        Tiles.Clear();
        foreach (var p in list.Take(400))
        {
            var color = p.Color.Length > 0 ? p.Color : p.CategoryId is { } cid && catColors.TryGetValue(cid, out var cc) ? cc : "#4A4A4A";
            var colored = store.ShowProductColors;
            Tiles.Add(new ProductTile
            {
                Product = p,
                Stripe = colored ? ThemeService.BrushFrom(color) : ThemeService.BrushFrom("#DDD8CE"),
                Face = colored ? ThemeService.TileBrush(color) : Brushes.White,
                Text = colored ? new SolidColorBrush(ThemeService.ReadableOn(ThemeService.Parse(color, Colors.Gray))) : ThemeService.BrushFrom("#15171C"),
                Size = Math.Clamp(store.TileSize, 100, 220),
                ShowStock = store.ShowStockOnTiles
            });
        }
    }

    [RelayCommand] void SelectCategory(CategoryChip chip) { SearchText = ""; SelectedCategory = chip; }

    // ------------------------------------------------------------------ adding items
    [RelayCommand]
    async Task AddTileAsync(ProductTile tile) => await AddProductAsync(tile.Product);

    public async Task ScanAsync(string code)
    {
        code = code.Trim();
        if (code.Length == 0 || Tender != null) return;
        var p = _products.FirstOrDefault(x => x.Barcode == code || x.Sku.Equals(code, StringComparison.OrdinalIgnoreCase))
                ?? await AppServices.Data.FindByCodeAsync(code);
        if (p == null) { Shell.ShowToast($"Nothing matches \"{code}\". Add it in Back office → Products.", true); return; }
        await AddProductAsync(p);
    }

    /// <summary>Search box: Enter adds an exact barcode/SKU match, or the only match.</summary>
    [RelayCommand]
    async Task SearchEnterAsync()
    {
        var q = SearchText.Trim();
        if (q.Length == 0) return;
        var exact = _products.FirstOrDefault(p => p.Barcode == q || p.Sku.Equals(q, StringComparison.OrdinalIgnoreCase));
        if (exact != null) { SearchText = ""; await AddProductAsync(exact); return; }
        if (Tiles.Count == 1) { var only = Tiles[0].Product; SearchText = ""; await AddProductAsync(only); }
    }

    async Task AddProductAsync(Product p)
    {
        if (p.TrackInventory && p.QuantityOnHand <= 0 && !AppServices.Store.AllowNegativeStock)
        { Shell.ShowToast($"{p.Name} is out of stock.", true); return; }

        if (p.MinimumAge > _ageVerified)
        {
            if (!await AskAgeAsync(p)) return;
            _ageVerified = p.MinimumAge;
        }

        decimal price = p.Price;
        if (p.OpenPrice)
        {
            var entered = await AskPriceAsync(p.Name);
            if (entered == null) return;
            price = entered.Value;
        }

        var mods = new List<ProductModifier>();
        var available = await AppServices.Data.GetModifiersAsync(p.Id);
        if (available.Count > 0)
        {
            var chosen = await AskModifiersAsync(p.Name, available);
            if (chosen == null) return;
            mods = chosen;
        }

        var existing = mods.Count == 0 && !p.OpenPrice ? Cart.FirstOrDefault(l => l.CanMergeWith(p)) : null;
        if (existing != null)
        {
            existing.Quantity += 1;
            Recalculate();
            SelectedLine = existing;
            return;
        }
        var line = new CartLine
        {
            Product = p, Name = p.Name, Sku = p.Sku, CategoryId = p.CategoryId, UnitPrice = price,
            TaxRatePercent = TaxRateFor(p), Modifiers = mods
        };
        Cart.Add(line);
        SelectedLine = line;
    }

    decimal TaxRateFor(Product p) => p.TaxMode switch
    {
        TaxMode.Exempt => 0,
        TaxMode.SpecificRate => _taxes.FirstOrDefault(t => t.Id == p.TaxRateId && t.IsActive)?.RatePercent ?? DefaultTax,
        _ => DefaultTax
    };
    decimal DefaultTax => _taxes.Where(t => t.IsActive && t.IsDefault).Sum(t => t.RatePercent);

    // ---- age check
    Task<bool> AskAgeAsync(Product p)
    {
        AgeCheckText = $"{p.Name} can only be sold to customers {p.MinimumAge} or older. Check their ID: born on or before {DateTime.Today.AddYears(-p.MinimumAge):MMMM d, yyyy}.";
        _ageTcs = new TaskCompletionSource<bool>();
        IsAgeCheckOpen = true;
        return _ageTcs.Task;
    }
    [RelayCommand] void AgeConfirmed() { IsAgeCheckOpen = false; _ageTcs?.TrySetResult(true); }
    [RelayCommand] void AgeDenied() { IsAgeCheckOpen = false; _ageTcs?.TrySetResult(false); }

    // ---- open price
    Task<decimal?> AskPriceAsync(string name)
    {
        PriceFor = name;
        PriceEntry = "";
        _priceTcs = new TaskCompletionSource<decimal?>();
        IsPriceOpen = true;
        return _priceTcs.Task;
    }
    public string PriceDisplay => (Cents(PriceEntry) / 100m).ToString("C");
    partial void OnPriceEntryChanged(string value) => OnPropertyChanged(nameof(PriceDisplay));
    static long Cents(string digits) => long.TryParse(digits, out var c) ? c : 0;

    [RelayCommand]
    void PriceKey(string k)
    {
        if (k == "back") { if (PriceEntry.Length > 0) PriceEntry = PriceEntry[..^1]; }
        else if (k == "clear") PriceEntry = "";
        else if (PriceEntry.Length < 8) PriceEntry += k;
    }
    [RelayCommand] void PriceOk() { IsPriceOpen = false; _priceTcs?.TrySetResult(Cents(PriceEntry) / 100m); }
    [RelayCommand] void PriceCancel() { IsPriceOpen = false; _priceTcs?.TrySetResult(null); }

    // ---- modifiers
    Task<List<ProductModifier>?> AskModifiersAsync(string name, List<ProductModifier> available)
    {
        ModifiersFor = name;
        ModifierChoices.Clear();
        foreach (var m in available) ModifierChoices.Add(new ModifierChoice { Modifier = m });
        _modTcs = new TaskCompletionSource<List<ProductModifier>?>();
        IsModifiersOpen = true;
        return _modTcs.Task;
    }
    [RelayCommand] void ToggleModifier(ModifierChoice c) => c.IsSelected = !c.IsSelected;
    [RelayCommand] void ModifiersOk() { IsModifiersOpen = false; _modTcs?.TrySetResult(ModifierChoices.Where(c => c.IsSelected).Select(c => c.Modifier).ToList()); }
    [RelayCommand] void ModifiersCancel() { IsModifiersOpen = false; _modTcs?.TrySetResult(null); }

    // ------------------------------------------------------------------ editing the ticket
    [RelayCommand] void Increase(CartLine line) { line.Quantity += 1; Recalculate(); }
    [RelayCommand]
    void Decrease(CartLine line)
    {
        if (line.Quantity <= 1) { Cart.Remove(line); return; }
        line.Quantity -= 1;
        Recalculate();
    }
    [RelayCommand] void Remove(CartLine line) { Cart.Remove(line); IsLineEditorOpen = false; }

    [RelayCommand] void EditLine(CartLine line) { SelectedLine = line; IsLineEditorOpen = true; }
    [RelayCommand] void CloseLineEditor() { IsLineEditorOpen = false; Recalculate(); }

    [RelayCommand]
    async Task LineDiscountAsync(string percent)
    {
        if (SelectedLine == null) return;
        if (await Shell.RequestApprovalAsync("Discounts need a manager.") == null) return;
        var pct = decimal.Parse(percent, System.Globalization.CultureInfo.InvariantCulture);
        SelectedLine.ManualDiscount = Math.Round((SelectedLine.UnitPrice + SelectedLine.ModifiersTotal) * SelectedLine.Quantity * pct / 100m, 2);
        Recalculate();
    }

    [RelayCommand]
    async Task ClearAsync()
    {
        if (!HasCart) return;
        Cart.Clear();
        ResetTicket();
        await Task.CompletedTask;
    }

    void ResetTicket()
    {
        Customer = null;
        PromoCode = "";
        PromoMessage = "";
        OrderDiscountPercent = 0;
        RedeemReward = false;
        _ageVerified = 0;
        SelectedLine = null;
        Recalculate();
    }

    // ---- order discount
    [RelayCommand] void OpenDiscount() => IsDiscountOpen = true;
    [RelayCommand] void CloseDiscount() => IsDiscountOpen = false;

    [RelayCommand]
    async Task OrderDiscountAsync(string percent)
    {
        var pct = decimal.Parse(percent, System.Globalization.CultureInfo.InvariantCulture);
        if (pct > 0 && await Shell.RequestApprovalAsync("Discounts need a manager.") == null) return;
        OrderDiscountPercent = pct;
        IsDiscountOpen = false;
        Recalculate();
    }

    [RelayCommand]
    void ApplyPromo()
    {
        Recalculate();
        if (PromoCode.Trim().Length > 0 && PromoMessage.Length == 0) Shell.ShowToast("Promo applied.");
    }

    [RelayCommand] void RemovePromo() { PromoCode = ""; Recalculate(); }

    // ---- customer & loyalty
    [RelayCommand] void OpenCustomer() { CustomerSearch = ""; CustomerResults.Clear(); NewCustomerName = ""; NewCustomerPhone = ""; IsCustomerOpen = true; }
    [RelayCommand] void CloseCustomer() => IsCustomerOpen = false;

    partial void OnCustomerSearchChanged(string value) => _ = SearchCustomersAsync(value);

    async Task SearchCustomersAsync(string text)
    {
        if (text.Trim().Length < 2) { CustomerResults.Clear(); return; }
        var found = await AppServices.Data.SearchCustomersAsync(text.Trim());
        if (text != CustomerSearch) return;   // typed more since
        CustomerResults.Clear();
        foreach (var c in found) CustomerResults.Add(c);
    }

    [RelayCommand]
    void PickCustomer(Customer c)
    {
        Customer = c;
        IsCustomerOpen = false;
        Recalculate();
    }

    [RelayCommand]
    async Task AddCustomerAsync()
    {
        var phone = new string(NewCustomerPhone.Where(char.IsDigit).ToArray());
        if (NewCustomerName.Trim().Length == 0 && phone.Length < 7) { Shell.ShowToast("Enter a name or a phone number.", true); return; }
        var c = new Customer { Name = NewCustomerName.Trim(), Phone = phone };
        await AppServices.Data.SaveAsync(c);
        PickCustomer(c);
        Shell.ShowToast($"{(c.Name.Length > 0 ? c.Name : "Customer")} joined the rewards program.");
    }

    [RelayCommand] void Help() => HelpService.Open("selling");

    [RelayCommand] void RemoveCustomer() { Customer = null; RedeemReward = false; Recalculate(); }

    partial void OnCustomerChanged(Customer? value)
    {
        foreach (var p in new[] { nameof(HasCustomer), nameof(CustomerText), nameof(PointsText), nameof(CanRedeem), nameof(RedeemText) }) OnPropertyChanged(p);
    }
    partial void OnRedeemRewardChanged(bool value) => Recalculate();

    // ------------------------------------------------------------------ pricing
    PricingResult? _priced;

    public void Recalculate()
    {
        var store = AppServices.Store;
        var lines = Cart.Select(l => new CartLineInput
        {
            LineId = l.LineId, ProductId = l.Product?.Id, CategoryId = l.CategoryId, UnitPrice = l.UnitPrice,
            ModifiersTotal = l.ModifiersTotal, Quantity = l.Quantity, TaxRatePercent = l.TaxRatePercent, ManualDiscount = l.ManualDiscount
        }).ToList();

        _priced = PricingEngine.Calculate(new PricingRequest
        {
            Lines = lines,
            Promotions = _promotions,
            PromoCode = PromoCode,
            OrderDiscountPercent = OrderDiscountPercent,
            LoyaltyRedemption = RedeemReward && CanRedeem ? store.RewardValue : 0,
            PricesIncludeTax = store.PricesIncludeTax
        });

        foreach (var l in Cart)
        {
            var p = _priced.Lines.First(x => x.LineId == l.LineId);
            l.Total = p.Total;
            l.Discount = p.Discount;
            l.Tax = p.Tax;
            l.PromotionName = p.PromotionName ?? "";
        }
        Subtotal = _priced.Subtotal;
        DiscountTotal = _priced.DiscountTotal;
        TaxTotal = _priced.TaxTotal;
        Total = _priced.Total;
        PromoMessage = PromoCode.Trim().Length > 0 ? _priced.PromoCodeProblem ?? $"{_priced.CodePromotion?.Name} applied" : "";

        foreach (var p in new[] { nameof(HasCart), nameof(ItemCountText), nameof(ChargeText), nameof(HasOrderDiscount), nameof(HasDiscounts) }) OnPropertyChanged(p);
        CustomerDisplay.Update(this);
    }

    // ------------------------------------------------------------------ hold / recall
    [RelayCommand]
    void Hold()
    {
        if (!HasCart) return;
        var h = new HeldOrder
        {
            Label = Customer?.Name is { Length: > 0 } n ? n : $"Order {Held.Count + 1}",
            CustomerId = Customer?.Id, PromoCode = PromoCode, Total = Total,
            Lines = Cart.Select(l => new HeldLine
            {
                ProductId = l.Product?.Id, Name = l.Name, UnitPrice = l.UnitPrice, Quantity = l.Quantity,
                ManualDiscount = l.ManualDiscount, Note = l.Note, ModifierIds = l.Modifiers.Select(m => m.Id).ToList()
            }).ToList()
        };
        Held.Insert(0, h);
        SaveHeld();
        Cart.Clear();
        ResetTicket();
        Shell.ShowToast($"Held as \"{h.Label}\".");
    }

    [RelayCommand] void OpenHeld() => IsHeldOpen = true;
    [RelayCommand] void CloseHeld() => IsHeldOpen = false;

    [RelayCommand]
    async Task RecallAsync(HeldOrder h)
    {
        if (HasCart) Hold();
        Cart.Clear();
        foreach (var hl in h.Lines)
        {
            var p = _products.FirstOrDefault(x => x.Id == hl.ProductId);
            var mods = p == null ? new List<ProductModifier>() : (await AppServices.Data.GetModifiersAsync(p.Id)).Where(m => hl.ModifierIds.Contains(m.Id)).ToList();
            Cart.Add(new CartLine
            {
                Product = p, Name = hl.Name, Sku = p?.Sku ?? "", CategoryId = p?.CategoryId, UnitPrice = hl.UnitPrice,
                TaxRatePercent = p == null ? DefaultTax : TaxRateFor(p), Modifiers = mods,
                Quantity = hl.Quantity, ManualDiscount = hl.ManualDiscount, Note = hl.Note
            });
        }
        PromoCode = h.PromoCode;
        if (h.CustomerId is { } cid)
            Customer = await AppServices.Data.ReadAsync(db => db.Customers.FindAsync(cid).AsTask());
        Held.Remove(h);
        SaveHeld();
        IsHeldOpen = false;
        Recalculate();
    }

    void LoadHeld()
    {
        try
        {
            if (!File.Exists(AppPaths.HeldOrders)) return;
            foreach (var h in JsonSerializer.Deserialize<List<HeldOrder>>(File.ReadAllText(AppPaths.HeldOrders)) ?? new()) Held.Add(h);
        }
        catch (Exception e) { AppPaths.Log("Held orders: " + e.Message); }
    }

    void SaveHeld()
    {
        try { File.WriteAllText(AppPaths.HeldOrders, JsonSerializer.Serialize(Held.ToList())); }
        catch (Exception e) { AppPaths.Log("Held orders: " + e.Message); }
    }

    // ------------------------------------------------------------------ menu
    [RelayCommand] void ToggleMenu() => IsMenuOpen = !IsMenuOpen;
    [RelayCommand] async Task BackOfficeAsync() { IsMenuOpen = false; await Shell.ShowBackOfficeAsync(); }
    [RelayCommand] void SignOut() { IsMenuOpen = false; Shell.ShowLock(); }

    [RelayCommand]
    async Task NoSaleAsync()
    {
        IsMenuOpen = false;
        if (await Shell.RequestApprovalAsync("Opening the drawer without a sale needs a manager.") == null) return;
        var err = await ReceiptService.OpenDrawerAsync();
        Shell.ShowToast(err ?? "Drawer opened.", err != null);
    }

    [RelayCommand]
    async Task ReprintLastAsync()
    {
        IsMenuOpen = false;
        var last = _lastSale ?? (await AppServices.Sales.RecentAsync(1)).FirstOrDefault();
        if (last == null) { Shell.ShowToast("No sales yet."); return; }
        var err = await ReceiptService.PrintSaleAsync(last, false, "COPY");
        Shell.ShowToast(err ?? "Receipt reprinted.", err != null);
    }

    // ------------------------------------------------------------------ checkout
    [RelayCommand]
    void Charge()
    {
        if (!HasCart) return;
        if (!AppServices.License.Current.CanSell) { Shell.ShowToast("Selling is paused: " + AppServices.License.Current.Message, true); return; }
        Tender = new TenderViewModel(this, Total);
        CustomerDisplay.ShowTotal(Total);
    }

    public void CancelTender()
    {
        Tender = null;
        CustomerDisplay.Update(this);
    }

    /// <summary>Called by the tender screen once the money is in.</summary>
    public async Task CompleteSaleAsync(List<Payment> payments, decimal tip)
    {
        var store = AppServices.Store;
        var priced = _priced!;
        var netBeforeTax = priced.Lines.Sum(l => l.Total - l.Tax);
        var redeemed = RedeemReward && CanRedeem ? store.RewardThresholdPoints : 0;
        var sale = new Sale
        {
            EmployeeId = AppServices.CurrentEmployee?.Id,
            EmployeeName = AppServices.CurrentEmployee?.Name ?? "",
            CustomerId = Customer?.Id,
            CustomerName = Customer?.Name ?? "",
            Subtotal = priced.Subtotal,
            DiscountTotal = priced.DiscountTotal,
            TaxTotal = priced.TaxTotal,
            Tip = tip,
            Total = priced.Total + tip,
            PromoCode = priced.CodePromotion?.Code ?? "",
            PointsRedeemed = redeemed,
            PointsEarned = Customer != null && store.LoyaltyEnabled ? PricingEngine.PointsEarned(netBeforeTax, store.PointsPerDollar) : 0,
            Payments = payments,
            Lines = Cart.Select(l => new SaleLine
            {
                ProductId = l.Product?.Id, Name = l.Name, Sku = l.Sku, Quantity = l.Quantity, UnitPrice = l.UnitPrice,
                ModifiersText = l.ModifiersText, ModifiersTotal = l.ModifiersTotal, Discount = l.Discount,
                TaxRatePercent = l.TaxRatePercent, Tax = l.Tax, LineTotal = l.Total, Note = l.Note
            }).ToList()
        };

        try
        {
            await AppServices.Sales.CompleteAsync(sale);
        }
        catch (Exception e)
        {
            AppPaths.Log("Saving sale failed: " + e);
            Shell.ShowToast("The sale couldn't be saved: " + e.Message, true);
            return;
        }
        AppServices.Sync?.Nudge();
        _lastSale = sale;
        Tender = null;

        var change = payments.Sum(p => p.Change);
        bool cash = payments.Any(p => p.Method == PaymentMethod.Cash);
        string? err = null;
        if (AppServices.Station.AutoPrint) err = await ReceiptService.PrintSaleAsync(sale, openDrawer: cash);
        else if (cash) err = await ReceiptService.OpenDrawerAsync();
        if (err != null && AppServices.Printer.IsConfigured) Shell.ShowToast(err, true);

        DoneTitle = change > 0 ? $"Change {change:C}" : "Paid";
        DoneDetail = $"{sale.Number} · {sale.Total:C}" + (sale.PointsEarned > 0 ? $" · +{sale.PointsEarned} pts" : "");
        IsDoneOpen = true;
        CustomerDisplay.ThankYou(change);

        Cart.Clear();
        ResetTicket();
        _ = LoadAsync();   // stock numbers on the buttons
    }

    [RelayCommand]
    async Task PrintReceiptAsync()
    {
        if (_lastSale == null) return;
        var err = await ReceiptService.PrintSaleAsync(_lastSale, openDrawer: false);
        if (err != null) Shell.ShowToast(err, true);
        IsDoneOpen = false;
    }

    [RelayCommand] void NewSale() { IsDoneOpen = false; CustomerDisplay.Update(this); }
}
