---
title: Card readers and tap to pay
desc: Take cards on a Stripe smart reader, or keep the card machine you already have.
---
JavonixPOS gives you two ways to take cards. Choose in **Back office → Hardware → Card payments**, separately on each register.

## Option 1 — Stripe smart reader

The amount goes straight to the reader and the result comes back automatically. Refunds go back to the card from JavonixPOS.

What you need: a [Stripe account](https://stripe.com), a Stripe smart reader (**Reader S700** or **BBPOS WisePOS E**) and internet on the register and the reader.

1. In your Stripe dashboard, go to **Terminal → Readers** and register the reader (it shows a pairing code).
2. In Stripe, go to **Developers → API keys** and copy your **secret key** (starts with `sk_live_`; use `sk_test_` to try with test cards).
3. In JavonixPOS, choose **Stripe reader**, paste the key in **Stripe secret key** and press **Load my readers**.
4. Pick the reader and **Save**.

Your secret key is stored encrypted on this computer and only used to talk to Stripe. Card details never touch the register.

Stripe charges its own processing fees; JavonixPOS doesn't add any.

## Option 2 — Your own card machine

Keep what you have — **Square, Clover, a bank terminal, or Tap to Pay on a phone**. JavonixPOS shows the amount; you run it on your machine and tap **Approved**.

1. Choose **your own card machine**.
2. Under **What do you call it?** type its name (for example *Square reader*) — it shows on the payment screen and receipt.
3. Optional: **Ask for the last 4 digits and approval code** so they print on the receipt.

This works offline whenever your machine does. You keep your current processing rates. See [Take payment](payments.html#own-machine).

## Which should I pick?

| | Stripe reader | Your own machine |
|---|---|---|
| Amount typed for you | ✓ | You type it on the machine |
| Refunds from JavonixPOS | ✓ | Refund on the machine |
| Works with no internet | — | If your machine does |
| Keep your current processor | — | ✓ |
