using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Infrastructure.Data;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.App.ViewModels.BackOffice;

/// <summary>Sales tax for a date range (usually a quarter): what to put on the state's sales tax return.</summary>
public sealed partial class TaxReportViewModel : ViewModelBase
{
    [ObservableProperty] private string _preset = "lastQuarter";
    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;      // inclusive (the last day of the period)
    [ObservableProperty] private TaxReport? _report;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _scopeNote = "";

    public ObservableCollection<TaxRateRow> ByRate { get; } = new();
    public ObservableCollection<TaxAuthorityRow> ByAuthority { get; } = new();
    public ObservableCollection<TaxMonthRow> ByMonth { get; } = new();
    public ObservableCollection<string> Notes { get; } = new();

    public string PeriodText => Report?.PeriodText ?? "";
    public bool HasReport => Report != null;
    public bool HasAuthority => ByAuthority.Count > 1;
    public bool HasNotes => Notes.Count > 0;
    public bool IsCustom => Preset == "custom";

    public TaxReportViewModel()
    {
        if (AppServices.Sync != null)
            ScopeNote = "This register only has its own sales. Run this report on the main register to include every register.";
        _ = SetPresetAsync("lastQuarter");
    }

    static DateTime QuarterStart(DateTime d) => new(d.Year, (d.Month - 1) / 3 * 3 + 1, 1);

    [RelayCommand]
    async Task SetPresetAsync(string preset)
    {
        Preset = preset;
        OnPropertyChanged(nameof(IsCustom));
        var today = DateTime.Today;
        (DateTime from, DateTime to)? range = preset switch
        {
            "thisQuarter" => (QuarterStart(today), today),
            "lastQuarter" => (QuarterStart(today).AddMonths(-3), QuarterStart(today).AddDays(-1)),
            "thisMonth" => (new DateTime(today.Year, today.Month, 1), today),
            "lastMonth" => (new DateTime(today.Year, today.Month, 1).AddMonths(-1), new DateTime(today.Year, today.Month, 1).AddDays(-1)),
            "thisYear" => (new DateTime(today.Year, 1, 1), today),
            "lastYear" => (new DateTime(today.Year - 1, 1, 1), new DateTime(today.Year - 1, 12, 31)),
            _ => null
        };
        if (range is { } r) { FromDate = r.from; ToDate = r.to; await RunAsync(); }
    }

    [RelayCommand]
    async Task RunAsync()
    {
        if (FromDate is not { } from || ToDate is not { } to) { ShellViewModel.Instance.ShowToast("Pick a start and an end date.", true); return; }
        if (to < from) (from, to) = (to, from);
        Busy = true;
        try
        {
            var r = await TaxReport.BuildAsync(AppServices.Data, from.Date, to.Date.AddDays(1));
            Report = r;
            Fill(ByRate, r.ByRate); Fill(ByAuthority, r.ByAuthority); Fill(ByMonth, r.ByMonth); Fill(Notes, r.Notes);
            foreach (var p in new[] { nameof(PeriodText), nameof(HasReport), nameof(HasAuthority), nameof(HasNotes) }) OnPropertyChanged(p);
        }
        catch (Exception e)
        {
            AppPaths.Log("Tax report: " + e);
            ShellViewModel.Instance.ShowToast("The report couldn't be made: " + e.Message, true);
        }
        finally { Busy = false; }
    }

    static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> items) { target.Clear(); foreach (var i in items) target.Add(i); }

    string FileStem => Report == null ? "sales-tax" : $"sales-tax-{Report.FromLocal:yyyy-MM-dd}-to-{Report.ToLocal.AddDays(-1):yyyy-MM-dd}";

    [RelayCommand]
    async Task ExportAsync()
    {
        if (Report == null) return;
        var path = await DialogService.SaveFileAsync("Save the sales tax report", FileStem + ".csv", "csv");
        if (path == null) return;
        try
        {
            await File.WriteAllTextAsync(path, Report.ToCsv(AppServices.Store.BusinessName));
            ShellViewModel.Instance.ShowToast("Saved. It opens in Excel.");
        }
        catch (Exception e) { ShellViewModel.Instance.ShowToast("Couldn't save: " + e.Message, true); }
    }

    /// <summary>A full-page report in the browser — print it or save it as a PDF for your records.</summary>
    [RelayCommand]
    async Task OpenPrintableAsync()
    {
        if (Report == null) return;
        try
        {
            var dir = Directory.CreateDirectory(Path.Combine(AppPaths.DataDir, "Reports")).FullName;
            var file = Path.Combine(dir, FileStem + ".html");
            await File.WriteAllTextAsync(file, Report.ToHtml(AppServices.Store, AppServices.CurrentEmployee?.Name ?? ""));
            DialogService.OpenUrl(new Uri(file).AbsoluteUri);
        }
        catch (Exception e) { ShellViewModel.Instance.ShowToast("Couldn't open the report: " + e.Message, true); }
    }

    [RelayCommand]
    async Task PrintReceiptAsync()
    {
        if (Report == null) return;
        var err = await ReceiptService.PrintTaxReportAsync(Report);
        ShellViewModel.Instance.ShowToast(err ?? "Printed.", err != null);
    }
}
