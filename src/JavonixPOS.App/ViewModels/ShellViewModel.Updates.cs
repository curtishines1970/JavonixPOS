using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Infrastructure.Platform;
using JavonixPOS.Infrastructure.Updates;

namespace JavonixPOS.App.ViewModels;

/// <summary>Automatic updates: the "new version" card, and installing when nobody is mid-sale.</summary>
public sealed partial class ShellViewModel
{
    [ObservableProperty] private bool _isUpdateCardVisible;
    [ObservableProperty] private string _updateTitle = "";
    [ObservableProperty] private string _updateText = "";
    [ObservableProperty] private string _updateButton = "";
    [ObservableProperty] private bool _updateBusy;
    [ObservableProperty] private bool _canDismissUpdate = true;

    DispatcherTimer? _updateTimer;
    string? _dismissedVersion;
    DateTime _lastActivity = DateTime.Now;

    public string AppVersion => UpdateService.CurrentVersion;

    /// <summary>Called once the register is running. Checks after a minute, then every 4 hours.</summary>
    void StartUpdateChecks()
    {
        if (_updateTimer != null) return;
        AppServices.Updates.Changed += () => Dispatcher.UIThread.Post(RefreshUpdateCard);
        DispatcherTimer.RunOnce(() => _ = AppServices.Updates.CheckAsync(), TimeSpan.FromMinutes(1));
        _updateTimer = new DispatcherTimer(TimeSpan.FromHours(4), DispatcherPriority.Background, (_, _) => _ = AppServices.Updates.CheckAsync());
        _updateTimer.Start();
        // a required update installs itself the first time the register sits idle on the sign-in screen
        new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => TryAutoInstall()).Start();
    }

    /// <summary>Marks when the register last went back to the sign-in screen (a required update waits 5 idle minutes).</summary>
    void NoteActivity() => _lastActivity = DateTime.Now;

    void RefreshUpdateCard()
    {
        var u = AppServices.Updates;
        var m = u.Latest;
        if (m == null || u.Stage == UpdateStage.None) { IsUpdateCardVisible = false; return; }

        CanDismissUpdate = !m.Mandatory;
        UpdateTitle = $"JavonixPOS {m.Version} is available";
        var notes = m.Notes.Length > 0 ? m.Notes : "Improvements and fixes.";
        (UpdateText, UpdateButton, UpdateBusy) = u.Stage switch
        {
            UpdateStage.Downloading => ($"{notes}\nDownloading in the background…", "Downloading…", true),
            UpdateStage.Ready => ($"{notes}\nInstalling takes about a minute; your sales and settings stay.", "Install now", false),
            UpdateStage.Failed => ($"The download didn't finish ({u.LastError}). It will try again later.", "Try again", false),
            _ when !u.CanInstallHere => ($"{notes}\nDownload the new version and install it over this one.", "Download", false),
            _ => (notes, "Install now", true),
        };
        if (m.Mandatory) UpdateText = "Required update. It installs by itself when this register is idle on the sign-in screen.\n" + UpdateText;
        IsUpdateCardVisible = m.Mandatory || _dismissedVersion != m.Version;
    }

    /// <summary>Shows the card again even if "Later" was pressed (Back office → License → Check for updates).</summary>
    public void RevealUpdateCard() { _dismissedVersion = null; RefreshUpdateCard(); }

    [RelayCommand]
    void DismissUpdate()
    {
        if (!CanDismissUpdate) return;
        _dismissedVersion = AppServices.Updates.Latest?.Version;
        IsUpdateCardVisible = false;
    }

    [RelayCommand]
    async Task InstallUpdateAsync()
    {
        var u = AppServices.Updates;
        if (!u.CanInstallHere) { DialogService.OpenUrl("https://pos.javonixone.com/#download"); return; }
        if (u.Stage == UpdateStage.Failed) { await u.CheckAsync(); return; }
        if (u.Stage != UpdateStage.Ready) return;

        if (Current is SellViewModel { HasCart: true }) { ShowToast("Finish or hold the current sale first.", true); return; }
        if (await RequestApprovalAsync("Installing an update needs a manager.") == null) return;
        Install();
    }

    void TryAutoInstall()
    {
        var u = AppServices.Updates;
        if (u.Latest is not { Mandatory: true } || u.Stage != UpdateStage.Ready) return;
        if (Current is not LockViewModel || (DateTime.Now - _lastActivity) < TimeSpan.FromMinutes(5)) return;
        Install();
    }

    void Install()
    {
        if (!AppServices.Updates.StartInstall())
        {
            ShowToast("The update didn't start: " + AppServices.Updates.LastError, true);
            return;
        }
        AppPaths.Log("Closing for the update.");
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.Shutdown();
    }
}
