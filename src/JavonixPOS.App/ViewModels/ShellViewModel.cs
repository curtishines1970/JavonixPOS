using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.App.ViewModels.BackOffice;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Licensing;
using JavonixPOS.Infrastructure.Platform;
using JavonixPOS.Infrastructure.Sync;

namespace JavonixPOS.App.ViewModels;

public abstract class ViewModelBase : ObservableObject { }

/// <summary>The window's content: setup → sign-in → selling ⇄ back office. Also the toast and the status bar.</summary>
public sealed partial class ShellViewModel : ViewModelBase
{
    public static ShellViewModel Instance { get; private set; } = null!;

    [ObservableProperty] private ViewModelBase? _current;
    [ObservableProperty] private string _storeName = "JavonixPOS";
    [ObservableProperty] private Bitmap? _logo;
    [ObservableProperty] private string _syncText = "";
    [ObservableProperty] private IBrush _syncBrush = Brushes.Gray;
    [ObservableProperty] private bool _showSync;
    [ObservableProperty] private string _licenseBanner = "";
    [ObservableProperty] private string _clock = DateTime.Now.ToString("h:mm tt");
    [ObservableProperty] private string _toast = "";
    [ObservableProperty] private bool _toastIsError;
    [ObservableProperty] private bool _isToastVisible;

    // manager approval prompt (cashier asks for a refund, a discount, the back office…)
    [ObservableProperty] private bool _isApprovalOpen;
    [ObservableProperty] private string _approvalPin = "";
    [ObservableProperty] private string _approvalReason = "";
    TaskCompletionSource<Employee?>? _approval;

    readonly DispatcherTimer _clockTimer;
    DispatcherTimer? _toastTimer;

    public ShellViewModel()
    {
        Instance = this;
        _clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, (_, _) => Clock = DateTime.Now.ToString("h:mm tt"));
        _clockTimer.Start();
        AppServices.StoreChanged += ApplyStore;
        AppServices.License.Changed += s => Dispatcher.UIThread.Post(() => UpdateLicenseBanner(s));
    }

    public async Task StartAsync()
    {
        if (!AppServices.Station.IsConfigured) { Current = new SetupViewModel(); return; }

        await AppServices.StartRoleAsync();
        HookSync();
        ApplyStore();
        var license = await AppServices.License.RefreshAsync();
        if (!license.CanSell) { Current = new LicenseGateViewModel(license); return; }
        ShowLock();
        _ = LicenseHeartbeatAsync();
    }

    public void HookSync()
    {
        if (AppServices.Sync is { } sync)
        {
            ShowSync = true;
            sync.StatusChanged += s => Dispatcher.UIThread.Post(() => UpdateSync(s));
            UpdateSync(sync.Status);
        }
        else if (AppServices.Station.Role == StationRole.Main)
        {
            ShowSync = true;
            SyncText = AppServices.Server?.StartError ?? "Main register";
            SyncBrush = AppServices.Server?.StartError == null ? (IBrush)Brushes.SeaGreen : Brushes.IndianRed;
        }
    }

    void UpdateSync(SyncStatus s)
    {
        SyncText = s.Health switch
        {
            SyncHealth.Online => s.Pending > 0 ? $"Sending {s.Pending}…" : "Connected",
            SyncHealth.Offline => s.Pending > 0 ? $"Offline · {s.Pending} waiting" : "Offline",
            _ => "Connecting…"
        };
        SyncBrush = s.Health == SyncHealth.Online ? Brushes.SeaGreen : s.Health == SyncHealth.Offline ? Brushes.DarkOrange : Brushes.Gray;
    }

    void ApplyStore()
    {
        var store = AppServices.Store;
        StoreName = store.BusinessName;
        Logo = ImageTools.ToBitmap(store.LogoPng);
        ThemeService.Apply(store);
    }

    void UpdateLicenseBanner(LicenseState s) =>
        LicenseBanner = s.Status == LicenseStatus.Trial && s.DaysLeft is { } d ? $"Free trial · {d} day{(d == 1 ? "" : "s")} left" : "";

    /// <summary>Re-checks the license twice a day; stops selling only when the license really ended.</summary>
    async Task LicenseHeartbeatAsync()
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromHours(12));
            var s = await AppServices.License.RefreshAsync();
            if (!s.CanSell && Current is not SellViewModel { HasCart: true })
                Current = new LicenseGateViewModel(s);
        }
    }

    // ------------------------------------------------------------------ navigation
    public void ShowLock()
    {
        AppServices.CurrentEmployee = null;
        Current = new LockViewModel();
        NoteActivity();
        StartUpdateChecks();
    }

    SellViewModel? _sell;
    public void ShowSell()
    {
        _sell ??= new SellViewModel();
        _sell.OnShown();
        Current = _sell;
    }

    public async Task ShowBackOfficeAsync(string? page = null)
    {
        if (!AppServices.CanManage)
        {
            var manager = await RequestApprovalAsync("Back office needs a manager or owner.");
            if (manager == null) return;
        }
        Current = new BackOfficeViewModel(page);
    }

    public void AfterSetup()
    {
        _sell = null;
        _ = StartAsync();
    }

    // ------------------------------------------------------------------ manager approval
    public Task<Employee?> RequestApprovalAsync(string reason)
    {
        if (AppServices.CanManage) return Task.FromResult(AppServices.CurrentEmployee);
        _approval = new TaskCompletionSource<Employee?>();
        ApprovalReason = reason;
        ApprovalPin = "";
        IsApprovalOpen = true;
        return _approval.Task;
    }

    [RelayCommand]
    void ApprovalKey(string key)
    {
        if (key == "back") { if (ApprovalPin.Length > 0) ApprovalPin = ApprovalPin[..^1]; return; }
        if (ApprovalPin.Length < 8) ApprovalPin += key;
    }

    [RelayCommand]
    async Task ApproveAsync()
    {
        var e = await AppServices.Data.SignInAsync(ApprovalPin);
        if (e == null || e.Role < EmployeeRole.Manager) { ShowToast("That PIN can't approve this.", true); ApprovalPin = ""; return; }
        IsApprovalOpen = false;
        _approval?.TrySetResult(e);
    }

    [RelayCommand]
    void CancelApproval()
    {
        IsApprovalOpen = false;
        _approval?.TrySetResult(null);
    }

    public string ApprovalDots => new('●', ApprovalPin.Length);
    partial void OnApprovalPinChanged(string value) => OnPropertyChanged(nameof(ApprovalDots));

    // ------------------------------------------------------------------ toast
    public void ShowToast(string message, bool error = false)
    {
        Toast = message;
        ToastIsError = error;
        IsToastVisible = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(error ? 6 : 3), DispatcherPriority.Normal, (_, _) => { IsToastVisible = false; _toastTimer?.Stop(); });
        _toastTimer.Start();
    }

    [RelayCommand] void DismissToast() => IsToastVisible = false;
}
