---
title: Import your inventory
desc: Load items from an Excel or CSV file — the columns JavonixPOS understands and how updates work.
---
## Import in three steps

1. Open **Back office → Import** and press **Choose file…**. Pick an Excel (**.xlsx**) or **CSV** file.
2. Check the preview. Every row says what will happen — added, updated, or skipped and why. **Nothing changes yet.**
3. Press **Import**.

Don't have a spreadsheet? Press **Get the template** for a ready-made file with the right columns and example rows.

## Columns

Your columns can be in any order, and the header names don't need to match exactly — JavonixPOS recognizes common names. Only **Name** and **Price** are needed.

| Column | Also recognized as | Example |
|---|---|---|
| **Name** *(required)* | Item, Item name, Product, Description, Title | 500g Cake – Thunder Valley |
| **Price** *(required)* | Retail, Retail price, Sell price, Sale price, Unit price | 59.99 |
| **SKU** | Item number, Item #, Code, Product code, Part number, Stock number | TV-500 |
| **Barcode** | UPC, EAN, GTIN, Scan code | 012345678905 |
| **Category** | Department, Dept, Group, Type | Aerials |
| **Cost** | Unit cost, Wholesale, Cost price | 22.50 |
| **Quantity** | Qty, On hand, Stock, Count, Inventory | 36 |
| **Reorder** | Reorder level, Reorder point, Min, Minimum, Low stock | 6 |
| **Taxable** | Tax, Is taxable | Yes / No |
| **Minimum age** | Min age, Age, Age restriction | 18 |
| **Color** | Colour, Button color | #B3412E |
| **Track stock** | Track inventory, Track, Count stock | Yes / No |

Yes/No columns also accept Y/N, True/False and 1/0.

## New items and updates

- A row whose **SKU** or **Barcode** matches an existing item **updates** that item.
- Any other row **adds** a new item.
- A category that doesn't exist yet is **created**.
- **Quantity** on an update sets the count to the number in your file (and records the change), but only for items that track stock.
- Items that aren't in your file are left alone. Nothing is deleted by an import.

> **Tip:** For a restaurant or food truck, set **Track stock** to *No* for menu items. For retail and fireworks, leave it on and fill **Quantity**.

## Common problems

| Problem | Fix |
|---|---|
| "Missing name" or "Missing price" | Fill those cells, or remove empty rows at the bottom of the sheet. |
| Prices come in wrong, like 5999 | Format the price column as a number, without currency symbols in text form. |
| Barcodes turn into 1.23457E+11 | Format the barcode column as **Text** in Excel before typing or pasting barcodes. Leading zeros are lost the same way. |
| The file won't open | Close it in Excel first, then try again. Save older .xls files as .xlsx. |
