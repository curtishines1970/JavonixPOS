using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace JavonixPOS.Infrastructure.Platform;

public static class AppPaths
{
    /// <summary>
    /// Windows: C:\ProgramData\JavonixPOS (shared by every Windows user on the register; the installer grants write access).
    /// macOS/Linux: the user's application-data folder.
    /// </summary>
    public static string DataDir { get; } = Init();

    static string Init()
    {
        var root = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Environment.GetEnvironmentVariable("JAVONIXPOS_DATA") is { Length: > 0 } custom ? custom : Path.Combine(root, "JavonixPOS");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string Database => Path.Combine(DataDir, "javonixpos.db");
    public static string StationConfig => Path.Combine(DataDir, "station.json");
    public static string LicenseFile => Path.Combine(DataDir, "license.json");
    public static string HeldOrders => Path.Combine(DataDir, "held-orders.json");
    public static string Backups => Directory.CreateDirectory(Path.Combine(DataDir, "Backups")).FullName;
    public static string Logs => Directory.CreateDirectory(Path.Combine(DataDir, "Logs")).FullName;

    public static void Log(string message)
    {
        try { File.AppendAllText(Path.Combine(Logs, $"{DateTime.Now:yyyy-MM-dd}.log"), $"{DateTime.Now:HH:mm:ss} {message}{Environment.NewLine}"); }
        catch { /* logging must never break a sale */ }
    }
}

/// <summary>A stable id for this computer (used for licensing and for joining a store).</summary>
public static class MachineIdentity
{
    static string? _id;

    public static string MachineId => _id ??= Compute();
    public static string MachineName => Environment.MachineName;

    static string Compute()
    {
        string raw = "";
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                raw = key?.GetValue("MachineGuid") as string ?? "";
            }
            else if (OperatingSystem.IsLinux())
            {
                raw = File.Exists("/etc/machine-id") ? File.ReadAllText("/etc/machine-id").Trim() : "";
            }
            else if (OperatingSystem.IsMacOS())
            {
                var psi = new System.Diagnostics.ProcessStartInfo("ioreg", "-rd1 -c IOPlatformExpertDevice") { RedirectStandardOutput = true, UseShellExecute = false };
                using var p = System.Diagnostics.Process.Start(psi);
                var output = p?.StandardOutput.ReadToEnd() ?? "";
                var line = output.Split('\n').FirstOrDefault(l => l.Contains("IOPlatformUUID"));
                raw = line?.Split('"').ElementAtOrDefault(3) ?? "";
            }
        }
        catch { }

        if (string.IsNullOrWhiteSpace(raw))
        {
            // fall back to an id we create once and keep
            var file = Path.Combine(AppPaths.DataDir, "machine.id");
            if (!File.Exists(file)) File.WriteAllText(file, Guid.NewGuid().ToString("N"));
            raw = File.ReadAllText(file).Trim();
        }
        // licensing server accepts hex + dashes, max 40
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("javonixpos:" + raw)))[..32];
    }
}

/// <summary>Keeps secrets (Stripe keys) unreadable to other Windows accounts; plain base64 elsewhere.</summary>
public static class SecretProtector
{
    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        var bytes = Encoding.UTF8.GetBytes(plain);
        if (OperatingSystem.IsWindows())
            return "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(bytes, Entropy, DataProtectionScope.LocalMachine));
        return "b64:" + Convert.ToBase64String(bytes);
    }

    public static string Unprotect(string stored)
    {
        try
        {
            if (string.IsNullOrEmpty(stored)) return "";
            if (stored.StartsWith("dpapi:") && OperatingSystem.IsWindows())
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored[6..]), Entropy, DataProtectionScope.LocalMachine));
            if (stored.StartsWith("b64:")) return Encoding.UTF8.GetString(Convert.FromBase64String(stored[4..]));
            return stored;
        }
        catch { return ""; }
    }

    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("JavonixPOS.v1");
}
