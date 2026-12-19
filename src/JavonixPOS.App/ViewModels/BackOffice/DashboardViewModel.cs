using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Data;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.App.ViewModels.BackOffice;

public sealed record BarRow(string Label, string Value, double Fraction);

public sealed partial class DashboardViewModel : ViewModelBase
{
    [ObservableProperty] private string _range = "today";
    [ObservableProperty] private SalesSummary? _summary;
    [ObservableProperty] private string _rangeText = "";
    [ObservableProperty] private string _scopeNote = "";

    public ObservableCollection<BarRow> Hours { get; } = new();
    public ObservableCollection<BarRow> TopItems { get; } = new();
    public ObservableCollection<BarRow> Payments { get; } = new();
    public ObservableCollection<BarRow> Registers { get; } = new();
    public ObservableCollection<Product> LowStock { get; } = new();

    // cash drawer
    [ObservableProperty] private Shift? _shift;
    [ObservableProperty] private decimal? _openingCash = 100m;
    [ObservableProperty] private decimal? _countedCash;
    [ObservableProperty] private decimal _expectedCash;

    public bool HasShift => Shift != null;
    public bool NoShift => Shift == null;
    public bool NoLowStock => LowStock.Count == 0;
    public string ShiftText => Shift == null ? "" : $"Opened {Shift.OpenedUtc.ToLocalTime():h:mm tt} by {Shift.OpenedBy} with {Shift.OpeningCash:C}";

    public DashboardViewModel() => _ = LoadAsync();

    (DateTime From, DateTime To) Bounds() => Range switch
    {
        "yesterday" => (DateTime.Today.AddDays(-1), DateTime.Today),
        "week" => (DateTime.Today.AddDays(-6), DateTime.Today.AddDays(1)),
        "month" => (DateTime.Today.AddDays(-29), DateTime.Today.AddDays(1)),
        _ => (DateTime.Today, DateTime.Today.AddDays(1))
    };

    [RelayCommand] async Task SetRangeAsync(string r) { Range = r; await LoadAsync(); }

    async Task LoadAsync()
    {
        var (from, to) = Bounds();
        RangeText = Range switch { "yesterday" => "Yesterday", "week" => "Last 7 days", "month" => "Last 30 days", _ => "Today" };

        SalesSummary? s = null;
        ScopeNote = "";
        if (AppServices.Sync != null)
        {
            s = await AppServices.Sync.StoreSummaryAsync(from, to);   // whole store, from the main register
            if (s == null) ScopeNote = "Main register not reachable — showing this register's sales only.";
        }
        s ??= await AppServices.Reports.SummaryAsync(from, to);
        Summary = s;

        Fill(Hours, s.ByHour, x => x.Amount.ToString("C0"));
        Fill(TopItems, s.TopProducts, x => $"{x.Quantity:0.##} sold · {x.Amount:C}");
        Fill(Payments, s.ByPayment, x => $"{x.Amount:C} ({x.Quantity:0})");
        Fill(Registers, s.ByStation, x => $"{x.Amount:C} ({x.Quantity:0})");
        LowStock.Clear();
        foreach (var p in s.LowStock) LowStock.Add(p);
        OnPropertyChanged(nameof(NoLowStock));

        Shift = await AppServices.Sales.CurrentShiftAsync();
        if (Shift != null) ExpectedCash = await AppServices.Sales.ExpectedCashAsync(Shift);
    }

    static void Fill(ObservableCollection<BarRow> target, List<NamedAmount> rows, Func<NamedAmount, string> value)
    {
        target.Clear();
        var max = rows.Count == 0 ? 1 : Math.Max(1, rows.Max(r => r.Amount));
        foreach (var r in rows) target.Add(new BarRow(r.Name, value(r), (double)(r.Amount / max)));
    }

    partial void OnShiftChanged(Shift? value)
    {
        OnPropertyChanged(nameof(HasShift));
        OnPropertyChanged(nameof(NoShift));
        OnPropertyChanged(nameof(ShiftText));
    }

    [RelayCommand]
    async Task OpenShiftAsync()
    {
        Shift = await AppServices.Sales.OpenShiftAsync(OpeningCash ?? 0, AppServices.CurrentEmployee?.Name ?? "");
        ExpectedCash = Shift.OpeningCash;
        await ReceiptService.OpenDrawerAsync();
        ShellViewModel.Instance.ShowToast("Drawer opened. Count in your starting cash.");
    }

    [RelayCommand]
    async Task CloseShiftAsync()
    {
        if (Shift == null) return;
        if (CountedCash == null) { ShellViewModel.Instance.ShowToast("Count the drawer and enter the total first.", true); return; }
        var expected = await AppServices.Sales.ExpectedCashAsync(Shift);
        await AppServices.Sales.CloseShiftAsync(Shift.Id, CountedCash.Value, expected, AppServices.CurrentEmployee?.Name ?? "");
        Shift.CountedCash = CountedCash;
        var day = await AppServices.Reports.SummaryAsync(Shift.OpenedUtc.ToLocalTime(), DateTime.Now.AddMinutes(1));
        var err = await ReceiptService.PrintSummaryAsync(day, "END OF DAY", Shift, expected);
        var diff = CountedCash.Value - expected;
        ShellViewModel.Instance.ShowToast(err ?? (diff == 0 ? "Drawer closed. Balanced to the penny." : $"Drawer closed. {(diff > 0 ? "Over" : "Short")} {Math.Abs(diff):C}."), err != null);
        CountedCash = null;
        await LoadAsync();
    }

    [RelayCommand]
    async Task PrintReportAsync()
    {
        if (Summary == null) return;
        var err = await ReceiptService.PrintSummaryAsync(Summary, RangeText.ToUpperInvariant() + " SALES");
        ShellViewModel.Instance.ShowToast(err ?? "Report printed.", err != null);
    }

    [RelayCommand]
    async Task ExportAsync()
    {
        var (from, to) = Bounds();
        var path = await DialogService.SaveFileAsync("Export sales", $"sales-{from:yyyy-MM-dd}.csv", "csv");
        if (path == null) return;
        try
        {
            await AppServices.Reports.ExportCsvAsync(from, to, path);
            ShellViewModel.Instance.ShowToast("Exported. Opens in Excel.");
        }
        catch (Exception e) { AppPaths.Log("Export: " + e); ShellViewModel.Instance.ShowToast("Export failed: " + e.Message, true); }
    }
}
