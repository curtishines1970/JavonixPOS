using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Infrastructure.Licensing;

namespace JavonixPOS.App.ViewModels;

/// <summary>PIN sign-in. Every sale is tied to the person who rang it up.</summary>
public sealed partial class LockViewModel : ViewModelBase
{
    [ObservableProperty] private string _pin = "";
    [ObservableProperty] private string _message = "Enter your PIN";
    [ObservableProperty] private bool _shake;

    public ShellViewModel Shell => ShellViewModel.Instance;
    public string Greeting => DateTime.Now.Hour switch { < 12 => "Good morning", < 17 => "Good afternoon", _ => "Good evening" };
    public string Dots => new string('●', Pin.Length) + new string('○', Math.Max(0, 4 - Pin.Length));

    partial void OnPinChanged(string value) => OnPropertyChanged(nameof(Dots));

    [RelayCommand]
    async Task KeyAsync(string key)
    {
        if (key == "back") { if (Pin.Length > 0) Pin = Pin[..^1]; return; }
        if (key == "clear") { Pin = ""; return; }
        if (Pin.Length >= 8) return;
        Pin += key;
        if (Pin.Length >= 4) await TryAsync(auto: true);
    }

    [RelayCommand] void Help() => HelpService.Open("selling", "sign-in");

    [RelayCommand] Task EnterAsync() => TryAsync(auto: false);

    async Task TryAsync(bool auto)
    {
        var e = await AppServices.Data.SignInAsync(Pin);
        if (e == null)
        {
            // PINs can be longer than 4 digits: only complain when the cashier presses Enter or reaches 8
            if (!auto || Pin.Length >= 8) { Message = "That PIN didn't match. Try again."; Pin = ""; }
            return;
        }
        AppServices.CurrentEmployee = e;
        Pin = "";
        ShellViewModel.Instance.ShowSell();
    }
}

/// <summary>Shown when the trial ended or the license needs attention. Data is never locked away: the owner can still sign in to the back office for reports and exports.</summary>
public sealed partial class LicenseGateViewModel : ViewModelBase
{
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _licenseKey = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _canStartTrial;

    public LicenseGateViewModel(LicenseState s) => Show(s);

    string _renewKey = "";
    [ObservableProperty] private bool _canRenew;

    void Show(LicenseState s)
    {
        CanStartTrial = s.Status == LicenseStatus.NotActivated;
        var key = s.LicenseKey.Length > 0 ? s.LicenseKey : AppServices.License.Current.LicenseKey;
        _renewKey = key.StartsWith("JXP-", StringComparison.OrdinalIgnoreCase) ? key : "";
        CanRenew = _renewKey.Length > 0 && s.Status != LicenseStatus.NotActivated;
        Title = s.Status switch
        {
            LicenseStatus.NotActivated => "Start your free trial",
            LicenseStatus.Expired => s.Edition == "Trial" ? "Your free trial has ended" : "Your plan has ended",
            LicenseStatus.NeedsCheckIn => "Connect to the internet",
            _ when s.Message.Contains("ended on", StringComparison.OrdinalIgnoreCase) => "Your plan has ended",
            _ => "License problem"
        };
        Message = s.Message.Length > 0 ? s.Message : "Try JavonixPOS free for 30 days. No credit card needed.";
    }

    [RelayCommand]
    async Task TrialAsync()
    {
        Busy = true;
        var s = await AppServices.License.StartTrialAsync(Email.Trim());
        Busy = false;
        if (s.CanSell) ShellViewModel.Instance.ShowLock(); else Show(s);
    }

    [RelayCommand]
    async Task ActivateAsync()
    {
        Busy = true;
        var s = await AppServices.License.ActivateAsync(LicenseKey);
        Busy = false;
        if (s.CanSell) ShellViewModel.Instance.ShowLock(); else Show(s);
    }

    [RelayCommand]
    async Task RetryAsync()
    {
        Busy = true;
        var s = await AppServices.License.RefreshAsync();
        Busy = false;
        if (s.CanSell) ShellViewModel.Instance.ShowLock(); else Show(s);
    }

    [RelayCommand] void Buy() => DialogService.OpenUrl(AppServices.BuyUrl);

    /// <summary>Season Pass: buy the next season on the same key — nothing on the registers changes.</summary>
    [RelayCommand] void Renew() => DialogService.OpenUrl(AppServices.RenewUrl(_renewKey));

    [RelayCommand] void Help() => HelpService.Open("license", "season-pass");

    [RelayCommand]
    async Task BackOfficeAsync()
    {
        // reports and exports stay available without a license
        var manager = await ShellViewModel.Instance.RequestApprovalAsync("Sign in as a manager or owner to open the back office.");
        if (manager == null) return;
        AppServices.CurrentEmployee = manager;
        await ShellViewModel.Instance.ShowBackOfficeAsync("Sales");
    }
}
