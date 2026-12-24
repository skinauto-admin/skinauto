---
question: Will linking put a trade hold on my account?
order: 8
---

Only if you switch on **auto-confirm**. Simply signing the app in to Steam carries no hold.

Auto-confirm does, because Steam attaches its trade hold to the authenticator secret rather than the device: adding a new authenticator means Steam holds your trades for up to **15 days**, clearing after the authenticator has been active for **7 days**. Any new authenticator does this — a new phone would too.

**Already using Steam Desktop Authenticator or CounterBot?** Then there's no hold. Import your `.maFile` instead of linking, and the app takes over the authenticator your account already has — the same secret, so Steam sees nothing new. See [Coming from CounterBot or SDA](/docs/auto-confirm/#coming-from-counterbot-or-sda).

The app warns you before you commit, then makes you save two backups: an encrypted secret bundle and your **revocation code**. Keep the bundle and moving to a new PC is an import, not a re-link — same secret, so **no new hold**. See [Auto-confirm & trade confirmations](/docs/auto-confirm/).
