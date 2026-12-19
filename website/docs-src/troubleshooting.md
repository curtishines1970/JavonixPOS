---
title: Troubleshooting
desc: Fixes for the most common problems — printing, drawers, scanners, cards, registers, licensing and installing.
---
Start here: **restart JavonixPOS**, then the device, then the computer. Most hardware hiccups clear with a power cycle. If a problem keeps coming back, the [log files](#logs) tell us exactly what happened.

## Printing {#printing}

**Nothing prints.**

1. Is the printer on, with paper, the lid closed and no red light?
2. **Back office → Hardware → Print a test.** The message on screen says what went wrong.
3. Match the connection type to how the printer is plugged in (see [Receipt printers](printers.html)).

**Network printer: "couldn't connect".**

- Print the printer's self-test page (hold **Feed** while switching on) and check the IP address matches exactly.
- The register and printer must be on the same network. A computer on Wi-Fi and a printer on a different router won't see each other.
- If the address changed after a power cut, reserve it in your router so it stays fixed.

**USB printer on Windows isn't in the list.** Install the maker's Windows driver, check it appears in Windows **Printers & scanners**, then reopen **Hardware**.

**Prints gibberish, or one character per line.** The printer isn't in ESC/POS mode (some Star printers ship in Star mode — switch with the maker's utility), or the serial **speed (baud)** doesn't match the printer's setting.

**Receipt is cut off on the right or very narrow.** Switch between **80 mm** and **58 mm paper** to match your roll.

**Paper doesn't cut.** Turn on **Cut the paper**. If your printer has no cutter, turn it off and tear by hand.

**Logo looks blotchy.** Use a simpler, high-contrast logo; receipt printers print in black dots only.

## Cash drawer {#drawer}

**The drawer won't open.**

- Drawer **plugged into the printer**: the printer must work — print a test first. Check the cable is in the printer's **DK** port, not a phone or network jack.
- Drawer on a **serial port**: check the port in **Hardware → Cash drawer**.
- Is the drawer locked with its key? Turn the key to the open-and-electronic position.

**It opens on every receipt, including card sales.** That's set in the printer's own settings on some models (the "drawer kick on print" option). Turn it off with the maker's utility; JavonixPOS opens the drawer only for cash.

## Barcode scanner {#scanner}

**Scanning does nothing.**

- Open Notepad and scan. If no numbers appear, the problem is the scanner (charge it, re-pair the wireless base, or scan its "reset to factory" code).
- If numbers appear but no **Enter**, scan the "add Enter/CR suffix" code in the scanner's manual.

**"Not found" or the wrong item.** The barcode isn't saved on the item. Open it in **Products**, click into **Barcode**, scan, **Save**.

**Extra or wrong characters** (like `é` or `&` instead of numbers). Set the scanner to the **USA keyboard** layout using its manual.

## Card payments {#cards}

**Stripe: "Load my readers" finds nothing.** Register the reader in the Stripe dashboard (**Terminal → Readers**) under the same account as the secret key. Live keys (`sk_live_`) only see live readers; test keys only see simulated or test readers.

**Stripe: the reader doesn't show the amount.** The reader and the register both need internet. Make sure the reader isn't asleep and shows as online in the Stripe dashboard. **Cancel on reader**, then **Send to reader** again.

**Stripe: "Stripe refused the refund".** The charge may already be refunded, or it's older than Stripe allows. Check the payment in your Stripe dashboard.

**Your own machine: the amount on the screen and the receipt don't match.** JavonixPOS records exactly what you approve. Always run the amount shown under **Amount due**, including any tip.

## Registers and the network {#registers}

**The new register can't find the main register.**

1. Both computers must be on the **same network** — the same switch or router. Guest Wi-Fi networks often block computers from seeing each other; use the main network or a cable.
2. Is JavonixPOS **open** on the main register?
3. **Firewall:** the installer opens the Windows Firewall for JavonixPOS. If your network was marked **Public**, Windows may still block it — set the network to **Private** (Settings → Network → your network → Private), or allow JavonixPOS in Windows Security → Firewall. Third-party antivirus firewalls (Norton, McAfee…) need JavonixPOS allowed too. Mac and Linux: allow TCP 47821 and UDP 47820.
4. Type the main register's address from **Back office → Network** instead of searching.

**"Join code is wrong".** Codes are 6 digits. If someone pressed **New code**, use the new one.

**A register shows offline.** It keeps selling; sales wait on that register. Check the cable, that the main register is on, and press **Sync now**. Waiting sales go up the moment it reconnects — you don't need to do anything else.

**Stock or prices differ between registers.** A joined register gets changes through the main register. If the main register was off, give it a minute after it's back on, or press **Sync now**.

**The main register's address changed** (for example after a router restart). Joined registers search for it again automatically. To prevent it, reserve the main register's IP in your router.

## Licensing and trial {#license}

**"Couldn't reach the license server".** The register can't reach `api.javonixone.com`. Check internet, captive-portal Wi-Fi (hotel, event Wi-Fi that needs a login page), or a firewall. You can keep selling until the 30-day check-in is due.

**"All registers on this license are in use".** Free a seat with **Move license off this computer** on a register you no longer use, or upgrade your plan. Lost the old computer? Contact support.

**"The free trial on this register has ended".** Buy a plan and enter the key. Nothing is lost.

**The license keeps asking for a check-in.** The computer's date or time is wrong. Set it to update automatically, then **Check now**.

See [Free trial, plans and your license](license.html) for every message.

## Install and start-up {#install}

**Windows: "Windows protected your PC".** Click **More info → Run anyway**.

**Mac: "can't be opened because it is from an unidentified developer".** Control-click the app → **Open → Open**.

**Linux: nothing happens.** Run it from a terminal (`./JavonixPOS`) to see the error. Make sure it's executable (`chmod +x JavonixPOS`).

**Double-clicking the icon does nothing.** JavonixPOS is probably already open — only one copy runs at a time. Look for it on the taskbar (or behind other windows). If it isn't there, sign out of Windows and back in.

**The screen is too big or too small.** Change the Windows display scale (Settings → System → Display → Scale), or the button size in **Look & receipt**.

**The update card won't go away, or the update doesn't install.**

- **Install now** asks for a manager's PIN, and Windows may ask an administrator to approve it.
- "The download didn't finish": the register lost internet. It tries again at the next check, or press **Try again**.
- A required update waits until the register has been on the sign-in screen for 5 minutes, so it never interrupts a sale.
- Still stuck? Download the newest installer from your emailed link and run it — your data is kept.

**A cashier closed the app.** Turn on **Open full screen** in **Hardware → Screens**.

## Selling {#selling}

**"… is out of stock".** The item tracks stock and shows 0. Count and **Adjust stock** in Products, or allow selling at 0 in **Look & receipt**.

**A promo code won't apply.** Check its dates, **minimum purchase**, **max uses**, that it's **Active**, and that the order has items it applies to.

**Tax looks wrong.** Check the rates in **Taxes** (which ones are marked *Applies to everything* add together) and the item's **Tax** setting. Check **Prices include tax** in **Look & receipt**.

**Forgot a PIN.** A manager or owner resets it in **Employees**. Only owner forgot? Contact support.

## Log files {#logs}

JavonixPOS writes a log for each day in the data folder's `Logs` folder:

- Windows: `C:\ProgramData\JavonixPOS\Logs`
- macOS / Linux: `~/.config/JavonixPOS/Logs`

When you contact support, attach today's log (for example `2026-07-04.log`). It contains no card numbers or PINs.
