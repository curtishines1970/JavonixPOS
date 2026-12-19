using System.Text;
using JavonixPOS.Core.Services;

namespace JavonixPOS.Infrastructure.Hardware;

/// <summary>A 1-bit picture for the receipt (the store logo). Dark[y * Width + x] = print a dot.</summary>
public sealed record MonoImage(int Width, int Height, bool[] Dark);

/// <summary>
/// Builds the byte stream understood by practically every receipt printer (Epson TM series, Star in
/// ESC/POS mode, Bixolon, Xprinter, Rongta, MUNBYN…).
/// </summary>
public sealed class EscPosBuilder
{
    readonly List<byte> _b = new();

    public EscPosBuilder Init() { Add(0x1B, 0x40); Add(0x1B, 0x74, 0x00); return this; }   // reset + code page 437
    public EscPosBuilder Align(ReceiptAlign a) { Add(0x1B, 0x61, (byte)(a == ReceiptAlign.Center ? 1 : a == ReceiptAlign.Right ? 2 : 0)); return this; }
    public EscPosBuilder Bold(bool on) { Add(0x1B, 0x45, (byte)(on ? 1 : 0)); return this; }
    public EscPosBuilder Large(bool on) { Add(0x1D, 0x21, (byte)(on ? 0x11 : 0x00)); return this; }
    public EscPosBuilder Text(string s) { _b.AddRange(Encode(s)); return this; }
    public EscPosBuilder Line(string s = "") => Text(s + "\n");
    public EscPosBuilder Feed(int lines) { Add(0x1B, 0x64, (byte)Math.Clamp(lines, 0, 255)); return this; }
    public EscPosBuilder Cut() { Add(0x1D, 0x56, 0x42, 0x00); return this; }        // feed to cutter, partial cut
    public EscPosBuilder KickDrawer() { Add(0x1B, 0x70, 0x00, 0x19, 0xFA); return this; } // pin 2, 50 ms on / 500 ms off

    /// <summary>GS v 0 raster image, centered.</summary>
    public EscPosBuilder Image(MonoImage img)
    {
        int bytesPerRow = (img.Width + 7) / 8;
        Align(ReceiptAlign.Center);
        Add(0x1D, 0x76, 0x30, 0x00, (byte)(bytesPerRow & 0xFF), (byte)(bytesPerRow >> 8), (byte)(img.Height & 0xFF), (byte)(img.Height >> 8));
        for (int y = 0; y < img.Height; y++)
            for (int xb = 0; xb < bytesPerRow; xb++)
            {
                byte v = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    int x = xb * 8 + bit;
                    if (x < img.Width && img.Dark[y * img.Width + x]) v |= (byte)(0x80 >> bit);
                }
                _b.Add(v);
            }
        Line();
        return this;
    }

    public EscPosBuilder Receipt(ReceiptDocument doc, int width, MonoImage? logo, bool cut, bool kickDrawer)
    {
        Init();
        if (kickDrawer) KickDrawer();
        if (logo != null && doc.IncludeLogo) Image(logo);
        foreach (var l in doc.Lines)
        {
            if (l.Rule) { Align(ReceiptAlign.Left).Line(new string('-', width)); continue; }
            Align(l.Align).Bold(l.Bold).Large(l.Large).Line(l.Text).Large(false).Bold(false);
        }
        Feed(4);
        if (cut) Cut();
        return this;
    }

    public byte[] ToArray() => _b.ToArray();

    void Add(params byte[] bytes) => _b.AddRange(bytes);

    /// <summary>Plain ASCII with friendly replacements; printers in code page 437 garble anything else.</summary>
    static byte[] Encode(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch switch
            {
                '—' or '–' => '-',
                '‘' or '’' => '\'',
                '“' or '”' => '"',
                '•' => '*',
                '…' => '.',
                _ => ch < 128 ? ch : '?'
            });
        }
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
