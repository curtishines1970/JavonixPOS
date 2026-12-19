using System.Diagnostics;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using JavonixPOS.Core.Services;
using JavonixPOS.Infrastructure.Licensing;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.Infrastructure.Updates;

public enum UpdateStage { None, Available, Downloading, Ready, Failed }

/// <summary>
/// Automatic updates, the same way Citadel does them:
///   1. read updates/pos/latest.json from the license server (no cache),
///   2. check its signature with the public key built into the app (the Citadel signing key),
///   3. download the installer in the background and check its SHA-256 against the signed feed,
///   4. when nobody is mid-sale, run it silently; the installer reopens JavonixPOS when it's done.
/// Windows installs itself. On macOS and Linux the app says a new version is out and opens the download page.
/// </summary>
public sealed class UpdateService
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    readonly string _feedUrl;
    public UpdateService(string feedUrl) => _feedUrl = feedUrl;

    public static string CurrentVersion { get; } =
        (Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
         ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0").Split('+')[0];

    public UpdateManifest? Latest { get; private set; }
    public UpdateStage Stage { get; private set; }
    public string? InstallerPath { get; private set; }
    public string LastError { get; private set; } = "";
    public bool CanInstallHere => OperatingSystem.IsWindows();

    public event Action? Changed;

    /// <summary>Looks for a newer version. Returns true if one is available (and, on Windows, downloads it).</summary>
    public async Task<bool> CheckAsync(CancellationToken ct = default)
    {
        UpdateManifest? m;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, _feedUrl + (_feedUrl.Contains('?') ? "&" : "?") + "v=" + CurrentVersion);
            req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true, NoStore = true };
            using var res = await Http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode) return false;              // no feed yet, or offline
            m = await res.Content.ReadFromJsonAsync<UpdateManifest>(Json, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return false; }

        if (m == null || m.Version.Length == 0 || m.Url.Length == 0) return false;
        if (!IsTrusted(m)) { AppPaths.Log("Update feed refused: the signature doesn't match."); return false; }
        if (UpdateManifest.Compare(m.Version, CurrentVersion) <= 0) { Set(null, UpdateStage.None); return false; }

        if (Latest?.Version == m.Version && Stage is UpdateStage.Downloading or UpdateStage.Ready) return true;
        Set(m, UpdateStage.Available);
        if (CanInstallHere) _ = DownloadAsync(m, ct);
        return true;
    }

    static bool IsTrusted(UpdateManifest m)
    {
        try
        {
            if (!m.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
            return LicenseService.VerifySignature(m.SignedText(), Convert.FromBase64String(m.Signature));
        }
        catch (FormatException) { return false; }
    }

    async Task DownloadAsync(UpdateManifest m, CancellationToken ct)
    {
        try
        {
            Set(m, UpdateStage.Downloading);
            var dir = Directory.CreateDirectory(Path.Combine(AppPaths.DataDir, "Updates")).FullName;
            var name = Path.GetFileName(new Uri(m.Url).LocalPath);
            if (name.Length == 0 || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = $"JavonixPOS-Setup-{m.Version}.exe";
            var target = Path.Combine(dir, name);

            if (!File.Exists(target) || !HashMatches(target, m.Sha256))
            {
                var temp = target + ".part";
                await using (var src = await Http.GetStreamAsync(m.Url, ct))
                await using (var dst = File.Create(temp))
                    await src.CopyToAsync(dst, ct);
                if (!HashMatches(temp, m.Sha256))
                {
                    File.Delete(temp);
                    throw new InvalidDataException("The downloaded installer doesn't match the signed update feed.");
                }
                File.Move(temp, target, overwrite: true);
            }

            // keep only this installer
            foreach (var old in new DirectoryInfo(dir).GetFiles("*.exe").Where(f => !f.FullName.Equals(target, StringComparison.OrdinalIgnoreCase)))
                try { old.Delete(); } catch { }

            InstallerPath = target;
            Set(m, UpdateStage.Ready);
        }
        catch (Exception e)
        {
            LastError = e.Message;
            AppPaths.Log("Update download failed: " + e.Message);
            Set(m, UpdateStage.Failed);
        }
    }

    static bool HashMatches(string file, string expected)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s)).Equals(expected.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Starts the silent installer. The caller closes the app right after; the installer reopens it.</summary>
    public bool StartInstall()
    {
        if (!CanInstallHere || Stage != UpdateStage.Ready || InstallerPath == null || Latest == null) return false;
        if (!HashMatches(InstallerPath, Latest.Sha256)) { LastError = "The installer changed on disk."; Set(Latest, UpdateStage.Failed); return false; }
        try
        {
            AppPaths.Log($"Installing update {Latest.Version} (from {CurrentVersion}).");
            Process.Start(new ProcessStartInfo(InstallerPath, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /AUTOUPDATE")
            {
                UseShellExecute = true,        // lets Windows ask for administrator approval
            });
            return true;
        }
        catch (Exception e)
        {
            LastError = e.Message.Contains("canceled", StringComparison.OrdinalIgnoreCase)
                ? "Windows needs an administrator to approve the update." : e.Message;
            AppPaths.Log("Update install didn't start: " + e.Message);
            return false;
        }
    }

    void Set(UpdateManifest? m, UpdateStage stage)
    {
        Latest = m;
        Stage = stage;
        Changed?.Invoke();
    }
}
