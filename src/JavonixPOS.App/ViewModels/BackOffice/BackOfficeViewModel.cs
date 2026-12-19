using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;

namespace JavonixPOS.App.ViewModels.BackOffice;

public sealed record NavItem(string Title, string Hint, Avalonia.Media.StreamGeometry Icon, Func<ViewModelBase> Create, bool OwnerOnly = false);

/// <summary>The owner's side: everything a shop owner customizes without a developer.</summary>
public sealed partial class BackOfficeViewModel : ViewModelBase
{
    public List<NavItem> Nav { get; }
    [ObservableProperty] private NavItem? _selected;
    [ObservableProperty] private ViewModelBase? _page;

    public ShellViewModel Shell => ShellViewModel.Instance;
    public string UserName => AppServices.CurrentEmployee?.Name ?? "";

    public BackOfficeViewModel(string? startPage)
    {
        bool owner = AppServices.CurrentEmployee?.Role == EmployeeRole.Owner;
        Nav = new List<NavItem>
        {
            new("Today", "Sales, cash drawer, end of day", Icons.Dashboard, () => new DashboardViewModel()),
            new("Sales", "Receipts, reprints, refunds", Icons.Receipt, () => new SalesHistoryViewModel()),
            new("Sales tax report", "What to file, by date range", Icons.Chart, () => new TaxReportViewModel()),
            new("Products", "Items, prices, stock, add-ons", Icons.Package, () => new ProductsViewModel()),
            new("Categories", "Groups and button colors", Icons.Shapes, () => new CategoriesViewModel()),
            new("Import", "Load inventory from Excel/CSV", Icons.Upload, () => new ImportViewModel()),
            new("Taxes", "Sales tax rates", Icons.TaxIcon, () => new TaxesViewModel()),
            new("Promotions", "Discounts and promo codes", Icons.Ticket, () => new PromotionsViewModel()),
            new("Customers", "Rewards program", Icons.People, () => new CustomersViewModel()),
            new("Employees", "People and PINs", Icons.Badge, () => new EmployeesViewModel()),
            new("Look & receipt", "Logo, colors, receipt text", Icons.Palette, () => new BrandingViewModel(), OwnerOnly: true),
            new("Hardware", "Printer, drawer, scanner, card reader", Icons.Printer, () => new HardwareViewModel()),
            new("Network", "Registers and backups", Icons.Network, () => new NetworkViewModel(), OwnerOnly: true),
            new("License", "Plan and activation", Icons.Key, () => new LicenseViewModel(), OwnerOnly: true),
        }.Where(n => owner || !n.OwnerOnly).ToList();
        Selected = Nav.FirstOrDefault(n => n.Title == startPage) ?? Nav[0];
    }

    partial void OnSelectedChanged(NavItem? value)
    {
        if (value != null) Page = value.Create();
    }

    [RelayCommand]
    void BackToRegister()
    {
        var license = AppServices.License.Current;
        if (!license.CanSell) { Shell.Current = new LicenseGateViewModel(license); return; }
        if (AppServices.CurrentEmployee == null) Shell.ShowLock(); else Shell.ShowSell();
    }

    [RelayCommand] void SignOut() => Shell.ShowLock();

    /// <summary>The documentation page for each back-office page (website/docs/&lt;name&gt;.html).</summary>
    static readonly Dictionary<string, string> HelpPages = new()
    {
        ["Today"] = "reports", ["Sales"] = "refunds", ["Sales tax report"] = "tax-report", ["Products"] = "products", ["Categories"] = "categories",
        ["Import"] = "import", ["Taxes"] = "taxes", ["Promotions"] = "discounts", ["Customers"] = "rewards",
        ["Employees"] = "employees", ["Look & receipt"] = "branding", ["Hardware"] = "hardware",
        ["Network"] = "multi-register", ["License"] = "license",
    };

    [RelayCommand]
    void Help() => HelpService.Open(Selected != null && HelpPages.TryGetValue(Selected.Title, out var page) ? page : "back-office");
}
