---
question: Is it safe to link my Steam account?
order: 6
---

Two things make it defensible:

- **Your secrets never leave your machine.** The market API key and the Steam authenticator secrets are encrypted on your own device, per account. Nothing is sent to SkinAuto — the app talks only to Steam and the markets you set up, and there is no copy anywhere else.
- **It never blind-confirms.** Before confirming anything, the app cross-checks the pending Steam confirmation against the market's own list of trades it created. Only a match is confirmed automatically. A confirmation the market didn't originate — a phishing offer, an account-recovery prompt, a stray trade — is **never** auto-approved; it's held and surfaced for you to decide.

One honest exception: **trading on the Steam Market is the risky option here**, and not because of how the app stores anything. Steam's Subscriber Agreement prohibits automated trading. That market is off by default, takes an explicit acceptance to switch on, and is the only part of the app that puts your Steam account itself on the line — see [Operators](/docs/operators/).

As with any account, keep your device secure, and save the backups the app asks you to save at link time. See [Auto-confirm & trade confirmations](/docs/auto-confirm/).
