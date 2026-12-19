---
title: Backups and your data
desc: Where your data lives, automatic backups, restoring, and moving to a new computer.
---
Your data lives on your own computers — not in our cloud. There are no data-hostage fees: it's a standard SQLite database you can open with any SQLite tool.

## Where it is

| System | Data folder |
|---|---|
| Windows | `C:\ProgramData\JavonixPOS` |
| macOS and Linux | `~/.config/JavonixPOS` (in your home folder) |

Inside:

| File | What it is |
|---|---|
| `javonixpos.db` | Your items, customers, sales and settings. |
| `station.json` | This register's own settings (role, printer, card reader). |
| `license.json` | The signed license for this computer. |
| `held-orders.json` | Orders on hold on this register. |
| `Backups\` | Automatic backups. |
| `Logs\` | One log file per day — useful when contacting support. |

## Automatic backups

JavonixPOS backs up the database once a day and keeps the **last 14** in the `Backups` folder. On several registers, the **main register's** backup is the one that matters.

- **Back office → Network → Back up now** makes one immediately — do it before big changes like a large import.
- **Open backups folder** shows them.

> **Warning:** A backup on the same computer won't survive a stolen laptop or dead drive. Every week or so, copy the newest backup to a USB stick or a cloud drive (OneDrive, Google Drive, Dropbox).

## Restore a backup

1. Close JavonixPOS on this computer.
2. In the data folder, rename `javonixpos.db` to `javonixpos-old.db` (keep it, just in case).
3. Copy the backup you want (for example `Backups\javonixpos-20260704-2200.db`) into the data folder and rename it `javonixpos.db`.
4. Start JavonixPOS.

On a multi-register setup, restore on the main register. Joined registers catch up on their own.

## Move to a new computer

1. On the old computer: **Back office → License → Move license off this computer**, then **Back up now**, then close JavonixPOS.
2. Install JavonixPOS on the new computer. When the setup wizard opens, close it.
3. From the old data folder, copy `javonixpos.db`, `station.json` and the `Backups` folder into the new computer's data folder. Don't copy `license.json`.
4. Start JavonixPOS. It opens with your items, sales and settings. Enter your license key, then check **Hardware** — re-enter the Stripe secret key and pick the printer again.

Need a hand? support@javonixone.com.
