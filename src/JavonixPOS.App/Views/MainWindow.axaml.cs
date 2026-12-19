using Avalonia;
using Avalonia.Controls;
using JavonixPOS.App.Services;

namespace JavonixPOS.App.Views;

public partial class MainWindow : Window
{
    CustomerDisplayWindow? _customerWindow;

    public MainWindow()
    {
        InitializeComponent();
        if (AppServices.Station.Fullscreen) WindowState = WindowState.FullScreen;
        Opened += (_, _) => OpenCustomerDisplay();
        Closed += (_, _) => _customerWindow?.Close();
    }

    /// <summary>Shows the customer-facing screen on the second monitor, if the register has one.</summary>
    public void OpenCustomerDisplay()
    {
        if (!AppServices.Station.CustomerDisplay || _customerWindow != null) return;
        var screens = Screens.All;
        var mine = Screens.ScreenFromVisual(this);
        var other = screens.FirstOrDefault(s => !Equals(s, mine));
        if (other == null) return;

        _customerWindow = new CustomerDisplayWindow
        {
            Position = other.WorkingArea.Position,
            Width = other.WorkingArea.Width / other.Scaling,
            Height = other.WorkingArea.Height / other.Scaling
        };
        _customerWindow.Show();
        _customerWindow.WindowState = WindowState.FullScreen;
    }
}
