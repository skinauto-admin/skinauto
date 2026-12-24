---
title: Getting started
description: What SkinAuto does, what you need before you start, and the path from download to a bot that buys and sells for you.
order: 1
---

# Getting started

SkinAuto is a free Windows desktop app that trades skins for you. It watches a market's live feed and buys listings that fall under your price, keeps standing buy orders on the book, and reprices what you list for sale — all inside limits you set.

## What you need first

- **Windows 10 or later**, 64-bit.
- Your **Steam account**. This is the one hard requirement: Steam holds every item and confirms every trade, whichever market you trade on.
- A **market** to trade on. There are two: [market.csgo.com](https://market.csgo.com), which needs an account there and its **API key**; and the **Steam Market** itself, which needs no key at all but ships switched off, because trading on it goes against Steam's rules and puts your main account at risk. Both are covered in [Operators](/docs/operators/).

## The path

1. **[Install the app](/docs/installing-the-app/)** — download the Windows installer from GitHub Releases and run it.
2. **[Connect Steam](/docs/connecting-your-account/)** — sign in from the app, by QR code or password.
3. **[Set up a market](/docs/operators/)** — open **Operators** and give it what it asks for. The app prompts you for this and Steam on first launch.
4. **[Set up what to trade](/docs/configuring-trading/)** — add items to your buy and sell lists with your prices and limits.
5. **Start it.** Buying and selling have their own start buttons in the sidebar.

## Two things worth deciding early

**Do you want the bot to accept your trades too?** By default it buys, bids and lists — but every Steam trade still needs *you* to approve it on your phone, within minutes, or the trade fails. Switching on **auto-confirm** hands that job to the app — and if you're coming from CounterBot or Steam Desktop Authenticator, you import your `.maFile` and skip the trade hold. It's optional, and it has real consequences worth reading first: [Auto-confirm & trade confirmations](/docs/auto-confirm/).

## Need help?

Most questions are answered in the [FAQ](/faq/).
