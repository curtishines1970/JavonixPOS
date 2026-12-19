using System.Text.Json;
using System.Text.Json.Serialization;

namespace JavonixPOS.Infrastructure.Platform;

public enum StationRole
{
    NotConfigured,
    Standalone,   // the only register
    Main,         // holds the master database; other registers connect to it
    Joined        // connects to a main register on the network
}

public enum PrinterKind { None, Network, WindowsPrinter, Serial, SystemQueue, ViaMainRegister }
public enum DrawerKind { None, ThroughPrinter, Serial }
public enum CardProvider { None, StripeTerminal, ExternalReader }

/// <summary>Settings that belong to this one computer (never shared with other registers).</summary>
public sealed class StationConfig
{
    public StationRole Role { get; set; } = StationRole.NotConfigured;
    public Guid StoreId { get; set; }
    public Guid StationId { get; set; }
    public string StationName { get; set; } = Environment.MachineName;
    public string StationCode { get; set; } = "A";

    // Network
    public int ApiPort { get; set; } = 47821;
    public int DiscoveryPort { get; set; } = 47820;
    public string MainAddress { get; set; } = "";          // "192.168.1.20:47821" when Joined
    public string StationToken { get; set; } = "";         // protected
    public string JoinCode { get; set; } = "";             // shown on the main register

    // Receipt printer
    public PrinterKind Printer { get; set; } = PrinterKind.None;
    public string PrinterAddress { get; set; } = "";       // 192.168.1.50 (port 9100 assumed)
    public string PrinterName { get; set; } = "";          // Windows / CUPS queue name
    public string PrinterSerialPort { get; set; } = "";
    public int PrinterBaud { get; set; } = 9600;
    public int CharsPerLine { get; set; } = 42;            // 42 for 80 mm, 32 for 58 mm
    public bool CutPaper { get; set; } = true;
    public bool AutoPrint { get; set; }

    // Cash drawer
    public DrawerKind Drawer { get; set; } = DrawerKind.ThroughPrinter;
    public string DrawerSerialPort { get; set; } = "";

    // Scanner (keyboard-style scanners need nothing; serial scanners need a port)
    public string ScannerSerialPort { get; set; } = "";

    // Card payments
    public CardProvider Card { get; set; } = CardProvider.ExternalReader;
    public string StripeSecretKey { get; set; } = "";      // protected
    public string StripeReaderId { get; set; } = "";
    public string StripeReaderLabel { get; set; } = "";
    public string ExternalReaderName { get; set; } = "Card reader";
    public bool AskForLast4 { get; set; } = true;

    // Screens
    public bool CustomerDisplay { get; set; }
    public bool Fullscreen { get; set; }

    // Backups
    public DateTime? LastBackupUtc { get; set; }

    [JsonIgnore] public bool IsConfigured => Role != StationRole.NotConfigured;
    [JsonIgnore] public bool HostsDatabase => Role is StationRole.Standalone or StationRole.Main;

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static StationConfig Load()
    {
        try
        {
            if (File.Exists(AppPaths.StationConfig))
                return JsonSerializer.Deserialize<StationConfig>(File.ReadAllText(AppPaths.StationConfig), Json) ?? new();
        }
        catch (Exception e) { AppPaths.Log("station.json could not be read: " + e.Message); }
        return new StationConfig();
    }

    public void Save()
    {
        var tmp = AppPaths.StationConfig + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, AppPaths.StationConfig, overwrite: true);
    }
}
