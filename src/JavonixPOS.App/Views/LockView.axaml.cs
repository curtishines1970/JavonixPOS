using Avalonia.Controls;
using Avalonia.Input;
using JavonixPOS.App.ViewModels;

namespace JavonixPOS.App.Views;

public partial class LockView : UserControl
{
    public LockView()
    {
        InitializeComponent();
        Focusable = true;
        AttachedToVisualTree += (_, _) => Focus();
    }

    // a physical keyboard or number pad works too
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (DataContext is not LockViewModel vm) return;
        if (e.Key is >= Key.D0 and <= Key.D9) vm.KeyCommand.Execute(((int)(e.Key - Key.D0)).ToString());
        else if (e.Key is >= Key.NumPad0 and <= Key.NumPad9) vm.KeyCommand.Execute(((int)(e.Key - Key.NumPad0)).ToString());
        else if (e.Key == Key.Back) vm.KeyCommand.Execute("back");
        else if (e.Key == Key.Enter) vm.EnterCommand.Execute(null);
        else { base.OnKeyDown(e); return; }
        e.Handled = true;
    }
}
