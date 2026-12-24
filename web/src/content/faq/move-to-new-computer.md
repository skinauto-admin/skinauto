---
question: Can I move to a new computer?
order: 15
---

Yes. Before you leave the old machine, export a **device backup** under **Settings → Device backup** — the encrypted bundle you choose a passphrase for, the same one the app makes you save when you link the authenticator. Then install the app on the new machine and **import that backup** there. It restores the same Steam secret, so there's no re-link and **no new trade hold**.

You'll set your market up again in **Operators** — for market.csgo.com that's pasting its API key once more, and for the Steam Market it's accepting its terms again, since that acceptance is stored on the device.

The backup carries every profile's buy and sell lists too. To copy just one list — to another profile, or to someone else — use **Export** / **Import** on the Buying or Selling page instead; see [Setting up buying & selling](/docs/configuring-trading/).

Use the backup rather than copying the app's data folder across. Saved keys are encrypted for the computer that saved them, so a copied folder will make you sign in to Steam and paste your market keys again. A backup also can't be imported onto a computer where another profile already holds the same Steam account: delete that profile first.

Once the new machine is trading, stop the old one. Two copies running the same Steam account would bid against each other on the same inventory.

If you lost the bundle, you can still recover with your revocation code — but re-linking mints a new secret and starts a fresh hold. See [Auto-confirm & trade confirmations](/docs/auto-confirm/).
