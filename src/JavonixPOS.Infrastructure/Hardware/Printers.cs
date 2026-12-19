using System.Diagnostics;
using System.IO.Ports;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.Infrastructure.Hardware;

/// <summary>Sends raw ESC/POS bytes to the receipt printer chosen in Hardware settings.</summary>
public sealed class ReceiptPrinter(StationConfig station, Func<byte[], Task>? viaMain = null)
{
    public bool IsConfigured => station.Printer != PrinterKind.None;

    public async Task SendAsync(byte[] data)
    {
        switch (station.Printer)
        {
            case PrinterKind.None: return;
            case PrinterKind.Network: await NetworkAsync(station.PrinterAddress, data); break;
            case PrinterKind.WindowsPrinter: await Task.Run(() => WindowsRaw.Send(station.PrinterName, data)); break;
            case PrinterKind.Serial: await Task.Run(() => SerialSend(station.PrinterSerialPort, station.PrinterBaud, data)); break;
            case PrinterKind.SystemQueue: await SystemQueueAsync(station.PrinterName, data); break;
            case PrinterKind.ViaMainRegister:
                if (viaMain == null) throw new InvalidOperationException("This register isn't connected to a main register.");
                await viaMain(data);
                break;
        }
    }

    public Task OpenDrawerAsync()
    {
        if (station.Drawer == DrawerKind.ThroughPrinter) return SendAsync(new EscPosBuilder().Init().KickDrawer().ToArray());
        if (station.Drawer == DrawerKind.Serial && station.DrawerSerialPort.Length > 0)
            return Task.Run(() =>
            {
                // most serial drawer interfaces fire on any data or a DTR pulse
                using var port = new SerialPort(station.DrawerSerialPort, 9600) { DtrEnable = true, WriteTimeout = 2000 };
                port.Open();
                port.Write(new byte[] { 0x07 }, 0, 1);
                Thread.Sleep(100);
                port.DtrEnable = false;
            });
        return Task.CompletedTask;
    }

    public Task TestAsync(string storeName) => SendAsync(new EscPosBuilder().Init()
        .Align(Core.Services.ReceiptAlign.Center).Bold(true).Large(true).Line("JavonixPOS").Large(false).Bold(false)
        .Line("Printer test").Line(storeName).Line(DateTime.Now.ToString("g"))
        .Line(new string('-', station.CharsPerLine)).Line("If you can read this, you're all set.")
        .Feed(4).Cut().ToArray());

    static async Task NetworkAsync(string address, byte[] data)
    {
        var host = address;
        int port = 9100;
        var colon = address.LastIndexOf(':');
        if (colon > 0 && int.TryParse(address[(colon + 1)..], out var p)) { host = address[..colon]; port = p; }
        using var client = new TcpClient();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await client.ConnectAsync(host, port, cts.Token);
        await using var s = client.GetStream();
        await s.WriteAsync(data, cts.Token);
        await s.FlushAsync(cts.Token);
    }

    static void SerialSend(string portName, int baud, byte[] data)
    {
        using var port = new SerialPort(portName, baud) { WriteTimeout = 5000, Handshake = Handshake.RequestToSend };
        port.Open();
        port.Write(data, 0, data.Length);
    }

    static async Task SystemQueueAsync(string queue, byte[] data)
    {
        var tmp = Path.GetTempFileName();
        await File.WriteAllBytesAsync(tmp, data);
        try
        {
            var psi = new ProcessStartInfo("lp", $"-d \"{queue}\" -o raw \"{tmp}\"") { UseShellExecute = false, RedirectStandardError = true };
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Could not start lp.");
            await proc.WaitForExitAsync();
            if (proc.ExitCode != 0) throw new InvalidOperationException(await proc.StandardError.ReadToEndAsync());
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    /// <summary>Printers and ports the setup screens can offer.</summary>
    public static List<string> InstalledPrinters()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return WindowsRaw.List();
            var psi = new ProcessStartInfo("lpstat", "-a") { RedirectStandardOutput = true, UseShellExecute = false };
            using var p = Process.Start(psi);
            var output = p?.StandardOutput.ReadToEnd() ?? "";
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ')[0]).ToList();
        }
        catch { return new(); }
    }

    public static string[] SerialPorts()
    {
        try { return SerialPort.GetPortNames().OrderBy(p => p).ToArray(); } catch { return []; }
    }
}

/// <summary>Raw printing through the Windows spooler (USB receipt printers installed with the maker's driver or "Generic / Text Only").</summary>
static class WindowsRaw
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    sealed class DOCINFO
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string pDocName = "JavonixPOS receipt";
        [MarshalAs(UnmanagedType.LPWStr)] public string? pOutputFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string pDataType = "RAW";
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool OpenPrinter(string name, out IntPtr h, IntPtr defaults);
    [DllImport("winspool.drv", SetLastError = true)] static extern bool ClosePrinter(IntPtr h);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)] static extern int StartDocPrinter(IntPtr h, int level, [In] DOCINFO di);
    [DllImport("winspool.drv", SetLastError = true)] static extern bool EndDocPrinter(IntPtr h);
    [DllImport("winspool.drv", SetLastError = true)] static extern bool StartPagePrinter(IntPtr h);
    [DllImport("winspool.drv", SetLastError = true)] static extern bool EndPagePrinter(IntPtr h);
    [DllImport("winspool.drv", SetLastError = true)] static extern bool WritePrinter(IntPtr h, byte[] buf, int count, out int written);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool EnumPrinters(int flags, string? name, int level, IntPtr buf, int cbBuf, out int needed, out int returned);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PRINTER_INFO_4 { public IntPtr pPrinterName; public IntPtr pServerName; public int Attributes; }

    public static void Send(string printer, byte[] data)
    {
        if (!OpenPrinter(printer, out var h, IntPtr.Zero)) throw new InvalidOperationException($"Printer \"{printer}\" was not found (error {Marshal.GetLastWin32Error()}).");
        try
        {
            if (StartDocPrinter(h, 1, new DOCINFO()) == 0) throw new InvalidOperationException($"Could not start a print job (error {Marshal.GetLastWin32Error()}).");
            try
            {
                StartPagePrinter(h);
                if (!WritePrinter(h, data, data.Length, out _)) throw new InvalidOperationException($"Printing failed (error {Marshal.GetLastWin32Error()}).");
                EndPagePrinter(h);
            }
            finally { EndDocPrinter(h); }
        }
        finally { ClosePrinter(h); }
    }

    public static List<string> List()
    {
        const int PRINTER_ENUM_LOCAL = 2, PRINTER_ENUM_CONNECTIONS = 4;
        int flags = PRINTER_ENUM_LOCAL | PRINTER_ENUM_CONNECTIONS;
        EnumPrinters(flags, null, 4, IntPtr.Zero, 0, out var needed, out _);
        if (needed <= 0) return new();
        var buf = Marshal.AllocHGlobal(needed);
        try
        {
            if (!EnumPrinters(flags, null, 4, buf, needed, out _, out var count)) return new();
            var size = Marshal.SizeOf<PRINTER_INFO_4>();
            var names = new List<string>();
            for (int i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<PRINTER_INFO_4>(buf + i * size);
                if (Marshal.PtrToStringUni(info.pPrinterName) is { } n) names.Add(n);
            }
            return names;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }
}
