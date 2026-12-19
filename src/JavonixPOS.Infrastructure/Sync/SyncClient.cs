using System.Net.Http.Json;
using System.Text.Json;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Data;
using JavonixPOS.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;

namespace JavonixPOS.Infrastructure.Sync;

/// <summary>
/// Runs on a joined register. Every few seconds: send waiting sales/edits to the main register, then pull
/// whatever changed there. If the main register is unreachable the register keeps selling from its own
/// copy and catches up automatically. If the main register's address changed (DHCP), it is found again by broadcast.
/// </summary>
public sealed class SyncClient(PosData data, StationConfig station) : IDisposable
{
    HttpClient? _http;
    CancellationTokenSource? _cts;
    int _failures;

    public SyncStatus Status { get; private set; } = new() { Health = SyncHealth.Connecting };
    public event Action<SyncStatus>? StatusChanged;

    // ------------------------------------------------------------------ pairing (setup wizard)
    public static async Task<PairResponse> PairAsync(string address, string joinCode, string stationName)
    {
        using var http = new HttpClient { BaseAddress = new Uri($"http://{address}/"), Timeout = TimeSpan.FromSeconds(10) };
        var res = await http.PostAsJsonAsync("api/pair", new PairRequest(joinCode, MachineIdentity.MachineId, stationName));
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync();
            try { throw new InvalidOperationException(JsonDocument.Parse(body).RootElement.GetProperty("error").GetString()); }
            catch (KeyNotFoundException) { throw new InvalidOperationException($"The main register answered {(int)res.StatusCode}."); }
            catch (JsonException) { throw new InvalidOperationException($"The main register answered {(int)res.StatusCode}."); }
        }
        return (await res.Content.ReadFromJsonAsync<PairResponse>())!;
    }

    public static async Task<StoreAnnouncement?> HelloAsync(string address)
    {
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://{address}/"), Timeout = TimeSpan.FromSeconds(4) };
            return await http.GetFromJsonAsync<StoreAnnouncement>("api/hello");
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ loop
    public void Start()
    {
        _cts = new CancellationTokenSource();
        Rebuild();
        _ = Task.Run(() => LoopAsync(_cts.Token));
    }

    void Rebuild()
    {
        _http?.Dispose();
        _http = new HttpClient { BaseAddress = new Uri($"http://{station.MainAddress}/"), Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.Add("X-Station-Token", SecretProtector.Unprotect(station.StationToken));
    }

    /// <summary>Ask for an immediate sync (after a sale, so the main register's stock updates right away).</summary>
    public void Nudge() { try { if (_nudge.CurrentCount == 0) _nudge.Release(); } catch (SemaphoreFullException) { } }
    readonly SemaphoreSlim _nudge = new(0, 1);

    async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await PushAsync(ct);
                var changed = await PullAsync(ct);
                _failures = 0;
                await SetStatusAsync(SyncHealth.Online, "Connected to the main register");
                if (changed) data.RaiseChanged();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                _failures++;
                await SetStatusAsync(SyncHealth.Offline, "Main register not reachable — selling offline. Sales will send automatically.");
                if (_failures == 1) AppPaths.Log("Sync: " + e.Message);
                if (_failures % 5 == 0) await TryRediscoverAsync(ct);
            }
            try { await _nudge.WaitAsync(TimeSpan.FromSeconds(_failures == 0 ? 4 : 10), ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    async Task PushAsync(CancellationToken ct)
    {
        while (true)
        {
            var batch = await data.ReadAsync(db => db.Outbox.AsNoTracking().Where(o => o.Attempts < 20).OrderBy(o => o.Id).Take(50).ToListAsync());
            if (batch.Count == 0) return;
            var res = await _http!.PostAsJsonAsync("api/sync/push", batch.Select(b => new PushItem(b.Id, b.Kind, b.TypeName, b.Json)).ToList(), ct);
            res.EnsureSuccessStatusCode();
            var result = (await res.Content.ReadFromJsonAsync<PushResponse>(ct))!;
            var batchIds = batch.Select(b => b.Id).ToList();
            await data.WriteAsync(async db =>
            {
                var ids = result.Accepted;
                await db.Outbox.Where(o => ids.Contains(o.Id)).ExecuteDeleteAsync();
                // mark synced sales
                var saleIds = batch.Where(b => b.Kind == "sale" && ids.Contains(b.Id))
                    .Select(b => JsonSerializer.Deserialize<Sale>(b.Json)!.Id).ToList();
                foreach (var s in await db.Sales.Where(s => saleIds.Contains(s.Id)).ToListAsync()) s.SyncedUtc = DateTime.UtcNow;
                foreach (var failed in await db.Outbox.Where(o => !ids.Contains(o.Id) && batchIds.Contains(o.Id)).ToListAsync())
                {
                    failed.Attempts++;
                    failed.LastError = string.Join("; ", result.Errors).Length > 500 ? string.Join("; ", result.Errors)[..500] : string.Join("; ", result.Errors);
                }
            }, notify: false);
            if (result.Accepted.Count < batch.Count) return;   // don't spin on items the main register rejects
        }
    }

    async Task<bool> PullAsync(CancellationToken ct)
    {
        bool any = false;
        while (true)
        {
            var since = await data.ReadAsync(async db => (await db.SyncStates.FindAsync(SyncKeys.PulledVersion))?.Value ?? 0);
            var page = (await _http!.GetFromJsonAsync<PullResponse>($"api/sync/pull?since={since}", ct))!;
            if (page.Items.Count > 0 || page.ServerVersion != since)
            {
                await data.WriteAsync(async db =>
                {
                    db.ApplyingRemoteChanges = true;
                    foreach (var item in page.Items) await ApplyAsync(db, item);
                    var state = await db.SyncStates.FindAsync(SyncKeys.PulledVersion);
                    if (state == null) db.SyncStates.Add(new SyncState { Key = SyncKeys.PulledVersion, Value = page.ServerVersion });
                    else state.Value = page.ServerVersion;
                }, notify: false);
                any |= page.Items.Count > 0;
            }
            if (!page.More) return any;
        }
    }

    static Task ApplyAsync(PosDbContext db, SyncItem item) => item.Type switch
    {
        nameof(StoreProfile) => Put<StoreProfile>(db, item.Json),
        nameof(TaxRate) => Put<TaxRate>(db, item.Json),
        nameof(Category) => Put<Category>(db, item.Json),
        nameof(Product) => Put<Product>(db, item.Json),
        nameof(ProductModifier) => Put<ProductModifier>(db, item.Json),
        nameof(Promotion) => Put<Promotion>(db, item.Json),
        nameof(Customer) => Put<Customer>(db, item.Json),
        nameof(Employee) => Put<Employee>(db, item.Json),
        nameof(Station) => Put<Station>(db, item.Json),
        _ => Task.CompletedTask
    };

    static async Task Put<T>(PosDbContext db, string json) where T : class, ISyncEntity
    {
        var incoming = JsonSerializer.Deserialize<T>(json)!;
        var existing = await db.Set<T>().FindAsync(incoming.Id);
        if (existing == null) db.Set<T>().Add(incoming);
        else db.Entry(existing).CurrentValues.SetValues(incoming);   // the main register is the source of truth
    }

    async Task TryRediscoverAsync(CancellationToken ct)
    {
        var found = await Discovery.FindAsync(station.DiscoveryPort, TimeSpan.FromSeconds(2), ct);
        var mine = found.FirstOrDefault(f => f.Info.StoreId == station.StoreId);
        if (mine != null && mine.Address != station.MainAddress)
        {
            AppPaths.Log($"Main register moved: {station.MainAddress} → {mine.Address}");
            station.MainAddress = mine.Address;
            station.Save();
            Rebuild();
        }
    }

    async Task SetStatusAsync(SyncHealth health, string message)
    {
        var pending = await data.ReadAsync(db => db.Outbox.CountAsync());
        Status = new SyncStatus { Health = health, Message = message, Pending = pending, LastSyncUtc = health == SyncHealth.Online ? DateTime.UtcNow : Status.LastSyncUtc };
        StatusChanged?.Invoke(Status);
    }

    // ------------------------------------------------------------------ services the main register offers
    public async Task PrintViaMainAsync(byte[] escpos)
    {
        var res = await _http!.PostAsJsonAsync("api/print", new PrintRequest(Convert.ToBase64String(escpos)));
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException("The main register couldn't print: " + await res.Content.ReadAsStringAsync());
    }

    public async Task<SalesSummary?> StoreSummaryAsync(DateTime fromLocal, DateTime toLocal)
    {
        try { return await _http!.GetFromJsonAsync<SalesSummary>($"api/reports/summary?from={Uri.EscapeDataString(fromLocal.ToString("o"))}&to={Uri.EscapeDataString(toLocal.ToString("o"))}"); }
        catch { return null; }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _http?.Dispose();
    }
}
