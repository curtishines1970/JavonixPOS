---
title: Receipt printers
desc: Connect a USB, network, serial or Mac/Linux printer; share one printer between registers; print a test.
---
Open **Back office → Hardware → Receipt printer** on the register the printer is for. Choose how it's connected, then **Save** and **Print a test**.

## Connection types

| Choose | When | What to fill in |
|---|---|---|
| **Network printer (IP address)** | Printer has an Ethernet or Wi-Fi port. Best for multiple registers. | The printer's IP address, for example `192.168.1.50`. Port 9100 is used unless you add `:port`. |
| **USB printer installed in Windows** | USB printer on a Windows register. | Pick the printer from the list. Install the maker's Windows driver first so it shows up. |
| **Serial / COM port** | Older serial printers or USB-to-serial cables. | **Port** (COM3, /dev/ttyUSB0…) and **Speed (baud)** — usually 9600 or 19200. |
| **Printer queue (Mac / Linux)** | USB printer on a Mac or Linux register. | Pick the printer queue. Add the printer in System Settings (Mac) or CUPS (Linux) first. |
| **Use the main register's printer** | A joined register without its own printer. | Nothing — receipts are sent to the main register's printer over the network. |

Then set:

- **80 mm paper** or **58 mm paper** — match the roll in your printer.
- **Cut the paper** — turn off if your printer has no cutter.
- **Print every receipt automatically** — otherwise the cashier taps **Print receipt**.

## Find a network printer's IP address

Turn the printer off. Hold the **Feed** button and turn it on; most printers print a self-test page that shows the IP address. Give the printer a fixed (reserved) address in your router so it never changes.

## Share one printer between registers

Use a network printer and enter the **same address** on every register. Or set the joined registers to **Use the main register's printer**.

## Logo on receipts

Turn on **Print the logo on receipts** in [Look and receipt](branding.html). The logo is printed in black and white — a simple, high-contrast logo prints best.

If printing fails, see [Troubleshooting → Printing](troubleshooting.html#printing).
