---
title: Cash drawers and barcode scanners
desc: Connect a cash drawer through the printer or a serial port, and set up USB or serial scanners.
---
## Cash drawer

In **Back office → Hardware → Cash drawer**:

| Choose | When |
|---|---|
| **Plugged into the receipt printer** | The usual setup. The drawer's RJ11/RJ12 cable goes into the **DK** port on the back of the printer. |
| **Serial / COM port** | The drawer has its own serial or USB-serial cable. Pick the port. |
| **None** | No drawer, or a manual one. |

Press **Open the drawer** to test. The drawer opens on cash payments and cash refunds, and with **Open drawer (no sale)** on the register.

> **Note:** A drawer plugged into the printer only opens when the printer works. If the drawer won't open, print a test receipt first.

## Barcode scanner

**USB scanners** need no setup. Plug in and scan — on the register, in the search box, or into an item's **Barcode** field in Products. Most scanners come set to add **Enter** after each scan, which JavonixPOS needs; if yours doesn't, scan the "add Enter suffix" code in the scanner's manual.

**Serial (COM) scanners**: choose the port under **Barcode scanner**. Leave it empty for normal USB scanners.

> **Tip:** Scanner adding the wrong item or odd characters? It's probably set to a different keyboard language. Scan the "USA keyboard" code in its manual.
