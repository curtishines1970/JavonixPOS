---
title: The setup wizard
desc: The five-minute setup the first time JavonixPOS opens.
---
The first time JavonixPOS opens it walks you through setup. Everything you choose here can be changed later in the back office.

## Step 0 — How will this register be used?

| Choice | Pick it when |
|---|---|
| **This is my only register** | One counter, one truck, one computer. Everything is stored on this computer. |
| **This is the main register** | You'll have two or more registers. This one keeps the master inventory and every sale; the others connect to it over your network. No server needed. |
| **Join an existing register** | A main register is already set up and this computer is an extra lane. Its items, prices and settings are copied over. |

> **Tip:** Not sure? Pick **only register**. You can turn it into a main register later from **Back office → Network → Make this the main register** without losing anything.

## Main or only register

1. **Your business** — business name, what kind of business (retail store, fireworks stand, food truck, counter-service restaurant, pop-up or market, or something else), phone, state, the address that prints on receipts, and a name for this register. The business type sets up starter categories that fit; rename or delete them any time.
2. **Sales tax** — enter the *combined* rate you collect (state + county + city), and the name that prints on receipts. Tick **My prices already include tax** if you price at round numbers, as many stands and events do. You can add more rates later — see [Sales tax](taxes.html).
3. **Owner PIN** — your name and a 4–8 digit PIN, typed twice. The owner PIN signs in, opens the back office and approves refunds and discounts. Don't lose it; write it somewhere safe.
4. **Look & feel** — choose your logo (PNG or JPG) and main color. They appear on the register, the customer screen and receipts.
5. **License** — start the 30-day free trial (email optional), or enter a license key you bought. **Skip for now** lets you look around first. See [Free trial, plans and your license](license.html).
6. **Ready to sell** — open the register.

## Joining a main register

1. Make sure both computers are on the same network (the same switch or router is enough — no internet needed).
2. On the **main** register, open **Back office → Network**. Note the 6-digit **join code**.
3. On the new computer, choose **Join an existing register**. It searches the network and lists the main registers it finds. Pick yours.
4. If it doesn't appear, type the address shown on the main register's Network page (for example `192.168.1.20`).
5. Enter the join code and a name for this register (for example *Register 2*), then **Connect to the main register**.
6. Choose the license step. A joined register uses a seat from the same license as the main register — see [Plans](license.html#plans).

If joining fails, see [Troubleshooting → Registers](troubleshooting.html#registers).

## After setup

The finish screen suggests three good next steps:

1. [Import your inventory](import.html) from Excel or CSV.
2. Set up your [receipt printer](printers.html) and [card reader](card-readers.html), then print a test.
3. Add an [employee PIN](employees.html) for each cashier.
