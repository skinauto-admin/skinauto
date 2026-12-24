---
question: Does it really become my Steam authenticator?
order: 5
---

Only if you ask it to. Signing in to Steam — which the bot needs to keep your market account online — changes nothing about how you approve trades, and carries no trade hold.

**Auto-confirm** is the separate, optional step. These are escrow markets: items stay in your Steam inventory until they sell, and every trade needs a mobile confirmation within a few minutes or it fails. Without auto-confirm you tap each one on your phone. With it, the app becomes your Steam authenticator and does it for you. You don't need Steam Desktop Authenticator — but if you already use it, or CounterBot, import its `.maFile` and the app takes over that same authenticator. Because the app is then your authenticator, it also **shows you a live Steam Guard code** so you can still sign in to Steam anywhere else.

It stops being optional if you want to trade on the **Steam Market**, which asks for a confirmation on every single order and listing rather than only on the finished trade.

Worth knowing before you switch it on: linking a new authenticator costs a one-time Steam trade hold (importing a `.maFile` doesn't), and automating confirmations is against the Steam Subscriber Agreement — your account, your risk. The app says so on the consent screen. Full detail in [Auto-confirm & trade confirmations](/docs/auto-confirm/).
