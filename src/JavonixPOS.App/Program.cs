using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // US store software: money and dates in US format regardless of the PC's region settings
        var us = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = us;
        CultureInfo.DefaultThreadCurrentUICulture = us;

        // The installer runs "JavonixPOS.exe --init-db" so the local database exists before first launch.
        if (args.Contains("--init-db"))
        {
            JavonixPOS.Infrastructure.Data.Db.EnsureCreated();
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => AppPaths.Log("CRASH: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => { AppPaths.Log("Background error: " + e.Exception); e.SetObserved(); };

        // Single instance per computer: two copies would fight over the cash drawer and the network port.
        using var mutex = new Mutex(true, "Global\\JavonixPOS.SingleInstance", out bool first);
        if (!first) return;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Manrope (SIL Open Font License) is bundled so every register looks the same on any OS
            .ConfigureFonts(fonts => fonts.AddFontCollection(
                new EmbeddedFontCollection(new Uri("fonts:Manrope"), new Uri("avares://JavonixPOS/Assets/Fonts"))))
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Manrope#Manrope" })
            .LogToTrace();
}
