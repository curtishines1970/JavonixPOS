using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using JavonixPOS.App.ViewModels;

namespace JavonixPOS.App.Views;

public partial class SellView : UserControl
{
    // Keyboard-style barcode scanners "type" the code very fast and press Enter.
    // We catch that anywhere on the screen, unless the cashier is typing in a text box.
    readonly StringBuilder _scan = new();
    readonly Stopwatch _sinceLastKey = Stopwatch.StartNew();

    public SellView()
    {
        InitializeComponent();
        AddHandler(TextInputEvent, OnScanText, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnScanKey, RoutingStrategies.Tunnel);
    }

    SellViewModel? Vm => DataContext as SellViewModel;

    bool TypingInBox => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox;

    void OnScanText(object? sender, TextInputEventArgs e)
    {
        if (TypingInBox || string.IsNullOrEmpty(e.Text)) return;
        if (_sinceLastKey.ElapsedMilliseconds > 80) _scan.Clear();   // a person typing, not a scanner
        _scan.Append(e.Text);
        _sinceLastKey.Restart();
        e.Handled = true;
    }

    void OnScanKey(object? sender, KeyEventArgs e)
    {
        if (TypingInBox || e.Key != Key.Enter || _scan.Length < 3) return;
        var code = _scan.ToString();
        _scan.Clear();
        e.Handled = true;
        _ = Vm?.ScanAsync(code);
    }

    void CloseMenu(object? sender, PointerPressedEventArgs e)
    {
        if (Vm != null && ReferenceEquals(e.Source, sender)) Vm.IsMenuOpen = false;
    }
}
