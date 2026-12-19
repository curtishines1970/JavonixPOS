using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Licensing;
using JavonixPOS.Infrastructure.Platform;
using JavonixPOS.Infrastructure.Sync;

namespace JavonixPOS.App.ViewModels;

public sealed record BusinessTypeOption(BusinessType Type, string Title, string Blurb, Avalonia.Media.StreamGeometry Icon);
public sealed record SetupStep(int Number, string Title, bool IsCurrent, bool IsDone)
{
    public bool IsTodo => !IsCurrent && !IsDone;
}

/// <summary>
/// First-run wizard. Three ways in: the only register, the main register (others connect to it),
/// or joining a main register already on the network (found automatically).
/// </summary>
public sealed partial class SetupViewModel : ViewModelBase
{
    [ObservableProperty] private string _step = "welcome";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _error = "";

    // mode
    [ObservableProperty] private StationRole _mode = StationRole.Standalone;

    // business
    [ObservableProperty] private string _businessName = "";
    [ObservableProperty] private BusinessTypeOption? _businessType;
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _address = "";
    [ObservableProperty] private string _cityStateZip = "";
    [ObservableProperty] private string _state = "";
    [ObservableProperty] private string _stationName = Environment.MachineName;

    // tax
    [ObservableProperty] private string _taxName = "Sales tax";
    [ObservableProperty] private decimal? _taxRate = 0m;
    [ObservableProperty] private bool _pricesIncludeTax;

    // owner
    [ObservableProperty] private string _ownerName = "";
    [ObservableProperty] private string _ownerPin = "";
    [ObservableProperty] private string _ownerPinConfirm = "";

    // look
    [ObservableProperty] private string _primaryColor = "#1F4D3A";
    [ObservableProperty] private byte[]? _logoPng;
    [ObservableProperty] private Bitmap? _logoPreview;

    // join
    public ObservableCollection<FoundMain> FoundMains { get; } = new();
    [ObservableProperty] private FoundMain? _selectedMain;
    [ObservableProperty] private string _manualAddress = "";
    [ObservableProperty] private string _joinCode = "";
    [ObservableProperty] private bool _searching;

    // license
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _licenseKey = "";
    [ObservableProperty] private string _licenseResult = "";

    public IReadOnlyList<BusinessTypeOption> BusinessTypes { get; } =
    [
        new(Core.Models.BusinessType.RetailStore, "Retail store", "A shop with shelves, barcodes and regulars.", Icons.Store),
        new(Core.Models.BusinessType.FireworksStand, "Fireworks stand or tent", "Seasonal, busy weekends, several registers, ID checks.", Icons.Fire),
        new(Core.Models.BusinessType.FoodTruck, "Food truck", "Menu buttons, add-ons, tips, spotty internet.", Icons.Truck),
        new(Core.Models.BusinessType.Restaurant, "Counter-service restaurant", "Menu items, modifiers and tips.", Icons.Receipt),
        new(Core.Models.BusinessType.PopUpOrMarket, "Pop-up, market or event", "Set up anywhere, sell fast, pack up.", Icons.Tag),
        new(Core.Models.BusinessType.Other, "Something else", "Start simple, tailor everything later.", Icons.Sparkle)
    ];

    public IReadOnlyList<string> Swatches => ThemeService.Swatches;
    public ObservableCollection<SetupStep> Steps { get; } = new();

    void BuildSteps()
    {
        (string Key, string Title)[] flow = Mode == StationRole.Joined
            ? new[] { ("join", "Find the main register"), ("license", "License"), ("done", "Ready to sell") }
            : new[] { ("business", "Your business"), ("tax", "Sales tax"), ("owner", "Owner PIN"), ("look", "Look & feel"), ("license", "License"), ("done", "Ready to sell") };
        var current = Array.FindIndex(flow, f => f.Key == Step);
        Steps.Clear();
        for (int i = 0; i < flow.Length; i++)
            Steps.Add(new SetupStep(i + 1, flow[i].Title, i == current, current > i));
    }

    public SetupViewModel()
    {
        BusinessType = BusinessTypes[0];
        BuildSteps();
    }

    // ------------------------------------------------------------------ step flags for the view
    [RelayCommand]
    void Help() => HelpService.Open(Step switch
    {
        "join" => "setup", "license" => "license", "tax" => "taxes", _ => "setup"
    }, Step == "join" ? "joining-a-main-register" : null);

    public bool IsWelcome => Step == "welcome";
    public bool IsJoin => Step == "join";
    public bool IsBusiness => Step == "business";
    public bool IsTax => Step == "tax";
    public bool IsOwner => Step == "owner";
    public bool IsLook => Step == "look";
    public bool IsLicense => Step == "license";
    public bool IsDone => Step == "done";
    public bool ShowBack => Step is "join" or "business" or "tax" or "owner" or "look";
    public bool ShowContinue => Step is "business" or "tax" or "owner" or "look";
    public string StepCaption => Step switch
    {
        "business" => "Step 1 of 5", "tax" => "Step 2 of 5", "owner" => "Step 3 of 5", "look" => "Step 4 of 5", "license" => Mode == StationRole.Joined ? "Step 2 of 2" : "Step 5 of 5",
        "join" => "Step 1 of 2", _ => ""
    };

    partial void OnStepChanged(string value)
    {
        Error = "";
        BuildSteps();
        foreach (var p in new[] { nameof(IsWelcome), nameof(IsJoin), nameof(IsBusiness), nameof(IsTax), nameof(IsOwner), nameof(IsLook), nameof(IsLicense), nameof(IsDone), nameof(ShowBack), nameof(ShowContinue), nameof(StepCaption) })
            OnPropertyChanged(p);
    }

    // ------------------------------------------------------------------ navigation
    [RelayCommand]
    void Choose(string mode)
    {
        Mode = Enum.Parse<StationRole>(mode);
        BuildSteps();
        if (Mode == StationRole.Joined) { Step = "join"; _ = SearchAsync(); }
        else Step = "business";
    }

    [RelayCommand]
    void Back() => Step = Step switch
    {
        "join" or "business" => "welcome",
        "tax" => "business",
        "owner" => "tax",
        "look" => "owner",
        _ => Step
    };

    [RelayCommand]
    async Task NextAsync()
    {
        Error = "";
        switch (Step)
        {
            case "business":
                if (string.IsNullOrWhiteSpace(BusinessName)) { Error = "What's the name of your business?"; return; }
                Step = "tax"; break;
            case "tax":
                if (TaxRate is null or < 0 or > 30) { Error = "Enter your sales tax rate as a percent, for example 8.25."; return; }
                Step = "owner"; break;
            case "owner":
                if (string.IsNullOrWhiteSpace(OwnerName)) { Error = "Enter your name."; return; }
                if (OwnerPin.Length < 4 || !OwnerPin.All(char.IsDigit)) { Error = "Choose a PIN of at least 4 digits."; return; }
                if (OwnerPin != OwnerPinConfirm) { Error = "The two PINs don't match."; return; }
                Step = "look"; break;
            case "look":
                await CreateStoreAsync();
                break;
        }
    }

    // ------------------------------------------------------------------ store creation (standalone / main)
    async Task CreateStoreAsync()
    {
        Busy = true;
        try
        {
            var st = AppServices.Station;
            st.Role = Mode;
            st.StoreId = Guid.NewGuid();
            st.StationId = Guid.NewGuid();
            st.StationCode = "A";
            st.StationName = string.IsNullOrWhiteSpace(StationName) ? "Register A" : StationName.Trim();
            if (Mode == StationRole.Main) st.JoinCode = MainServer.NewJoinCode();
            st.Save();

            var store = new StoreProfile
            {
                BusinessName = BusinessName.Trim(),
                BusinessType = BusinessType?.Type ?? Core.Models.BusinessType.RetailStore,
                Phone = Phone.Trim(), AddressLine = Address.Trim(), CityStateZip = CityStateZip.Trim(), State = State.Trim(),
                PrimaryColor = PrimaryColor, LogoPng = LogoPng, PricesIncludeTax = PricesIncludeTax,
                TipsEnabled = BusinessType?.Type is Core.Models.BusinessType.FoodTruck or Core.Models.BusinessType.Restaurant,
                ReceiptFooter = "Thank you! Come see us again."
            };
            await AppServices.Data.SeedAsync(store, OwnerName.Trim(), OwnerPin, TaxRate ?? 0, string.IsNullOrWhiteSpace(TaxName) ? "Sales tax" : TaxName.Trim());
            await AppServices.Data.SaveAsync(new Station { Id = st.StationId, Name = st.StationName, Code = "A", MachineId = MachineIdentity.MachineId, IsMain = true });
            await AppServices.ReloadStoreAsync();
            Step = "license";
        }
        catch (Exception e)
        {
            AppPaths.Log("Setup failed: " + e);
            Error = "Setup couldn't save: " + e.Message;
        }
        finally { Busy = false; }
    }

    // ------------------------------------------------------------------ look
    [RelayCommand] void PickColor(string hex) => PrimaryColor = hex;

    partial void OnPrimaryColorChanged(string value)
    {
        var preview = new StoreProfile { PrimaryColor = value };
        ThemeService.Apply(preview);
    }

    [RelayCommand]
    async Task PickLogoAsync()
    {
        var file = await DialogService.OpenFileAsync("Choose your logo", ("Pictures", new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp" }));
        if (file == null) return;
        await using var s = await file.OpenReadAsync();
        LogoPng = ImageTools.LoadAndShrink(s, 600);
        LogoPreview = ImageTools.ToBitmap(LogoPng);
    }

    // ------------------------------------------------------------------ join an existing store
    [RelayCommand]
    async Task SearchAsync()
    {
        Searching = true;
        FoundMains.Clear();
        try
        {
            foreach (var m in await Discovery.FindAsync(AppServices.Station.DiscoveryPort, TimeSpan.FromSeconds(3)))
                FoundMains.Add(m);
            SelectedMain = FoundMains.FirstOrDefault();
            if (FoundMains.Count == 0)
                Error = "No main register answered. Make sure it's on, set up as the main register, and on the same network — or type its address below.";
        }
        finally { Searching = false; }
    }

    [RelayCommand]
    async Task JoinAsync()
    {
        Error = "";
        var address = ManualAddress.Trim().Length > 0 ? ManualAddress.Trim() : SelectedMain?.Address;
        if (string.IsNullOrEmpty(address)) { Error = "Pick the main register from the list, or type its address."; return; }
        if (!address.Contains(':')) address += ":" + AppServices.Station.ApiPort;
        if (JoinCode.Trim().Length < 6) { Error = "Enter the 6-digit join code shown on the main register (Back office → Network)."; return; }

        Busy = true;
        try
        {
            var pair = await SyncClient.PairAsync(address, JoinCode.Trim(), StationName.Trim());
            var st = AppServices.Station;
            st.Role = StationRole.Joined;
            st.MainAddress = address;
            st.StoreId = pair.StoreId;
            st.StationId = pair.StationId;
            st.StationCode = pair.StationCode;
            st.StationName = StationName.Trim();
            st.StationToken = SecretProtector.Protect(pair.Token);
            st.Printer = PrinterKind.ViaMainRegister;   // share the main register's printer until one is set up here
            st.Save();
            await AppServices.StartRoleAsync();         // starts pulling the catalog right away
            BusinessName = pair.StoreName;
            Step = "license";
        }
        catch (Exception e) { Error = e is HttpRequestException ? $"Couldn't reach {address}. Check the address and that both computers are on the same network." : e.Message; }
        finally { Busy = false; }
    }

    // ------------------------------------------------------------------ license
    [RelayCommand]
    async Task StartTrialAsync()
    {
        Busy = true;
        var s = await AppServices.License.StartTrialAsync(Email.Trim());
        Busy = false;
        Show(s);
    }

    [RelayCommand]
    async Task ActivateAsync()
    {
        if (LicenseKey.Trim().Length < 10) { Error = "Enter the license key from your purchase email."; return; }
        Busy = true;
        var s = await AppServices.License.ActivateAsync(LicenseKey);
        Busy = false;
        Show(s);
    }

    void Show(LicenseState s)
    {
        if (s.CanSell)
        {
            LicenseResult = s.Status == LicenseStatus.Trial ? $"Your 30-day free trial is on. {s.DaysLeft} days to go." : $"Activated: JavonixPOS {s.Limits.DisplayName}.";
            Step = "done";
        }
        else Error = s.Message.Length > 0 ? s.Message : "That didn't work. Try again.";
    }

    [RelayCommand]
    void SkipLicense()
    {
        LicenseResult = "You can start the trial or enter a key from Back office → License.";
        Step = "done";
    }

    [RelayCommand] void Finish() => ShellViewModel.Instance.AfterSetup();
}
