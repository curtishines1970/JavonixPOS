using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.Infrastructure.Sync;

/// <summary>
/// Finding the main register on a plain switch, with no server and no setup:
/// a joined register broadcasts a probe on UDP; the main register answers with its store name and API port.
/// </summary>
public static class Discovery
{
    const string Probe = "JAVONIXPOS/DISCOVER/1";

    public static async Task<List<FoundMain>> FindAsync(int discoveryPort, TimeSpan wait, CancellationToken ct = default)
    {
        var found = new Dictionary<string, FoundMain>();
        using var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        var probe = Encoding.UTF8.GetBytes(Probe);

        foreach (var target in BroadcastAddresses())
        {
            try { await udp.SendAsync(probe, probe.Length, new IPEndPoint(target, discoveryPort)); }
            catch (Exception e) { AppPaths.Log($"Discovery send to {target} failed: {e.Message}"); }
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(wait);
        try
        {
            while (!timeout.IsCancellationRequested)
            {
                var result = await udp.ReceiveAsync(timeout.Token);
                try
                {
                    var info = JsonSerializer.Deserialize<StoreAnnouncement>(Encoding.UTF8.GetString(result.Buffer), SyncTypes.Json);
                    if (info == null) continue;
                    var address = $"{result.RemoteEndPoint.Address}:{info.ApiPort}";
                    found[address] = new FoundMain(address, info);
                }
                catch { /* not ours */ }
            }
        }
        catch (OperationCanceledException) { }
        return found.Values.OrderBy(f => f.Info.StoreName).ToList();
    }

    /// <summary>255.255.255.255 plus each network card's own broadcast address (Windows only sends the former out of one card).</summary>
    static IEnumerable<IPAddress> BroadcastAddresses()
    {
        yield return IPAddress.Broadcast;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var ua in nic.GetIPProperties().UnicastAddresses)
            {
                if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                var ip = ua.Address.GetAddressBytes();
                var mask = ua.IPv4Mask.GetAddressBytes();
                var bc = new byte[4];
                for (int i = 0; i < 4; i++) bc[i] = (byte)(ip[i] | ~mask[i]);
                yield return new IPAddress(bc);
            }
        }
    }

    /// <summary>Runs on the main register: answers probes until cancelled.</summary>
    public static async Task RespondAsync(int discoveryPort, Func<StoreAnnouncement> describe, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var udp = new UdpClient();
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, discoveryPort));
                while (!ct.IsCancellationRequested)
                {
                    var r = await udp.ReceiveAsync(ct);
                    if (Encoding.UTF8.GetString(r.Buffer) != Probe) continue;
                    var reply = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(describe(), SyncTypes.Json));
                    await udp.SendAsync(reply, reply.Length, r.RemoteEndPoint);
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                AppPaths.Log("Discovery responder: " + e.Message);
                try { await Task.Delay(5000, ct); } catch { return; }
            }
        }
    }

    /// <summary>This computer's LAN addresses, shown on the main register so others can type it in if broadcast is blocked.</summary>
    public static List<string> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
            .Select(a => a.Address.ToString()).Distinct().ToList();
}
