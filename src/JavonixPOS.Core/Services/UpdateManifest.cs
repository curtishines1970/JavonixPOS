using System.Globalization;
using System.Text;

namespace JavonixPOS.Core.Services;

/// <summary>
/// updates/pos/latest.json on the license server — the same shape Citadel uses:
/// { version, url, sha256, notes, mandatory, published, signature }.
/// "signature" is an ECDSA P-256 / SHA-256 signature (IEEE P1363, base64) made with the Citadel signing key
/// over <see cref="SignedText"/>. Registers check it with the public key built into the app, so a tampered
/// feed or installer is refused even if someone gets into the server folder.
/// </summary>
public sealed class UpdateManifest
{
    public string Version { get; set; } = "";
    public string Url { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool Mandatory { get; set; }
    public string Published { get; set; } = "";
    public string Signature { get; set; } = "";

    /// <summary>The exact bytes that are signed. Never change this without changing the release tool too.</summary>
    public byte[] SignedText() => Encoding.UTF8.GetBytes(string.Join("\n",
        "JAVONIXPOS-UPDATE-1",
        Version.Trim(),
        Url.Trim(),
        Sha256.Trim().ToUpperInvariant(),
        Mandatory ? "mandatory" : "optional",
        Published.Trim(),
        Notes.Trim()));

    public System.Version? ParsedVersion => System.Version.TryParse(Version, out var v) ? v : null;

    public static int Compare(string a, string b)
    {
        static System.Version P(string s) => System.Version.TryParse(s.Split('-', '+')[0], out var v) ? v : new System.Version(0, 0);
        return P(a).CompareTo(P(b));
    }

    public static string Today() => DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
