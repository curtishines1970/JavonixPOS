using System.IO.Ports;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.Infrastructure.Hardware;

/// <summary>
/// For scanners set to serial/virtual-COM mode. (Most USB scanners act as a keyboard instead;
/// the sell screen catches those without any setup.)
/// </summary>
public sealed class SerialScanner : IDisposable
{
    SerialPort? _port;
    readonly System.Text.StringBuilder _buffer = new();
    public event Action<string>? Scanned;

    public void Start(string portName)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(portName)) return;
        try
        {
            _port = new SerialPort(portName, 9600) { NewLine = "\r", ReadTimeout = SerialPort.InfiniteTimeout };
            _port.DataReceived += (_, _) =>
            {
                try
                {
                    // a scan can arrive in several pieces; emit it when the scanner sends Enter
                    foreach (var ch in _port.ReadExisting())
                    {
                        if (ch is '\r' or '\n')
                        {
                            var code = _buffer.ToString().Trim();
                            _buffer.Clear();
                            if (code.Length > 0) Scanned?.Invoke(code);
                        }
                        else _buffer.Append(ch);
                    }
                }
                catch (Exception e) { AppPaths.Log("Scanner read: " + e.Message); }
            };
            _port.Open();
        }
        catch (Exception e) { AppPaths.Log($"Scanner on {portName} could not start: {e.Message}"); }
    }

    public void Stop()
    {
        try { _port?.Close(); _port?.Dispose(); } catch { }
        _port = null;
    }

    public void Dispose() => Stop();
}
