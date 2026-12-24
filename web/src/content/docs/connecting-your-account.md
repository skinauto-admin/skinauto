---
title: Connecting Steam
description: Step by step — how to sign the app in to Steam, what that connection is for, and what it deliberately isn't.
order: 3
---

# Connecting Steam

Steam is the connection the bot cannot run without. Every skin it buys or sells lives in your Steam inventory and Steam confirms every trade, so the app signs in to Steam whichever market you trade on.

Where orders actually get placed is a separate choice — see [Operators](/docs/operators/). Steam can be one of those markets too, but that is a deliberate opt-in and nothing here turns it on.

Signing in does **not** let the bot approve trades. That's a separate, optional step: [Auto-confirm](/docs/auto-confirm/).

## Sign in to Steam

Open the setup panel on first launch, or **Steam** in the sidebar, and choose how to sign in:

<img src="/screenshots/docs/connect-steam.png" alt="The Steam sign-in step, offering a QR code or a password login" width="1344" height="478" loading="lazy" decoding="async">

- **QR code** — generate one and scan it with the Steam mobile app. Nothing to type, no password entered on the PC.
- **Password** — enter your Steam login and password, then the Steam Guard code Steam sends you.

Either way the app holds a Steam session, which is also what keeps your market account *online*: markets only fill trades for sellers whose Steam session is live. **This does not create a trade hold** and does not change how you approve trades — you still confirm every trade yourself on your phone, as usual.

## Use one PC per Steam account

Don't run the same Steam account in SkinAuto on two computers at once. Each copy places its own orders and listings, so the two would outbid each other on your buys and undercut each other on your sales, pushing your own prices the wrong way.

To move to a new computer, close SkinAuto on the old one first.

## What you'll see when it's done

The **Steam** indicator at the bottom of the sidebar turns green, and the **Buying** and **Selling** start buttons become usable. Beside it, **Operators · 1 ready** tells you how many markets are set up — the bot starts without one, it just has nothing to trade yet.

## Keeping it safe

- Your Steam secrets are **encrypted on your device**, per account. They never leave your PC.
- Don't share your screen while signing in.

## Troubleshooting

**Steam keeps dropping.** Steam expires sessions periodically. If you've turned on auto-confirm the app renews itself; otherwise sign in again from the **Steam** section.

More answers in the [FAQ](/faq/).
