using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JavonixPOS.Core.Services;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.Infrastructure.Licensing;

public enum LicenseStatus { NotActivated, Active, Trial, Expired, NeedsCheckIn, Invalid }

public sealed class LicenseState
{
    public LicenseStatus Status { get; init; }
    public string Edition { get; init; } = "";
    public string LicenseKey { get; init; } = "";
    public string CustomerName { get; init; } = "";
    public DateTime? ExpiresUtc { get; init; }
    public DateTime? ValidateByUtc { get; init; }
    public string Message { get; init; } = "";

    public bool CanSell => Status is LicenseStatus.Active or LicenseStatus.Trial;
    public EditionLimits Limits => EditionLimits.For(CanSell ? Edition : null);
    public int? DaysLeft => ExpiresUtc is { } e ? Math.Max(0, (int)Math.Ceiling((e - DateTime.UtcNow).TotalDays)) : null;
}

/// <summary>
/// Talks to the Jitdesigns licensing server (RfidInventory.LicensingApi → /api/pos/license/*).
/// The server signs every answer with its ECDSA P-256 key; the app checks the signature with the public key
/// built into it, so a license file can't be edited. The register works offline until "validateByUtc"
/// (the server's offline grace, 30 days by default), then needs one successful check-in.
/// </summary>
public sealed class LicenseService
{
    public const string Product = "JAVONIXPOS";
    readonly string _baseUrl;
    readonly string _appVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public LicenseService(string baseUrl) => _baseUrl = baseUrl.TrimEnd('/');

    public LicenseState Current { get; private set; } = new() { Status = LicenseStatus.NotActivated };
    public event Action<LicenseState>? Changed;

    sealed record StoredLicense(string Payload, string Signature, DateTime LastSeenUtc);
    sealed record SignedResponse(string Payload, string Signature);
    sealed record Payload(string LicenseKey, string Product, string Edition, string CustomerName, string Email, string MachineId,
        DateTime IssuedUtc, DateTime? ExpiresUtc, DateTime? MaintenanceUntilUtc, DateTime ValidateByUtc, int MaxActivations);

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ------------------------------------------------------------------ public API
    /// <summary>Reads the saved license and, when possible, refreshes it with the server.</summary>
    public async Task<LicenseState> RefreshAsync(bool goOnline = true)
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("JAVONIXPOS_DEV_LICENSE") == "1")
            return Set(new LicenseState { Status = LicenseStatus.Trial, Edition = "Trial", CustomerName = "Developer", ExpiresUtc = DateTime.UtcNow.AddDays(30), Message = "Developer mode" });
#endif
        var local = Evaluate(Load());
        if (!goOnline || local.LicenseKey.Length == 0) return Set(local);

        try
        {
            var res = await Http.PostAsJsonAsync($"{_baseUrl}/api/pos/license/validate",
                new { licenseKey = local.LicenseKey, machineId = MachineIdentity.MachineId, machineName = MachineIdentity.MachineName, appVersion = _appVersion });
            if (res.IsSuccessStatusCode) return Set(await AcceptAsync(res));
            if ((int)res.StatusCode is 403 or 410)
            {
                var msg = await ErrorAsync(res);
                return Set(new LicenseState { Status = LicenseStatus.Invalid, LicenseKey = local.LicenseKey, Edition = local.Edition, Message = msg });
            }
        }
        catch (Exception e) { AppPaths.Log("License check-in failed (offline?): " + e.Message); }
        return Set(local);   // offline: the saved, signed license still counts until validateBy
    }

    public Task<LicenseState> StartTrialAsync(string email) =>
        CallAsync("trial", new { machineId = MachineIdentity.MachineId, machineName = MachineIdentity.MachineName, email, appVersion = _appVersion });

    public Task<LicenseState> ActivateAsync(string key) =>
        CallAsync("activate", new { licenseKey = key.Trim().ToUpperInvariant(), machineId = MachineIdentity.MachineId, machineName = MachineIdentity.MachineName, appVersion = _appVersion });

    /// <summary>Frees this computer's seat so the key can be used on another register.</summary>
    public async Task DeactivateAsync()
    {
        if (Current.LicenseKey.Length > 0)
            try
            {
                await Http.PostAsJsonAsync($"{_baseUrl}/api/pos/license/deactivate",
                    new { licenseKey = Current.LicenseKey, machineId = MachineIdentity.MachineId, machineName = MachineIdentity.MachineName, appVersion = _appVersion });
            }
            catch (Exception e) { AppPaths.Log("Deactivate failed: " + e.Message); }
        try { File.Delete(AppPaths.LicenseFile); } catch { }
        Set(new LicenseState { Status = LicenseStatus.NotActivated });
    }

    // ------------------------------------------------------------------ internals
    async Task<LicenseState> CallAsync(string action, object body)
    {
        try
        {
            var res = await Http.PostAsJsonAsync($"{_baseUrl}/api/pos/license/{action}", body);
            if (!res.IsSuccessStatusCode)
                return new LicenseState { Status = LicenseStatus.Invalid, Message = await ErrorAsync(res) };
            return Set(await AcceptAsync(res));
        }
        catch (Exception e)
        {
            AppPaths.Log($"License {action} failed: {e.Message}");
            return new LicenseState { Status = LicenseStatus.NotActivated, Message = "Couldn't reach the license server. Check the internet connection and try again." };
        }
    }

    async Task<LicenseState> AcceptAsync(HttpResponseMessage res)
    {
        var signed = await res.Content.ReadFromJsonAsync<SignedResponse>(Json) ?? throw new InvalidOperationException("Empty license response.");
        var stored = new StoredLicense(signed.Payload, signed.Signature, DateTime.UtcNow);
        var state = Evaluate(stored);
        if (state.Status != LicenseStatus.Invalid)
            File.WriteAllText(AppPaths.LicenseFile, JsonSerializer.Serialize(stored, Json));
        return state;
    }

    static StoredLicense? Load()
    {
        try { return File.Exists(AppPaths.LicenseFile) ? JsonSerializer.Deserialize<StoredLicense>(File.ReadAllText(AppPaths.LicenseFile), Json) : null; }
        catch { return null; }
    }

    LicenseState Evaluate(StoredLicense? stored)
    {
        if (stored == null) return new LicenseState { Status = LicenseStatus.NotActivated };
        var bytes = Convert.FromBase64String(stored.Payload);
        if (!VerifySignature(bytes, Convert.FromBase64String(stored.Signature)))
            return new LicenseState { Status = LicenseStatus.Invalid, Message = "The license file was changed or is damaged. Activate again." };

        var p = JsonSerializer.Deserialize<Payload>(bytes, Json)!;
        var now = DateTime.UtcNow;
        var baseState = new LicenseState
        {
            LicenseKey = p.LicenseKey, Edition = p.Edition, CustomerName = p.CustomerName,
            ExpiresUtc = p.ExpiresUtc, ValidateByUtc = p.ValidateByUtc, Status = LicenseStatus.Active
        };

        if (p.Product != Product) return Clone(baseState, LicenseStatus.Invalid, "This license is for a different product.");
        if (!string.Equals(p.MachineId, MachineIdentity.MachineId, StringComparison.OrdinalIgnoreCase))
            return Clone(baseState, LicenseStatus.Invalid, "This license was activated on a different computer.");
        // clock turned back to stretch a trial or the offline period
        if (now < stored.LastSeenUtc.AddHours(-2) || now < p.IssuedUtc.AddDays(-1))
            return Clone(baseState, LicenseStatus.NeedsCheckIn, "The computer's clock looks wrong. Connect to the internet once to continue.");
        if (p.ExpiresUtc is { } exp && now > exp)
            return Clone(baseState, LicenseStatus.Expired, p.Edition == "Trial" ? "Your free trial has ended." : $"Your subscription ended on {exp.ToLocalTime():MMMM d, yyyy}.");
        if (now > p.ValidateByUtc)
            return Clone(baseState, LicenseStatus.NeedsCheckIn, "Connect this register to the internet once so it can confirm the license.");

        // remember the latest time we've seen, for the clock check above
        if (now > stored.LastSeenUtc.AddHours(1))
            try { File.WriteAllText(AppPaths.LicenseFile, JsonSerializer.Serialize(stored with { LastSeenUtc = now }, Json)); } catch { }

        return Clone(baseState, p.Edition == "Trial" ? LicenseStatus.Trial : LicenseStatus.Active, "");
    }

    static LicenseState Clone(LicenseState s, LicenseStatus status, string message) => new()
    {
        Status = status, Message = message, Edition = s.Edition, LicenseKey = s.LicenseKey,
        CustomerName = s.CustomerName, ExpiresUtc = s.ExpiresUtc, ValidateByUtc = s.ValidateByUtc
    };

    /// <summary>Checks a signature made with the Citadel signing key (licenses and the update feed).</summary>
    public static bool VerifySignature(byte[] payload, byte[] signature)
    {
        var pem = PublicKeyPem();
        if (pem == null) { AppPaths.Log("licensing-public.pem is missing from the build."); return false; }
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(pem);
            return ecdsa.VerifyData(payload, signature, HashAlgorithmName.SHA256);
        }
        catch (Exception e) { AppPaths.Log("License signature check failed: " + e.Message); return false; }
    }

    /// <summary>Embedded resource: Licensing/licensing-public.pem (the public half of the Citadel signing key).</summary>
    static string? PublicKeyPem()
    {
        var asm = typeof(LicenseService).Assembly;
        var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("licensing-public.pem", StringComparison.OrdinalIgnoreCase));
        if (name == null) return null;
        using var s = asm.GetManifestResourceStream(name)!;
        var text = new StreamReader(s, Encoding.UTF8).ReadToEnd();
        return text.Contains("BEGIN PUBLIC KEY") ? text : null;
    }

    static async Task<string> ErrorAsync(HttpResponseMessage res)
    {
        try
        {
            var doc = await res.Content.ReadFromJsonAsync<JsonElement>();
            if (doc.TryGetProperty("error", out var e)) return e.GetString() ?? res.ReasonPhrase ?? "";
            if (doc.TryGetProperty("message", out var m)) return m.GetString() ?? res.ReasonPhrase ?? "";
        }
        catch { }
        return $"The license server said: {(int)res.StatusCode} {res.ReasonPhrase}";
    }

    LicenseState Set(LicenseState s)
    {
        Current = s;
        Changed?.Invoke(s);
        return s;
    }
}
