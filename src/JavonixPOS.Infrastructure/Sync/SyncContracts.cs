using System.Text.Json;
using JavonixPOS.Core.Models;

namespace JavonixPOS.Infrastructure.Sync;

public sealed record StoreAnnouncement(Guid StoreId, string StoreName, string StationName, int ApiPort, string AppVersion);
public sealed record FoundMain(string Address, StoreAnnouncement Info)
{
    public string Display => $"{Info.StoreName} — {Info.StationName} ({Address})";
}

public sealed record PairRequest(string JoinCode, string MachineId, string StationName);
public sealed record PairResponse(Guid StoreId, string StoreName, Guid StationId, string StationCode, string Token);

public sealed record SyncItem(string Type, string Json);
public sealed record PullResponse(long ServerVersion, bool More, List<SyncItem> Items);

public sealed record PushItem(long Id, string Kind, string TypeName, string Json);
public sealed record PushResponse(List<long> Accepted, List<string> Errors);

public sealed record PrintRequest(string Base64);

public static class SyncTypes
{
    /// <summary>The shared record types, in the order they should be applied (parents first).</summary>
    public static readonly string[] Ordered =
    [
        nameof(StoreProfile), nameof(TaxRate), nameof(Category), nameof(Product), nameof(ProductModifier),
        nameof(Promotion), nameof(Customer), nameof(Employee), nameof(Station)
    ];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}

public enum SyncHealth { Standalone, Online, Offline, Connecting }

public sealed class SyncStatus
{
    public SyncHealth Health { get; init; }
    public DateTime? LastSyncUtc { get; init; }
    public int Pending { get; init; }
    public string Message { get; init; } = "";
}
