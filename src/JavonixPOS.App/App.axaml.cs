using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using JavonixPOS.App.Services;
using JavonixPOS.App.ViewModels;
using JavonixPOS.App.Views;

namespace JavonixPOS.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            AppServices.Init();
            var shell = new ShellViewModel();
            var window = new MainWindow { DataContext = shell };
            desktop.MainWindow = window;
            DialogService.Root = window;
            desktop.ShutdownRequested += async (_, _) => await AppServices.ShutdownAsync();
            _ = shell.StartAsync();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
