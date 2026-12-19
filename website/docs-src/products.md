---
title: Products and stock
desc: Add and edit items, prices, barcodes, tax, button colors, ID checks, stock and add-ons.
---
Open **Back office → Products**. Search by name, SKU or barcode, or filter by category. Pick an item to edit it, or press **+ New item**.

![Products: the item list and the editor with price, barcode, tax, selling rules, stock and add-ons](../assets/screens/products-sm.jpg)

## Item fields

| Field | Notes |
|---|---|
| **Name** | Shows on the register button and receipts. Keep it short enough to read on a button. |
| **Price** | What the customer pays (before tax, unless your prices include tax). |
| **Cost** | Optional. Used for profit in reports. |
| **Category** | Which tab the button sits under. |
| **Barcode** | Click into the box and scan the item. Needed for scanning at the register. |
| **SKU / item number** | Your own code. Scanning or typing it at the register also finds the item. |
| **Tax** | **Store's normal sales tax**, **No tax**, or **A specific rate** (then pick **which rate**). See [Sales tax](taxes.html). |
| **Button color** | Leave empty to use the category's color. Or type a color like `#B3412E`. |

## Selling rules

- **Active** — off hides the item everywhere without deleting its history.
- **Show a button on the register** — off keeps the item scannable and searchable but saves space on the screen.
- **Ask for the price each time** — for open-priced items.
- **Track stock** — counts stock down as you sell. Turn it off for food and services.
- **Check ID: customer must be at least …** — 0 means no check. Set 16 or 18 for fireworks, 21 for tobacco or alcohol — whatever your state requires.

## Stock

When **Track stock** is on:

- **Starting quantity** — set when you create the item.
- **Adjust stock** — enter **+** or **−** and press **Adjust stock**. Received 24 more? Enter `24`. Counted 3 fewer than the screen says? Enter `-3`. Every register sees the change.
- **Warn me when it gets down to** — the item shows in **Running low** on the Today page at or below this number.

Stock goes down with each sale and back up with refunds. Two registers selling the same item at once always add up correctly — every register sends changes, not totals.

## Add-ons

Extra cheese, size upgrades, gift wrap… Under **Add-ons**, type a name and a price (0 for free choices like "no onions") and press **Add**. At the register, the cashier picks them when ringing up the item.

## Delete an item

**Delete item** removes it from the register. Past sales keep their receipts. If you might sell it again, untick **Active** instead.

> **Tip:** Lots of items to change? Edit your spreadsheet and [import](import.html) it again — items are matched by SKU or barcode and updated.
