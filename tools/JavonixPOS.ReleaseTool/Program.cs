// jxp-release — makes the signed update feed for JavonixPOS (updates/pos/latest.json).
//
//   dotnet run --project tools/JavonixPOS.ReleaseTool -- manifest
//       --installer release\pos\JavonixPOS-Setup-1.0.1.exe
//       --version 1.0.1 --url https://api.javonixone.com/updates/pos/JavonixPOS-Setup-1.0.1.exe
//       --notes "Faster imports." [--mandatory] --key C:\Secure\Citadel\citadel-signing-private.pem
//       --out release\pos\latest.json
//
// The private key is read only to sign and is never copied anywhere. The app checks the signature with the
// public key built into it (src/JavonixPOS.Infrastructure/Licensing/licensing-public.pem — the same key pair).
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using JavonixPOS.Core.Services;

var opts = ParseArgs(args);
if (args.Length == 0 || args[0] != "manifest") return Usage();

string Need(string name) => opts.TryGetValue(name, out var v) && v.Length > 0 ? v : throw new ArgumentException($"--{name} is required.");

try
{
    var installer = Need("installer");
    if (!File.Exists(installer)) throw new FileNotFoundException("Installer not found: " + installer);
    var keyPath = Need("key");
    if (!File.Exists(keyPath)) throw new FileNotFoundException("Signing key not found: " + keyPath);

    string sha;
    using (var s = File.OpenRead(installer)) sha = Convert.ToHexString(SHA256.HashData(s));

    var m = new UpdateManifest
    {
        Version = Need("version"),
        Url = Need("url"),
        Sha256 = sha,
        Notes = opts.GetValueOrDefault("notes", ""),
        Mandatory = opts.ContainsKey("mandatory"),
        Published = opts.GetValueOrDefault("date", UpdateManifest.Today()),
    };
    if (m.ParsedVersion == null) throw new ArgumentException("--version must look like 1.0.1");
    if (!m.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("--url must start with https://");

    using (var ecdsa = ECDsa.Create())
    {
        ecdsa.ImportFromPem(File.ReadAllText(keyPath));
        m.Signature = Convert.ToBase64String(ecdsa.SignData(m.SignedText(), HashAlgorithmName.SHA256));   // IEEE P1363, like Citadel

        // prove it before writing: the same check the registers do
        using var pub = ECDsa.Create();
        pub.ImportSubjectPublicKeyInfo(ecdsa.ExportSubjectPublicKeyInfo(), out _);
        if (!pub.VerifyData(m.SignedText(), Convert.FromBase64String(m.Signature), HashAlgorithmName.SHA256))
            throw new CryptographicException("Signature self-check failed.");
        if (opts.TryGetValue("expect-public", out var expectPath) && File.Exists(expectPath))
        {
            using var shipped = ECDsa.Create();
            shipped.ImportFromPem(File.ReadAllText(expectPath));
            if (!shipped.VerifyData(m.SignedText(), Convert.FromBase64String(m.Signature), HashAlgorithmName.SHA256))
                throw new CryptographicException("This key doesn't match the public key built into JavonixPOS (" + expectPath + "). Registers would refuse the update.");
        }
    }

    var json = JsonSerializer.Serialize(new
    {
        version = m.Version, url = m.Url, sha256 = m.Sha256, notes = m.Notes,
        mandatory = m.Mandatory, published = m.Published, signature = m.Signature
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    var outPath = Need("out");
    File.WriteAllText(outPath, json);
    Console.WriteLine($"Wrote {outPath}\n  version {m.Version}  sha256 {m.Sha256[..16]}…  {(m.Mandatory ? "MANDATORY" : "optional")}");
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine("jxp-release: " + e.Message);
    return 1;
}

static int Usage()
{
    Console.WriteLine("usage: jxp-release manifest --installer <exe> --version <x.y.z> --url <https://…> --key <private.pem> --out <latest.json> [--notes \"…\"] [--mandatory] [--expect-public <public.pem>]");
    return 2;
}

static Dictionary<string, string> ParseArgs(string[] a)
{
    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (int i = 1; i < a.Length; i++)
    {
        if (!a[i].StartsWith("--")) continue;
        var k = a[i][2..];
        d[k] = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[++i] : "true";
    }
    return d;
}
