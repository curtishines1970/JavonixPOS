---
title: Install JavonixPOS
desc: What you need, how to download, and how to install on Windows, macOS and Linux.
---
## What you need

| | Minimum | Recommended |
|---|---|---|
| Computer | Any 64-bit PC from the last 8 years, Mac, or Linux PC | Touch-screen all-in-one or tablet PC |
| Windows | Windows 10 (64-bit) | Windows 11 |
| macOS | macOS 12 or newer (Apple silicon or Intel) | |
| Linux | 64-bit Ubuntu 22.04, Debian 12 or similar, with a desktop | |
| Memory | 4 GB | 8 GB |
| Disk | 500 MB free | SSD |
| Screen | 1280 × 720 | 1366 × 768 or larger |

Internet is **not** required to sell. You need it once to start your trial or activate a license, to take payments on a Stripe reader, and for a check-in at least once every 30 days.

## Get the installer

1. Go to [pos.javonixone.com](https://pos.javonixone.com/#download) and fill in the download form.
2. Check your email. We send a personal download link — it works for 7 days.
3. Click the link on the computer you're setting up as a register. Pick Windows, Mac (Apple silicon or Intel) or Linux.

> **Tip:** Didn't get the email? Check spam or promotions, then ask again after two minutes. Still nothing? Write to support@javonixone.com.

## Windows

1. Run **JavonixPOS-Setup.exe**. If Windows SmartScreen shows "Windows protected your PC", click **More info → Run anyway**.
2. Accept the prompts. The installer:
   - puts the app in *Program Files\JavonixPOS*,
   - creates your local database in *C:\ProgramData\JavonixPOS*,
   - opens the Windows Firewall for JavonixPOS so registers can find each other (TCP 47821 and UDP 47820, local network only),
   - adds a Start menu shortcut, and if you tick them, a desktop shortcut and **Start JavonixPOS when Windows starts** (handy on dedicated registers).
3. JavonixPOS opens the [setup wizard](setup.html).

## macOS

1. Open the downloaded **.zip** — it unpacks **JavonixPOS**.
2. Drag it into **Applications**.
3. The first time, **Control-click → Open**, then **Open** again. macOS asks this once for apps downloaded outside the App Store.
4. If you'll run several registers, allow incoming connections when macOS asks.

## Linux

1. Unzip the download into a folder you keep, for example `~/JavonixPOS`.
2. Make it runnable and start it:
   ```
   chmod +x ~/JavonixPOS/JavonixPOS
   ~/JavonixPOS/JavonixPOS
   ```
3. For a serial (COM) printer, drawer or scanner, add yourself to the `dialout` group and log out and back in: `sudo usermod -aG dialout $USER`.
4. If your firewall is on and you run several registers, allow TCP 47821 and UDP 47820 on the local network.

## Install on more registers

Install the same way on each computer, then pick **Join an existing register** in the setup wizard. See [Run several registers](multi-register.html).

## Updates {#updates}

JavonixPOS updates itself on Windows, on **every plan** — monthly and Season Pass alike, and during the free trial.

- Every register checks for a new version a minute after it starts and every 4 hours after that. You can also check from **Back office → License → Check for updates**, which shows your version too.
- A new version downloads in the background. Every update is signed by Jitdesigns LLC and checked before it runs — a register refuses anything that doesn't match.
- A card in the corner says **JavonixPOS 1.x is available**. A manager taps **Install now** when the counter is quiet; it takes about a minute and JavonixPOS reopens on its own. **Later** (×) hides it until the next check.
- Windows may ask an administrator to approve the update, like any installer.
- It never installs in the middle of a sale. A **required** update (an important fix) can't be put off: it installs by itself once the register has sat on the sign-in screen for 5 minutes.
- Your items, sales and settings are kept — they live in the data folder, not the app folder.

With several registers, update them all the same day — the main register first.

**Mac and Linux:** the card offers **Download**. Install the new version over the old one the same way you installed it.

## Uninstall

Use **Settings → Apps** on Windows, or delete the app on macOS and Linux. Your data folder is left in place on purpose; delete it yourself only if you're sure (see [Backups and your data](backups.html)).
