using System.Text.Json;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Data;
using JavonixPOS.Infrastructure.Hardware;
using JavonixPOS.Infrastructure.Import;
using JavonixPOS.Infrastructure.Licensing;
using JavonixPOS.Infrastructure.Platform;
using JavonixPOS.Infrastructure.Sync;

namespace JavonixPOS.App.Services;

/// <summary>Composition root: one instance of each service for the life of the app.</summary>
public static class AppServices
{
    public static StationConfig Station { get; private set; } = null!;
    public static PosData Data { get; private set; } = null!;
    public static SaleService Sales { get; private set; } = null!;
    public static ReportService Reports { get; private set; } = null!;
    public static InventoryImporter Importer { get; private set; } = null!;
    public static LicenseService License { get; private set; } = null!;
    public static ReceiptPrinter Printer { get; private set; } = null!;
    public static SerialScanner Scanner { get; } = new();
    public static MainServer? Server { get; private set; }
    public static SyncClient? Sync { get; private set; }

    public static StoreProfile Store { get; private set; } = new();
    public static Employee? CurrentEmployee { get; set; }
    public static event Action? StoreChanged;

    public static string BuyUrl { get; private set; } = "https://pos.javonixone.com/#pricing";
    public static string SupportEmail { get; private set; } = "support@javonixone.com";
    public static string DocsUrl { get; private set; } = "https://pos.javonixone.com/docs/";
    public static string SiteUrl => BuyUrl.Split('#')[0].TrimEnd('/');
    /// <summary>Season Pass renewal page: the website pre-selects the Season Pass and restarts this same key.</summary>
    public static string RenewUrl(string? key) => key is { Length: > 0 } k && k.StartsWith("JXP-", StringComparison.OrdinalIgnoreCase)
        ? $"{SiteUrl}/?renew={Uri.EscapeDataString(k)}#pricing" : BuyUrl;
    public static JavonixPOS.Infrastructure.Updates.UpdateService Updates { get; private set; } = null!;

    public static void Init()
    {
        Station = StationConfig.Load();
        Data = new PosData(Station);
        Sales = new SaleService(Data, Station);
        Reports = new ReportService(Data);
        Importer = new InventoryImporter(Data, Sales);
        Printer = new ReceiptPrinter(Station, bytes => Sync != null ? Sync.PrintViaMainAsync(bytes) : throw new InvalidOperationException("Not connected to a main register."));

        string licensingUrl = "https://api.javonixone.com";
        string updateFeed = "https://api.javonixone.com/updates/pos/latest.json";
        try
        {
            var file = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            if (File.Exists(file))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.TryGetProperty("Licensing", out var l) && l.TryGetProperty("BaseUrl", out var u)) licensingUrl = u.GetString() ?? licensingUrl;
                if (doc.RootElement.TryGetProperty("Updates", out var up) && up.TryGetProperty("FeedUrl", out var f)) updateFeed = f.GetString() ?? updateFeed;
                if (doc.RootElement.TryGetProperty("Website", out var w))
                {
                    if (w.TryGetProperty("BuyUrl", out var b)) BuyUrl = b.GetString() ?? BuyUrl;
                    if (w.TryGetProperty("SupportEmail", out var s)) SupportEmail = s.GetString() ?? SupportEmail;
                    if (w.TryGetProperty("DocsUrl", out var d)) DocsUrl = d.GetString() ?? DocsUrl;
                }
            }
        }
        catch (Exception e) { AppPaths.Log("appsettings.json: " + e.Message); }
        License = new LicenseService(licensingUrl);
        Updates = new JavonixPOS.Infrastructure.Updates.UpdateService(updateFeed);

        Db.EnsureCreated();
        Data.Changed += () => _ = ReloadStoreAsync();
    }

    /// <summary>Starts networking for this register's role (after setup, or on every launch).</summary>
    public static async Task StartRoleAsync()
    {
        await ReloadStoreAsync();
        if (Station.Role == StationRole.Main && Server == null)
        {
            Server = new MainServer(Data, Station, Printer, Reports);
            await Server.StartAsync();
        }
        if (Station.Role == StationRole.Joined && Sync == null)
        {
            Sync = new SyncClient(Data, Station);
            Sync.Start();
        }
        Scanner.Start(Station.ScannerSerialPort);
        _ = AutoBackupAsync();
    }

    public static async Task ReloadStoreAsync()
    {
        Store = await Data.GetStoreAsync();
        Avalonia.Threading.Dispatcher.UIThread.Post(() => StoreChanged?.Invoke());
    }

    /// <summary>One backup a day on the register that holds the data.</summary>
    static async Task AutoBackupAsync()
    {
        if (!Station.HostsDatabase) return;
        if (Station.LastBackupUtc is { } last && DateTime.UtcNow - last < TimeSpan.FromHours(20)) return;
        try
        {
            await Data.BackupAsync();
            Station.LastBackupUtc = DateTime.UtcNow;
            Station.Save();
        }
        catch (Exception e) { AppPaths.Log("Backup failed: " + e.Message); }
    }

    public static bool CanManage => CurrentEmployee?.Role >= EmployeeRole.Manager;

    public static async Task ShutdownAsync()
    {
        Sync?.Dispose();
        if (Server != null) await Server.DisposeAsync();
        Scanner.Dispose();
    }
}
