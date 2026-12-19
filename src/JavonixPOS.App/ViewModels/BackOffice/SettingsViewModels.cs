using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Hardware;
using JavonixPOS.Infrastructure.Import;
using JavonixPOS.Infrastructure.Licensing;
using JavonixPOS.Infrastructure.Payments;
using JavonixPOS.Infrastructure.Platform;
using JavonixPOS.Infrastructure.Sync;

namespace JavonixPOS.App.ViewModels.BackOffice;

// ====================================================================== import
public sealed partial class ImportViewModel : ViewModelBase
{
    [ObservableProperty] private string _fileName = "";
    [ObservableProperty] private ImportPreview? _preview;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _result = "";
    public ObservableCollection<ImportRow> Problems { get; } = new();

    public bool HasPreview => Preview != null;
    public string Summary => Preview == null ? "" :
        $"{Preview.NewCount} new item(s), {Preview.UpdateCount} update(s)" +
        (Preview.NewCategories.Count > 0 ? $", {Preview.NewCategories.Count} new categor{(Preview.NewCategories.Count == 1 ? "y" : "ies")} ({string.Join(", ", Preview.NewCategories)})" : "") +
        (Preview.ProblemCount > 0 ? $". {Preview.ProblemCount} row(s) will be skipped:" : ".");

    partial void OnPreviewChanged(ImportPreview? value) { OnPropertyChanged(nameof(HasPreview)); OnPropertyChanged(nameof(Summary)); }

    [RelayCommand]
    async Task ChooseAsync()
    {
        var file = await DialogService.OpenFileAsync("Choose your inventory file", ("Excel or CSV", new[] { "*.xlsx", "*.csv", "*.txt" }));
        var path = file?.TryGetLocalPath();
        if (path == null) return;
        Busy = true; Result = ""; Problems.Clear();
        try
        {
            FileName = Path.GetFileName(path);
            Preview = await Task.Run(() => AppServices.Importer.PreviewAsync(path));
            foreach (var r in Preview.Rows.Where(r => r.Problem.Length > 0).Take(50)) Problems.Add(r);
        }
        catch (Exception e) { Result = "Couldn't read that file: " + e.Message; Preview = null; }
        finally { Busy = false; }
    }

    [RelayCommand]
    async Task ApplyAsync()
    {
        if (Preview == null) return;
        Busy = true;
        try
        {
            var n = await AppServices.Importer.ApplyAsync(Preview, AppServices.CurrentEmployee?.Name ?? "");
            Result = $"Done — {n} item(s) imported or updated.";
            Preview = null;
            Problems.Clear();
        }
        catch (Exception e) { Result = "Import stopped: " + e.Message; AppPaths.Log("Import: " + e); }
        finally { Busy = false; }
    }

    [RelayCommand]
    async Task TemplateAsync()
    {
        var path = await DialogService.SaveFileAsync("Save the inventory template", "JavonixPOS inventory template.xlsx", "xlsx");
        if (path == null) return;
        InventoryImporter.WriteTemplate(path);
        DialogService.OpenFolder(path);
    }
}

// ====================================================================== sales history
public sealed partial class SalesHistoryViewModel : ViewModelBase
{
    public ObservableCollection<Sale> Sales { get; } = new();
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private Sale? _selected;
    public bool HasSelected => Selected != null;
    public bool CanRefund => Selected?.Status == SaleStatus.Completed;
    public string PaymentsText => Selected == null ? "" : string.Join("\n", Selected.Payments.Select(p =>
        $"{p.Provider} {(p.Last4.Length > 0 ? "••" + p.Last4 + " " : "")}{p.Amount:C}{(p.Change > 0 ? $" (change {p.Change:C})" : "")}"));

    public SalesHistoryViewModel() => _ = LoadAsync();

    async Task LoadAsync()
    {
        var id = Selected?.Id;
        Sales.Clear();
        foreach (var s in await AppServices.Sales.RecentAsync(200, Search.Trim())) Sales.Add(s);
        Selected = Sales.FirstOrDefault(s => s.Id == id);
    }

    partial void OnSearchChanged(string value) => _ = LoadAsync();
    partial void OnSelectedChanged(Sale? value)
    {
        foreach (var p in new[] { nameof(HasSelected), nameof(CanRefund), nameof(PaymentsText) }) OnPropertyChanged(p);
    }

    [RelayCommand]
    async Task ReprintAsync()
    {
        if (Selected == null) return;
        var err = await ReceiptService.PrintSaleAsync(Selected, false, "COPY");
        ShellViewModel.Instance.ShowToast(err ?? "Reprinted.", err != null);
    }

    [RelayCommand]
    async Task RefundAsync()
    {
        if (Selected is not { Status: SaleStatus.Completed } sale) return;
        var approver = await ShellViewModel.Instance.RequestApprovalAsync("Refunds need a manager.");
        if (approver == null) return;

        // Stripe card payments are refunded to the card automatically
        var notes = new List<string>();
        foreach (var p in sale.Payments.Where(p => p.Method == PaymentMethod.Card && p.Reference.Length > 0))
        {
            var key = SecretProtector.Unprotect(AppServices.Station.StripeSecretKey);
            if (key.Length == 0) { notes.Add("Refund the card payment in your Stripe dashboard."); continue; }
            var r = await new StripeTerminalProcessor(key, AppServices.Station.StripeReaderId).RefundAsync(p.Reference, p.Amount, CancellationToken.None);
            if (!r.Approved) { ShellViewModel.Instance.ShowToast("Stripe refused the refund: " + r.Message, true); return; }
            notes.Add($"{p.Amount:C} refunded to the card.");
        }
        foreach (var p in sale.Payments.Where(p => p.Method == PaymentMethod.ExternalCard))
            notes.Add($"Refund {p.Amount:C} on your {p.Provider}.");
        var cash = sale.Payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount);
        if (cash > 0) { notes.Add($"Give back {cash:C} cash."); await ReceiptService.OpenDrawerAsync(); }

        await AppServices.Sales.RefundAsync(sale.Id, approver.Name);
        ShellViewModel.Instance.ShowToast("Refunded. " + string.Join(" ", notes));
        await LoadAsync();
    }
}

// ====================================================================== look & receipt
public sealed partial class BrandingViewModel : ViewModelBase
{
    [ObservableProperty] private StoreProfile _store;
    [ObservableProperty] private Bitmap? _logo;
    [ObservableProperty] private string _primaryColor;
    [ObservableProperty] private string _accentColor;
    [ObservableProperty] private bool _darkMode;
    [ObservableProperty] private double _tileSize;
    public IReadOnlyList<string> Swatches => ThemeService.Swatches;
    public IReadOnlyList<BusinessType> BusinessTypes { get; } = Enum.GetValues<BusinessType>();

    public BrandingViewModel()
    {
        _store = JsonSerializer.Deserialize<StoreProfile>(JsonSerializer.Serialize(AppServices.Store))!;
        _logo = ImageTools.ToBitmap(_store.LogoPng);
        _primaryColor = _store.PrimaryColor;
        _accentColor = _store.AccentColor;
        _darkMode = _store.Theme == ThemeMode.Dark;
        _tileSize = _store.TileSize;
    }

    // live preview while choosing
    partial void OnPrimaryColorChanged(string value) => Preview();
    partial void OnAccentColorChanged(string value) => Preview();
    partial void OnDarkModeChanged(bool value) => Preview();
    void Preview()
    {
        Store.PrimaryColor = PrimaryColor;
        Store.AccentColor = AccentColor;
        Store.Theme = DarkMode ? ThemeMode.Dark : ThemeMode.Light;
        ThemeService.Apply(Store);
    }

    [RelayCommand] void PickPrimary(string hex) => PrimaryColor = hex;
    [RelayCommand] void PickAccent(string hex) => AccentColor = hex;

    [RelayCommand]
    async Task PickLogoAsync()
    {
        var file = await DialogService.OpenFileAsync("Choose your logo", ("Pictures", new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp" }));
        if (file == null) return;
        await using var s = await file.OpenReadAsync();
        Store.LogoPng = ImageTools.LoadAndShrink(s, 600);
        Logo = ImageTools.ToBitmap(Store.LogoPng);
    }

    [RelayCommand] void RemoveLogo() { Store.LogoPng = null; Logo = null; }

    [RelayCommand]
    async Task SaveAsync()
    {
        Preview();
        Store.TileSize = (int)TileSize;
        await AppServices.Data.SaveAsync(Store);
        await AppServices.ReloadStoreAsync();
        ShellViewModel.Instance.ShowToast("Saved. Every register picks this up automatically.");
    }

    [RelayCommand]
    void Revert()
    {
        ThemeService.Apply(AppServices.Store);
        ShellViewModel.Instance.Current = new BackOfficeViewModel("Look & receipt");
    }
}

// ====================================================================== hardware (this register only)
public sealed partial class HardwareViewModel : ViewModelBase
{
    readonly StationConfig _st = AppServices.Station;
    public IReadOnlyList<PrinterKind> PrinterKinds { get; } = Enum.GetValues<PrinterKind>();
    public IReadOnlyList<DrawerKind> DrawerKinds { get; } = Enum.GetValues<DrawerKind>();
    public IReadOnlyList<CardProvider> CardProviders { get; } = Enum.GetValues<CardProvider>();
    public ObservableCollection<string> InstalledPrinters { get; } = new();
    public ObservableCollection<string> Ports { get; } = new();
    public ObservableCollection<ReaderInfo> Readers { get; } = new();

    [ObservableProperty] private PrinterKind _printer;
    [ObservableProperty] private string _printerAddress;
    [ObservableProperty] private string? _printerName;
    [ObservableProperty] private string? _printerPort;
    [ObservableProperty] private decimal? _printerBaud;
    [ObservableProperty] private bool _wide;
    [ObservableProperty] private bool _cutPaper;
    [ObservableProperty] private bool _autoPrint;
    [ObservableProperty] private DrawerKind _drawer;
    [ObservableProperty] private string? _drawerPort;
    [ObservableProperty] private string? _scannerPort;
    [ObservableProperty] private CardProvider _card;
    [ObservableProperty] private string _stripeKey = "";
    [ObservableProperty] private ReaderInfo? _reader;
    [ObservableProperty] private string _externalName;
    [ObservableProperty] private bool _askForLast4;
    [ObservableProperty] private bool _customerDisplay;
    [ObservableProperty] private bool _fullscreen;
    [ObservableProperty] private string _status = "";

    public bool ShowNetwork => Printer == PrinterKind.Network;
    public bool ShowQueue => Printer is PrinterKind.WindowsPrinter or PrinterKind.SystemQueue;
    public bool ShowSerial => Printer == PrinterKind.Serial;
    public bool ShowDrawerPort => Drawer == DrawerKind.Serial;
    public bool ShowStripe => Card == CardProvider.StripeTerminal;
    public bool ShowExternal => Card == CardProvider.ExternalReader;
    public bool IsJoined => _st.Role == StationRole.Joined;
    public string StripeKeyHint => _st.StripeSecretKey.Length > 0 ? "A key is saved. Paste a new one to replace it." : "Paste your Stripe secret key (sk_live_… or sk_test_…).";

    public HardwareViewModel()
    {
        _printer = _st.Printer;
        _printerAddress = _st.PrinterAddress;
        _printerName = _st.PrinterName;
        _printerPort = _st.PrinterSerialPort;
        _printerBaud = _st.PrinterBaud;
        _wide = _st.CharsPerLine >= 42;
        _cutPaper = _st.CutPaper;
        _autoPrint = _st.AutoPrint;
        _drawer = _st.Drawer;
        _drawerPort = _st.DrawerSerialPort;
        _scannerPort = _st.ScannerSerialPort;
        _card = _st.Card;
        _externalName = _st.ExternalReaderName;
        _askForLast4 = _st.AskForLast4;
        _customerDisplay = _st.CustomerDisplay;
        _fullscreen = _st.Fullscreen;
        foreach (var p in ReceiptPrinter.InstalledPrinters()) InstalledPrinters.Add(p);
        Ports.Add("");
        foreach (var p in ReceiptPrinter.SerialPorts()) Ports.Add(p);
        if (_st.StripeReaderId.Length > 0) { var r = new ReaderInfo(_st.StripeReaderId, _st.StripeReaderLabel, "", "saved"); Readers.Add(r); _reader = r; }
    }

    partial void OnPrinterChanged(PrinterKind value) { OnPropertyChanged(nameof(ShowNetwork)); OnPropertyChanged(nameof(ShowQueue)); OnPropertyChanged(nameof(ShowSerial)); }
    partial void OnDrawerChanged(DrawerKind value) => OnPropertyChanged(nameof(ShowDrawerPort));
    partial void OnCardChanged(CardProvider value) { OnPropertyChanged(nameof(ShowStripe)); OnPropertyChanged(nameof(ShowExternal)); }

    void Apply()
    {
        _st.Printer = Printer;
        _st.PrinterAddress = PrinterAddress.Trim();
        _st.PrinterName = PrinterName ?? "";
        _st.PrinterSerialPort = PrinterPort ?? "";
        _st.PrinterBaud = (int)(PrinterBaud ?? 9600);
        _st.CharsPerLine = Wide ? 42 : 32;
        _st.CutPaper = CutPaper;
        _st.AutoPrint = AutoPrint;
        _st.Drawer = Drawer;
        _st.DrawerSerialPort = DrawerPort ?? "";
        _st.ScannerSerialPort = ScannerPort ?? "";
        _st.Card = Card;
        if (StripeKey.Trim().Length > 0) _st.StripeSecretKey = SecretProtector.Protect(StripeKey.Trim());
        if (Reader != null) { _st.StripeReaderId = Reader.Id; _st.StripeReaderLabel = Reader.Label.Length > 0 ? Reader.Label : Reader.DeviceType; }
        _st.ExternalReaderName = ExternalName.Trim().Length > 0 ? ExternalName.Trim() : "Card reader";
        _st.AskForLast4 = AskForLast4;
        _st.CustomerDisplay = CustomerDisplay;
        _st.Fullscreen = Fullscreen;
    }

    [RelayCommand]
    void Save()
    {
        Apply();
        _st.Save();
        AppServices.Scanner.Start(_st.ScannerSerialPort);
        StripeKey = "";
        OnPropertyChanged(nameof(StripeKeyHint));
        ShellViewModel.Instance.ShowToast("Hardware settings saved for this register.");
    }

    [RelayCommand]
    async Task TestPrintAsync()
    {
        Apply();
        try { await AppServices.Printer.TestAsync(AppServices.Store.BusinessName); Status = "Test sent to the printer."; }
        catch (Exception e) { Status = "Printing failed: " + e.Message; }
    }

    [RelayCommand]
    async Task TestDrawerAsync()
    {
        Apply();
        var err = await ReceiptService.OpenDrawerAsync();
        Status = err ?? "Drawer pulse sent.";
    }

    [RelayCommand]
    async Task LoadReadersAsync()
    {
        var key = StripeKey.Trim().Length > 0 ? StripeKey.Trim() : SecretProtector.Unprotect(_st.StripeSecretKey);
        if (key.Length == 0) { Status = "Paste your Stripe secret key first."; return; }
        try
        {
            Readers.Clear();
            foreach (var r in await StripeTerminalProcessor.ListReadersAsync(key)) Readers.Add(r);
            Reader = Readers.FirstOrDefault();
            Status = Readers.Count == 0 ? "No readers on this Stripe account yet. Register one in the Stripe dashboard (Terminal → Readers)." : $"Found {Readers.Count} reader(s).";
        }
        catch (Exception e) { Status = "Stripe: " + e.Message; }
    }
}

// ====================================================================== network & registers
public sealed record StationRow(string Name, string Code, string Seen, bool Online, bool IsMain);

public sealed partial class NetworkViewModel : ViewModelBase
{
    readonly StationConfig _st = AppServices.Station;
    public ObservableCollection<StationRow> Stations { get; } = new();
    [ObservableProperty] private string _joinCode;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _lastBackup = "";

    public string RoleText => _st.Role switch
    {
        StationRole.Main => "This is the main register. It keeps the master inventory and the other registers connect to it.",
        StationRole.Joined => $"This register is connected to the main register at {_st.MainAddress}.",
        _ => "This is the only register. Turn it into the main register to add more registers on the same network."
    };
    public bool IsMain => _st.Role == StationRole.Main;
    public bool IsJoined => _st.Role == StationRole.Joined;
    public bool IsStandalone => _st.Role == StationRole.Standalone;
    public bool HostsData => _st.HostsDatabase;
    public string Addresses => string.Join("   ", Discovery.LocalAddresses());
    public string ServerError => AppServices.Server?.StartError ?? "";
    public string SyncText => AppServices.Sync?.Status is { } s ? $"{s.Message}{(s.Pending > 0 ? $" · {s.Pending} waiting to send" : "")}" : "";

    public NetworkViewModel()
    {
        _joinCode = _st.JoinCode;
        _ = LoadAsync();
    }

    async Task LoadAsync()
    {
        Stations.Clear();
        var list = await AppServices.Data.ReadAsync(db => Task.FromResult(db.Stations.Where(s => !s.IsDeleted).ToList()));
        foreach (var s in list.OrderBy(s => s.Code))
        {
            bool online = s.IsMain && _st.Role == StationRole.Main || s.LastSeenUtc > DateTime.UtcNow.AddMinutes(-1);
            Stations.Add(new StationRow(s.Name, s.Code, s.IsMain ? "Main register" : s.LastSeenUtc is { } t ? $"Last seen {t.ToLocalTime():g}" : "Never connected", online, s.IsMain));
        }
        LastBackup = _st.LastBackupUtc is { } b ? $"Last backup {b.ToLocalTime():g}" : "No backup yet";
    }

    [RelayCommand]
    async Task MakeMainAsync()
    {
        _st.Role = StationRole.Main;
        _st.JoinCode = MainServer.NewJoinCode();
        _st.Save();
        await AppServices.StartRoleAsync();
        ShellViewModel.Instance.HookSync();
        ShellViewModel.Instance.Current = new BackOfficeViewModel("Network");
        ShellViewModel.Instance.ShowToast("This is now the main register. Use the join code on your other registers.");
    }

    [RelayCommand]
    void NewCode()
    {
        AppServices.Server?.RegenerateJoinCode();
        JoinCode = _st.JoinCode;
    }

    [RelayCommand]
    void SyncNow()
    {
        AppServices.Sync?.Nudge();
        Status = "Syncing…";
    }

    [RelayCommand]
    async Task BackupAsync()
    {
        try
        {
            var file = await AppServices.Data.BackupAsync();
            _st.LastBackupUtc = DateTime.UtcNow;
            _st.Save();
            Status = "Backed up to " + file;
            await LoadAsync();
        }
        catch (Exception e) { Status = "Backup failed: " + e.Message; }
    }

    [RelayCommand] void OpenBackups() => DialogService.OpenFolder(AppPaths.Backups);
}

// ====================================================================== license
public sealed partial class LicenseViewModel : ViewModelBase
{
    [ObservableProperty] private LicenseState _state = AppServices.License.Current;
    [ObservableProperty] private string _key = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _message = "";

    public string PlanText => State.CanSell ? $"JavonixPOS {State.Limits.DisplayName}" : "Not active";
    public string VersionText => $"Version {JavonixPOS.Infrastructure.Updates.UpdateService.CurrentVersion}";

    [RelayCommand]
    async Task CheckUpdatesAsync()
    {
        Busy = true;
        var found = await AppServices.Updates.CheckAsync();
        Busy = false;
        if (found) ShellViewModel.Instance.RevealUpdateCard();
        ShellViewModel.Instance.ShowToast(found
            ? $"JavonixPOS {AppServices.Updates.Latest?.Version} is available — see the card in the corner."
            : "You have the newest version (or the update server can't be reached).");
    }
    public string Detail => State.Status switch
    {
        LicenseStatus.Trial => $"Free trial — {State.DaysLeft} day(s) left.",
        LicenseStatus.Active => State.ExpiresUtc is { } e ? $"Licensed to {State.CustomerName}. Renews or ends {e.ToLocalTime():MMMM d, yyyy}." : $"Licensed to {State.CustomerName}. No expiry.",
        _ => State.Message
    };
    public string KeyText => State.LicenseKey;
    public string Registers => State.CanSell ? $"Up to {State.Limits.MaxRegisters} register(s) on this plan" : "";
    public bool IsTrialOrNone => State.Status is LicenseStatus.Trial or LicenseStatus.NotActivated or LicenseStatus.Expired;
    public bool HasKey => State.LicenseKey.Length > 0 && State.Status != LicenseStatus.Trial;

    partial void OnStateChanged(LicenseState value)
    {
        foreach (var p in new[] { nameof(PlanText), nameof(Detail), nameof(KeyText), nameof(Registers), nameof(IsTrialOrNone), nameof(HasKey) }) OnPropertyChanged(p);
    }

    [RelayCommand]
    async Task ActivateAsync()
    {
        Busy = true;
        var s = await AppServices.License.ActivateAsync(Key);
        Busy = false;
        if (s.CanSell) { State = s; Key = ""; Message = "Activated. Thank you!"; } else Message = s.Message;
    }

    [RelayCommand]
    async Task CheckAsync()
    {
        Busy = true;
        State = await AppServices.License.RefreshAsync();
        Busy = false;
        Message = "Checked with the license server.";
    }

    [RelayCommand]
    async Task DeactivateAsync()
    {
        Busy = true;
        await AppServices.License.DeactivateAsync();
        State = AppServices.License.Current;
        Busy = false;
        Message = "This computer's seat is free. Activate the key on the new register.";
    }

    [RelayCommand] void Buy() => DialogService.OpenUrl(AppServices.BuyUrl);

    /// <summary>Season Pass: next season on the same key (also works early — the days are added on).</summary>
    [RelayCommand] void Renew() => DialogService.OpenUrl(AppServices.RenewUrl(State.LicenseKey));
}
