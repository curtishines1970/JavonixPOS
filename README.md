# JavonixPOS

Point of sale for retail stores, fireworks stands and food trucks. Runs on Windows, macOS and Linux, keeps selling with no internet, and links several registers over a plain network switch with no server.

## Solution

```
JavonixPOS.slnx
├─ src/JavonixPOS.Core            Domain models, pricing/tax/promotion engine, receipts (no dependencies)
├─ src/JavonixPOS.Infrastructure  SQLite (EF Core), register sync, ESC/POS hardware, Stripe Terminal, licensing client, Excel/CSV import
├─ src/JavonixPOS.App             Avalonia desktop app: setup wizard, PIN sign-in, register, tender, back office
├─ tests/JavonixPOS.Tests         Pricing engine tests (xUnit)
├─ website/                       Static marketing + pricing + checkout site (self-hosted fonts, no framework)
├─ installer/JavonixPOS.iss       Inno Setup script (Windows installer, firewall rules, data folder)
└─ publish.ps1                    Tests, publishes every platform, builds the installer
```

Licensing endpoints were added to `RfidInventory.LicensingApi` (see "Licensing server" below).

## Run it

Requires the .NET 10 SDK. Open `JavonixPOS.slnx` in Visual Studio 2026 (or `dotnet run --project src/JavonixPOS.App`).

Until the licensing server is deployed, run Debug builds with the environment variable `JAVONIXPOS_DEV_LICENSE=1` to skip activation (ignored in Release). To keep test data away from a real install, also set `JAVONIXPOS_DATA=C:\Temp\PosTest`.

Data lives in `C:\ProgramData\JavonixPOS` on Windows (`~/.config/JavonixPOS` or `~/Library/Application Support/JavonixPOS` elsewhere): `javonixpos.db` (SQLite), `station.json` (this register's hardware/network settings), `license.json`, `Backups\`, `Logs\`.

## How the registers work together

| Role | What it does |
|---|---|
| **Only register** | Everything local. Can be turned into a main register later (Back office → Network). |
| **Main register** | Holds the master database. Hosts a small HTTP API on TCP **47821** and answers discovery on UDP **47820**. |
| **Joined register** | Found the main register by UDP broadcast, paired with its 6-digit join code. Keeps a full local copy of the catalog and an outbox of sales. |

- Every shared record (products, prices, taxes, promotions, customers, employees, store look) carries a store-wide **version** number assigned by the main register. Joined registers pull "everything newer than version N" every few seconds.
- Sales, refunds and stock adjustments made on a joined register go into its **outbox** and are pushed to the main register (idempotent, so retries are safe). If the main register is unreachable the register keeps selling and catches up later; if its IP changes (DHCP) it is re-found by broadcast.
- Stock and loyalty points only change through sales and adjustments, never by an edit screen overwriting a number, so two registers can't clobber each other's counts.
- Receipt numbers are prefixed with the register's letter (`A-00042`, `B-00007`).
- Printers can be shared: point every register at the same network printer, or pick "Use the main register's printer".

## Hardware

- **Receipt printers:** ESC/POS over network (port 9100), Windows spooler (raw), serial/COM, or CUPS queue (`lp -o raw`) on macOS/Linux. Logo printing (raster), auto-cut, 58/80 mm.
- **Cash drawers:** kick through the printer (ESC p) or a serial drawer.
- **Scanners:** keyboard-wedge scanners work anywhere on the register screen; serial scanners via Hardware settings.
- **Customer display:** second monitor shows the order, savings and total.
- **Cards:**
  - *Stripe Terminal* (server-driven smart readers: S700, WisePOS E). The register's own Stripe secret key is stored encrypted with Windows DPAPI.
  - *Your own card machine* (Square, Clover, bank terminal, Tap to Pay on a phone): two-step: amount shown → run it on the machine → tap Approved (optional last 4 / approval code).
  - Card data never touches JavonixPOS.

## Licensing server (RfidInventory.LicensingApi)

New files:
- `Pos/PosLicenseController.cs`: `api/pos/license/{trial|activate|validate|deactivate}`. It uses the Citadel tables and signing key; licenses have `Product = 'JAVONIXPOS'` and keys start with `JXP-`. Trials are in `pos.Trials` (one per computer, 30 days).
- `Pos/PosStripeController.cs`: `api/pos/checkout`, `api/pos/checkout/status`, `api/pos/stripe/webhook`.
- `SQL Scripts/Create_JavonixPos.sql`: the `pos` schema (trials, orders, key generator, `pos.usp_CreateLicense`, reporting views).

One existing line changed: `Controllers/StripeController.cs` now ignores sessions with `product = javonixpos` (as it already did for Citadel), so a POS purchase is never treated as a Javonixone sale.

To go live:
1. Run `SQL Scripts/Create_JavonixPos.sql` on the licensing database.
2. In `appsettings.Local.json` add `PosStripe:WebhookSecret`, `PosStripe:Prices:{starter|pro|business}_{month|year}` and `pro_season`, and `PosWebsite:SiteUrl`.
3. In Stripe, add a webhook endpoint for `/api/pos/stripe/webhook` with `checkout.session.completed`, `checkout.session.async_payment_succeeded`, `invoice.paid` and `customer.subscription.deleted`.
4. Export the **public** half of the Citadel signing key into `src/JavonixPOS.Infrastructure/Licensing/licensing-public.pem` (`openssl ec -in citadel-signing-private.pem -pubout`).
5. Set `Licensing:BaseUrl` in `src/JavonixPOS.App/appsettings.json` and `CONFIG.api` in `website/assets/site.js` to the licensing server's address.

Editions map to plans: Standard = Starter (1 register), Professional = Pro (3), Enterprise = Business (10). The Season Pass is a Pro license that expires after 90 days. Registers check in at startup and every 12 hours, and keep working offline for 30 days (the server's `OfflineGraceDays`). Turning the clock back is detected.

## Website

`website/` is static. Upload it anywhere (IIS, Azure Static Web Apps, Netlify). Prices and the API address are at the top of `assets/site.js`. Put the installers in `website/downloads/`. `thank-you.html` shows the license key after Stripe Checkout.

## Release

```powershell
.\publish.ps1            # tests, publishes win-x64 / osx-arm64 / osx-x64 / linux-x64, builds installer\Output\JavonixPOS-Setup.exe
```

The installer creates the shared data folder and the local database (`JavonixPOS.exe --init-db`), and opens the firewall for register-to-register traffic on private networks.

**Before the first public release:** run `dotnet ef migrations add Initial -p src/JavonixPOS.Infrastructure -s src/JavonixPOS.App` so future database changes upgrade existing stores. The app already switches from `EnsureCreated` to `Migrate` once migrations exist. Also sign the Windows installer and app (code-signing certificate) so SmartScreen doesn't warn your customers, and notarize the macOS build.

## Roadmap ideas

- Semi-integrated terminals beyond Stripe (PAX / Verifone / Ingenico via a processor SDK), partial refunds, gift cards
- Product images on buttons, variants (size/color matrix), purchase orders and vendors
- Kitchen ticket printer for food trucks, offline card "store and forward" (processor-dependent)
- Web dashboard for owners (sales from home) using the licensing server as a relay

## Releasing a new version (signed, with automatic updates)

```powershell
.\Build-Release.ps1 -Version 1.0.1 -Notes "What changed, in one line." `
    -SignParams "/sha1 103F2FF0C31138AEEE33EB8640C0324C8FF7E7FC /fd sha256 /tr http://ts.ssl.com /td sha256"
```

- Signs `JavonixPOS.exe`, our DLLs, the installer and the uninstaller with the code-signing certificate (same one as Javonixone and Citadel).
- Writes `release\pos\latest.json`, signed with the Citadel signing key (`C:\Secure\Citadel\citadel-signing-private.pem`).
  Registers check that signature with `licensing-public.pem` and the installer's SHA-256 before installing.
- Upload everything in `release\pos\` to the server's `updates\pos\` folder — installer first, `latest.json` last.
- `-Required` makes it a must-install update; `-AllPlatforms` adds the Mac and Linux zips.
- The website's emailed download link hands out the installer named in `updates\pos\latest.json`.

## Documentation

The docs live in `website\docs` (served at pos.javonixone.com/docs and copied into the app for offline Help).
Edit the Markdown in `website\docs-src`, then run `python website\docs-src\build_docs.py` (needs `pip install markdown`).

