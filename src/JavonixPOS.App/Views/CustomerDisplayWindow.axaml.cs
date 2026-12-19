using Avalonia.Controls;
using JavonixPOS.App.ViewModels;

namespace JavonixPOS.App.Views;

public partial class CustomerDisplayWindow : Window
{
    public CustomerDisplayWindow()
    {
        InitializeComponent();
        DataContext = CustomerDisplay.Model;
    }
}
