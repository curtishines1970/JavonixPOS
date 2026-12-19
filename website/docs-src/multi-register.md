---
title: Run several registers
desc: Link registers over a plain switch — no server, no internet — and keep selling when something drops.
---
## How it works

One computer is the **main register**. It holds the master inventory, customers, settings and every sale. The other registers **join** it over your local network — a switch or router is enough, no internet and no server.

- Every register keeps a full copy of your items and prices, so it never waits on the network to ring up a sale.
- Changes made on any register — a new price, a new customer, a stock count — go to the main register and out to the others within seconds.
- Stock is counted correctly even when two registers sell the same item at the same moment.
- If a cable is kicked out or the main register is off, the others **keep selling**. Their sales wait on that register and are sent the moment it's back.
- Each register has its own letter. Receipt **A-00042** was rung up on register A.

## Set it up

1. Connect all the registers to the same switch or router (wired is most reliable at a busy stand).
2. On the first computer, choose **This is the main register** in setup — or on an existing single register, **Back office → Network → Make this the main register**. Your items and sales stay.
3. On the main register, open **Back office → Network**. Under **Add a register** you'll see a 6-digit **join code** and the main register's addresses.
4. On each extra computer, install JavonixPOS and choose **Join an existing register**. It finds the main register by itself — pick it, enter the join code and a name.
5. Set up each register's own [printer, drawer and card reader](hardware.html).

**New code** makes a fresh join code (for example after an employee leaves). Registers already joined aren't affected.

## Watch the connection

On a joined register, the pill at the top of the register screen shows the connection: connected, offline, or how many sales are waiting. **Back office → Network → Connection** shows the same, and **Sync now** tries straight away.

On the main register, **Registers** lists every register, its letter and when it was last seen.

## Good to know

- **Leave the main register on** while you're open. The others keep selling without it, but they only see each other's stock changes through it.
- Run **reports and end-of-day totals on the main register** — it has everyone's sales.
- Each register uses one seat of your [plan](license.html#plans).
- Joined registers can [print on the main register's printer](printers.html).
- The main register's address should not change. Give it a reserved (fixed) IP in your router, or plug everything into a simple switch.

If a register can't find or reach the main one, see [Troubleshooting → Registers](troubleshooting.html#registers).
