using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using JavonixPOS.Core.Models;

namespace JavonixPOS.App.Services;

/// <summary>Applies the store's colors and light/dark choice to the whole app, live.</summary>
public static class ThemeService
{
    public static void Apply(StoreProfile store)
    {
        var app = Application.Current;
        if (app == null) return;
        var brand = Parse(store.PrimaryColor, Color.Parse("#1F4D3A"));
        var accent = Parse(store.AccentColor, Color.Parse("#E8A33D"));
        bool dark = store.Theme == ThemeMode.Dark;

        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var r = app.Resources;
        r["BrandBrush"] = new SolidColorBrush(brand);
        r["OnBrandBrush"] = new SolidColorBrush(ReadableOn(brand));
        r["BrandSoftBrush"] = new SolidColorBrush(Mix(brand, dark ? Color.Parse("#1E1D1B") : Colors.White, dark ? 0.72 : 0.86));
        r["AccentBrush"] = new SolidColorBrush(accent);
        r["AccentSoftBrush"] = new SolidColorBrush(Color.FromArgb(40, accent.R, accent.G, accent.B));
        r["BrandGradientBrush"] = Gradient(Lighten(brand, 0.10), Darken(brand, 0.22));
        r["BrandGlowBrush"] = new SolidColorBrush(Color.FromArgb(56, brand.R, brand.G, brand.B));
        // the hero panels (lock screen, setup) get a deeper, richer version of the brand color
        r["HeroBrush"] = Gradient(Darken(brand, 0.05), Darken(brand, 0.45));

        if (dark)
        {
            r["CanvasBrush"] = new SolidColorBrush(Color.Parse("#141413"));
            r["SurfaceBrush"] = new SolidColorBrush(Color.Parse("#1E1D1B"));
            r["SunkenBrush"] = new SolidColorBrush(Color.Parse("#2A2926"));
            r["LineBrush"] = new SolidColorBrush(Color.Parse("#3A3834"));
            r["InkBrush"] = new SolidColorBrush(Color.Parse("#F2EFE8"));
            r["MutedBrush"] = new SolidColorBrush(Color.Parse("#A29D93"));
        }
        else
        {
            r["CanvasBrush"] = new SolidColorBrush(Color.Parse("#F3F1EC"));
            r["SurfaceBrush"] = new SolidColorBrush(Color.Parse("#FFFFFF"));
            r["SunkenBrush"] = new SolidColorBrush(Color.Parse("#ECE9E2"));
            r["LineBrush"] = new SolidColorBrush(Color.Parse("#DDD8CE"));
            r["InkBrush"] = new SolidColorBrush(Color.Parse("#1C1B19"));
            r["MutedBrush"] = new SolidColorBrush(Color.Parse("#6B675F"));
        }
    }

    public static Color Parse(string? hex, Color fallback) =>
        !string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var c) ? c : fallback;

    public static IBrush BrushFrom(string? hex, string fallback = "#4A4A4A") => new SolidColorBrush(Parse(hex, Color.Parse(fallback)));

    /// <summary>White or near-black text, whichever is easier to read on the color.</summary>
    public static Color ReadableOn(Color c)
    {
        double L(double v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        var lum = 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
        return lum > 0.45 ? Color.Parse("#1C1B19") : Colors.White;
    }

    public static Color Darken(Color c, double t) => Mix(c, Colors.Black, t);
    public static Color Lighten(Color c, double t) => Mix(c, Colors.White, t);

    /// <summary>Top-left to bottom-right gradient used on buttons, tiles and hero panels.</summary>
    public static LinearGradientBrush Gradient(Color from, Color to) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(from, 0), new GradientStop(to, 1) }
    };

    /// <summary>A product button's face: the item/category color as a soft diagonal gradient.</summary>
    public static IBrush TileBrush(string? hex)
    {
        var c = Parse(hex, Color.Parse("#4A4A4A"));
        return Gradient(Lighten(c, 0.06), Darken(c, 0.18));
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>Hand-picked swatches (owners can also type any hex value).</summary>
    public static readonly string[] Swatches =
    [
        "#1F4D3A", "#2F6F4E", "#0F5257", "#2E5E8C", "#1E3A5F", "#3D3B8E", "#6B4C8A", "#8C2F39",
        "#B3412E", "#C9622B", "#C08A1E", "#E8A33D", "#5B6B2E", "#8A5A3C", "#4A4A4A", "#1C1B19"
    ];
}
