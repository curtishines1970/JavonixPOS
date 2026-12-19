---
title: Take payment
desc: Cash, card readers, your own card machine, other payment types, split payments and tips.
---
After **Charge**, the payment screen shows the **amount due**. Pick a method on the right. **Back to the order** returns to the ticket without charging.

## Tips

If **Ask for a tip** is on (**Back office → Look & receipt**), tip buttons appear on the payment screen — **No tip**, your percentages (for example 15%, 18% and 20%) and **Custom**. Tap one and the amount due updates.

**Custom** opens a keypad for any dollar amount, with quick $1, $2, $5 and $10 buttons. It shows what percentage that is and warns if the tip is more than the sale. Tap **Add tip**; tap **Custom** again to change it, or **No tip** to remove it.

Tips are shown separately on the receipt and in reports, and they aren't taxed.

## Cash

1. Tap a quick-cash button — exact change and the next round amounts ($20, $50…) — or type what the customer handed you.
2. Press **Take cash**. The screen shows the change to give, and the drawer opens if one is connected.

## Card — Stripe smart reader {#stripe}

If you've set up a Stripe reader ([Card readers](card-readers.html)):

1. Choose **Card**, then **Send to reader**.
2. The amount appears on the reader. The customer taps, inserts or swipes.
3. JavonixPOS waits for Stripe's answer and finishes the sale when it's approved. **Cancel on reader** stops a payment that hasn't gone through yet.

Card details never touch the register. A Stripe reader needs internet.

## Card — your own machine (two-step) {#own-machine}

Using Square, Clover, a bank terminal or Tap to Pay on a phone?

1. Choose **Card**. JavonixPOS shows the amount.
2. Run that amount on your machine.
3. When your machine says approved, tap **Approved**. If it declined, tap **Declined**.

If you turned on **Ask for the last 4 digits and approval code**, type them first — they print on the receipt and help with disputes. This works offline whenever your machine does.

> **Warning:** Always wait for your own machine to say approved before tapping **Approved**. JavonixPOS can't see your machine — it records what you tell it.

## Other payment types

Choose **Other** to record money taken another way: **Check, Gift card, Venmo, Cash App, Zelle** or **Invoice**. Pick one, then **Record**.

## Split a payment

Take part of the total one way and the rest another. For example, $20 in cash: type 20 and **Take cash**. **Paid so far** shows it, and the amount due drops to what's left. Then take the rest by card. Tap the × beside a payment to remove it before the sale is finished.

## Rewards on the payment

If a rewards customer is on the order and has enough points, the reward is used on the order before you charge. See [Rewards customers](rewards.html).
