using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using JavonixPOS.Infrastructure.Hardware;

namespace JavonixPOS.App.Services;

public static class ImageTools
{
    public static Bitmap? ToBitmap(byte[]? png)
    {
        if (png == null || png.Length == 0) return null;
        try { using var ms = new MemoryStream(png); return new Bitmap(ms); }
        catch { return null; }
    }

    /// <summary>Loads any picture file, shrinks it to fit maxSize, and stores it as PNG.</summary>
    public static byte[] LoadAndShrink(Stream file, int maxSize)
    {
        using var original = new Bitmap(file);
        var scale = Math.Min(1.0, maxSize / (double)Math.Max(original.PixelSize.Width, original.PixelSize.Height));
        var size = new PixelSize(Math.Max(1, (int)(original.PixelSize.Width * scale)), Math.Max(1, (int)(original.PixelSize.Height * scale)));
        using var resized = original.CreateScaledBitmap(size, BitmapInterpolationMode.HighQuality);
        using var ms = new MemoryStream();
        resized.Save(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Turns the store logo into a 1-bit image for the receipt printer (max 384 dots wide ≈ 48 mm),
    /// treating transparent areas as paper.
    /// </summary>
    public static MonoImage? ToMono(byte[]? png, int maxWidth = 384, int maxHeight = 160)
    {
        if (png == null) return null;
        try
        {
            using var src = ToBitmap(png);
            if (src == null) return null;
            var scale = Math.Min(Math.Min(1.0, maxWidth / (double)src.PixelSize.Width), maxHeight / (double)src.PixelSize.Height);
            var size = new PixelSize(Math.Max(8, (int)(src.PixelSize.Width * scale)), Math.Max(1, (int)(src.PixelSize.Height * scale)));
            using var bmp = src.CreateScaledBitmap(size, BitmapInterpolationMode.HighQuality);

            // copy pixels into a WriteableBitmap with a known format so we can read them
            using var wb = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            int stride = size.Width * 4;
            var buffer = new byte[stride * size.Height];
            using (var fb = wb.Lock())
            {
                bmp.CopyPixels(fb, AlphaFormat.Unpremul);    // converts to the WriteableBitmap's BGRA layout
                for (int y = 0; y < size.Height; y++)
                    Marshal.Copy(fb.Address + y * fb.RowBytes, buffer, y * stride, stride);
            }

            var dark = new bool[size.Width * size.Height];
            for (int i = 0; i < dark.Length; i++)
            {
                byte b = buffer[i * 4], g = buffer[i * 4 + 1], r = buffer[i * 4 + 2], a = buffer[i * 4 + 3];
                double lum = (0.299 * r + 0.587 * g + 0.114 * b) * (a / 255.0) + 255 * (1 - a / 255.0);
                dark[i] = lum < 140;
            }
            return new MonoImage(size.Width, size.Height, dark);
        }
        catch { return null; }
    }
}
