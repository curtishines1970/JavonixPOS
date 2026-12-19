using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using JavonixPOS.Core.Models;
using JavonixPOS.Core.Services;
using JavonixPOS.Infrastructure.Data;
using JavonixPOS.Infrastructure.Hardware;
using JavonixPOS.Infrastructure.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace JavonixPOS.Infrastructure.Sync;

/// <summary>
/// Runs on the main register. A small HTTP API on the local network (port 47821 by default) plus the
/// UDP discovery responder. Other registers pull catalog changes and push their sales here.
/// </summary>
public sealed class MainServer(PosData data, StationConfig station, ReceiptPrinter printer, ReportService reports) : IAsyncDisposable
{
    WebApplication? _app;
    CancellationTokenSource? _cts;
    readonly ConcurrentDictionary<string, Guid> _tokens = new();   // token hash → station id
    readonly ConcurrentDictionary<string, (int Fails, DateTime Until)> _pairFailures = new();
    static readonly string AppVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0";

    public bool IsRunning => _app != null;
    public string? StartError { get; private set; }

    public async Task StartAsync()
    {
        if (_app != null) return;
        try
        {
            if (string.IsNullOrEmpty(station.JoinCode)) { station.JoinCode = NewJoinCode(); station.Save(); }

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.ListenAnyIP(station.ApiPort));
            var app = builder.Build();
            Map(app);
            await app.StartAsync();
            _app = app;

            _cts = new CancellationTokenSource();
            _ = Discovery.RespondAsync(station.DiscoveryPort, Describe, _cts.Token);
            StartError = null;
            AppPaths.Log($"Main register listening on port {station.ApiPort}");
        }
        catch (Exception e)
        {
            StartError = $"Couldn't open network port {station.ApiPort}: {e.Message}";
            AppPaths.Log(StartError);
        }
    }

    StoreAnnouncement Describe()
    {
        var store = data.GetStoreAsync().GetAwaiter().GetResult();
        return new StoreAnnouncement(station.StoreId, store.BusinessName, station.StationName, station.ApiPort, AppVersion);
    }

    public static string NewJoinCode() => RandomNumberGenerator.GetInt32(100000, 999999).ToString();

    public void RegenerateJoinCode() { station.JoinCode = NewJoinCode(); station.Save(); }

    // ------------------------------------------------------------------ endpoints
    void Map(WebApplication app)
    {
        app.MapGet("/api/hello", () => Results.Ok(Describe()));

        app.MapPost("/api/pair", async (PairRequest req, HttpContext http) =>
        {
            var ip = http.Connection.RemoteIpAddress?.ToString() ?? "?";
            if (_pairFailures.TryGetValue(ip, out var f) && f.Fails >= 5 && f.Until > DateTime.UtcNow)
                return Results.Json(new { error = "Too many wrong codes. Wait 10 minutes." }, statusCode: 429);
            if (req.JoinCode.Trim() != station.JoinCode)
            {
                _pairFailures[ip] = (f.Fails + 1, DateTime.UtcNow.AddMinutes(10));
                return Results.Json(new { error = "That join code isn't right. Check Settings → Network on the main register." }, statusCode: 403);
            }
            _pairFailures.TryRemove(ip, out _);

            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var result = await data.WriteAsync(async db =>
            {
                var s = await db.Stations.FirstOrDefaultAsync(x => x.MachineId == req.MachineId && !x.IsDeleted);
                if (s == null)
                {
                    var used = await db.Stations.Where(x => !x.IsDeleted).Select(x => x.Code).ToListAsync();
                    var code = Enumerable.Range('A', 26).Select(c => ((char)c).ToString()).First(c => !used.Contains(c) && c != station.StationCode);
                    s = new Station { MachineId = req.MachineId, Code = code };
                    db.Stations.Add(s);
                }
                s.Name = string.IsNullOrWhiteSpace(req.StationName) ? $"Register {s.Code}" : req.StationName.Trim();
                s.TokenHash = PinHasher.HashToken(token);
                s.LastSeenUtc = DateTime.UtcNow;
                s.LastAddress = ip;
                return s;
            });
            _tokens.Clear();
            var store = await data.GetStoreAsync();
            AppPaths.Log($"Register '{result.Name}' ({result.Code}) joined from {ip}");
            return Results.Ok(new PairResponse(station.StoreId, store.BusinessName, result.Id, result.Code, token));
        });

        var api = app.MapGroup("/api").AddEndpointFilter(async (ctx, next) =>
        {
            var id = await AuthenticateAsync(ctx.HttpContext);
            if (id == null) return Results.Json(new { error = "This register isn't paired with the main register." }, statusCode: 401);
            ctx.HttpContext.Items["station"] = id;
            return await next(ctx);
        });

        api.MapGet("/sync/pull", async (long since) => Results.Ok(await PullAsync(since)));

        api.MapPost("/sync/push", async (List<PushItem> items) =>
        {
            var accepted = new List<long>();
            var errors = new List<string>();
            foreach (var item in items.Take(200))
            {
                try { await ApplyAsync(item); accepted.Add(item.Id); }
                catch (Exception e)
                {
                    errors.Add($"{item.Kind} {item.Id}: {e.Message}");
                    AppPaths.Log($"Push item {item.Kind}/{item.TypeName} failed: {e}");
                }
            }
            return Results.Ok(new PushResponse(accepted, errors));
        });

        api.MapPost("/print", async (PrintRequest req) =>
        {
            try { await printer.SendAsync(Convert.FromBase64String(req.Base64)); return Results.Ok(); }
            catch (Exception e) { return Results.Json(new { error = e.Message }, statusCode: 502); }
        });

        api.MapGet("/reports/summary", async (DateTime from, DateTime to) => Results.Ok(await reports.SummaryAsync(from, to)));
    }

    async Task<Guid?> AuthenticateAsync(HttpContext http)
    {
        var token = http.Request.Headers["X-Station-Token"].ToString();
        if (token.Length < 32) return null;
        var hash = PinHasher.HashToken(token);
        if (!_tokens.TryGetValue(hash, out var id))
        {
            var s = await data.ReadAsync(db => db.Stations.AsNoTracking().FirstOrDefaultAsync(x => x.TokenHash == hash && !x.IsDeleted));
            if (s == null) return null;
            _tokens[hash] = id = s.Id;
        }
        // note who is online (without bumping versions on every request)
        var ip = http.Connection.RemoteIpAddress?.ToString() ?? "";
        _ = Task.Run(async () =>
        {
            try
            {
                await using var db = data.Open();
                db.ApplyingRemoteChanges = true;
                await db.Stations.Where(x => x.Id == id).ExecuteUpdateAsync(u => u
                    .SetProperty(x => x.LastSeenUtc, DateTime.UtcNow).SetProperty(x => x.LastAddress, ip));
            }
            catch { }
        });
        return id;
    }

    // ------------------------------------------------------------------ pull
    async Task<PullResponse> PullAsync(long since)
    {
        const int Page = 500;
        return await data.ReadAsync(async db =>
        {
            var current = (await db.SyncStates.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SyncKeys.StoreVersion))?.Value ?? 0;
            var rows = new List<(long Version, SyncItem Item)>();

            async Task Add<T>(IQueryable<T> q) where T : class, ISyncEntity
            {
                foreach (var e in await q.AsNoTracking().Where(x => x.Version > since).OrderBy(x => x.Version).Take(Page).ToListAsync())
                {
                    if (e is Station st) st.TokenHash = "";          // tokens never leave the main register
                    rows.Add((e.Version, new SyncItem(typeof(T).Name, JsonSerializer.Serialize(e))));
                }
            }

            await Add(db.Store); await Add(db.TaxRates); await Add(db.Categories); await Add(db.Products);
            await Add(db.Modifiers); await Add(db.Promotions); await Add(db.Customers); await Add(db.Employees); await Add(db.Stations);

            var page = rows.OrderBy(r => r.Version).Take(Page).ToList();
            bool more = rows.Count > Page;
            var upTo = more ? page[^1].Version : current;
            return new PullResponse(upTo, more, page.Select(r => r.Item).ToList());
        });
    }

    // ------------------------------------------------------------------ push
    async Task ApplyAsync(PushItem item)
    {
        await data.WriteAsync(async db =>
        {
            switch (item.Kind)
            {
                case "sale":
                    var sale = JsonSerializer.Deserialize<Sale>(item.Json)!;
                    sale.SyncedUtc = DateTime.UtcNow;
                    await SaleService.ApplySaleAsync(db, sale, isNew: false);
                    break;
                case "refund":
                    var r = JsonSerializer.Deserialize<SaleService.RefundMessage>(item.Json)!;
                    await SaleService.ApplyRefundAsync(db, r.SaleId, r.Restock, SaleStatus.Refunded, r.EmployeeName);
                    break;
                case "adjust":
                    await SaleService.ApplyAdjustmentAsync(db, JsonSerializer.Deserialize<InventoryAdjustment>(item.Json)!);
                    break;
                case "upsert":
                    await UpsertAsync(db, item.TypeName, item.Json);
                    break;
            }
        });
    }

    static Task UpsertAsync(PosDbContext db, string type, string json) => type switch
    {
        nameof(StoreProfile) => Upsert<StoreProfile>(db, json),
        nameof(TaxRate) => Upsert<TaxRate>(db, json),
        nameof(Category) => Upsert<Category>(db, json),
        // stock and points only change through sales/adjustments, so an edit never overwrites them
        nameof(Product) => Upsert<Product>(db, json, (incoming, existing) => incoming.QuantityOnHand = existing.QuantityOnHand),
        nameof(ProductModifier) => Upsert<ProductModifier>(db, json),
        nameof(Promotion) => Upsert<Promotion>(db, json, (incoming, existing) => incoming.Uses = existing.Uses),
        nameof(Customer) => Upsert<Customer>(db, json, (incoming, existing) => { incoming.Points = existing.Points; incoming.LifetimeSpend = existing.LifetimeSpend; }),
        nameof(Employee) => Upsert<Employee>(db, json),
        _ => Task.CompletedTask      // stations are managed only on the main register
    };

    static async Task Upsert<T>(PosDbContext db, string json, Action<T, T>? preserve = null) where T : class, ISyncEntity
    {
        var incoming = JsonSerializer.Deserialize<T>(json)!;
        var existing = await db.Set<T>().FindAsync(incoming.Id);
        if (existing == null)
        {
            if (incoming is Product p) p.QuantityOnHand = 0;     // stock for new items arrives as an adjustment
            db.Set<T>().Add(incoming);
            return;
        }
        if (existing.UpdatedUtc > incoming.UpdatedUtc) return;  // a newer edit already won
        preserve?.Invoke(incoming, existing);
        db.Entry(existing).CurrentValues.SetValues(incoming);
    }

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();
        if (_app != null) { await _app.StopAsync(); await _app.DisposeAsync(); }
        _app = null;
    }
}
