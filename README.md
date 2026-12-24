<p align="center">
  <img src="client/src/SkinAuto.Client.Shell/icon.png" alt="" width="128" height="128">
</p>

<h1 align="center">SkinAuto</h1>

A desktop bot for CS2, Dota 2, Rust and TF2 skin trading on [market.csgo.com](https://market.csgo.com) and the Steam Community Market. It buys listings under your price, keeps your buy orders on top, reprices what you sell and confirms the Steam trades. It runs on your own PC: no account, no server, no telemetry. Your keys and Steam secrets stay encrypted on your machine.

**Windows only:** Windows 10 or 11, 64-bit (x64).

| Feature | What it does |
|---|---|
| Auto-bid | Keeps your buy order first in line, one step over competitors and never above your max price. It never outbids itself |
| Auto-reprice | Keeps each listing one step under the cheapest other seller, moving it down and back up, never below your minimum |
| Two markets | market.csgo.com with an API key, and the Steam Market, which is off until you accept its risk |
| Steam authenticator | Built in: signs in by QR code or password, confirms the bot's own trades, shows your Steam Guard codes. Imports a `.maFile` from SDA or CounterBot with no trade hold |
| Profiles | One Steam account per profile, each with its own buy and sell lists |

<br>

![Buying: watched items with the bot's bid against the top bid, balance and today's purchases](web/public/screenshots/buying.png)

![Selling: listings with the bot's ask against the lowest ask, repriced automatically](web/public/screenshots/selling.png)

> **Disclaimer.** Unofficial, not affiliated with Valve or market.csgo.com. Automating trades and Steam confirmations may break those services' terms, and every order the bot places is real money. Use at your own risk.

## Install

1. Download `SkinAuto-win-Setup.exe` from the [latest release](https://github.com/skinauto-admin/skinauto/releases/latest).
2. Run it. You do not need admin rights, .NET or anything else.
3. If Windows SmartScreen warns about an unknown publisher (the installer is not code-signed), click **More info → Run anyway**.

Setup installs SkinAuto for the current user, adds a Start menu shortcut and starts the app. On first launch a setup panel walks you through signing in to Steam and setting up a market.

### Update

The app checks for a new version at startup and every few hours. When one is ready, an **Update available** banner appears; press **Update & restart** when it suits you. Your settings and lists are kept.

### Uninstall

Windows Settings → Apps → Installed apps → SkinAuto → Uninstall. Your data and logs stay in `%APPDATA%\SkinAuto`. Delete that folder for a clean removal, but export a device backup first if you want to keep your Steam authenticator.

## Use

1. **Steam:** sign in by QR code or password. Optionally switch on auto-confirm, or import your `.maFile`.
2. **Operators:** paste your market.csgo.com API key, or turn on the Steam Market.
3. **Buying / Selling:** paste item links, then set the base price, the max or min price and the quantity.
4. Press **Start** for buying or selling in the sidebar.

The [docs](https://skinauto-admin.github.io/skinauto/) cover every setting.

## Build it yourself

### Prerequisites

- Windows 10 / 11, x64
- The [.NET SDK](https://dotnet.microsoft.com/download) version from `global.json`
- [Node.js](https://nodejs.org) LTS

### Run from source

```bash
cd client/src/SkinAuto.Client.Frontend && npm ci && npm run dev   # UI on http://localhost:3000
dotnet run --project client/src/SkinAuto.Client.Shell             # desktop host; Debug uses the dev server
```

Debug builds have a dry-run toggle that decides every order but places none.

### Test

```bash
bash client/coverage.sh                                            # .NET unit + integration, 80% line/branch gate
cd client/src/SkinAuto.Client.Frontend && npm run lint && npm run test:coverage
cd web && npm ci && npm test && npm run build                      # docs site
```

`client/tests/SkinAuto.Client.Smoke.Tests` run against live accounts and some stages trade real money. They are `[Explicit]`, never run in CI, and read the account from `SKINAUTO_SMOKE_*` environment variables.

### Build the installer

From the repo folder, in any bash shell:

```bash
./client/publish.sh --version 1.0.0
```

This builds the app self-contained and creates the installer in `client/artifacts/releases/SkinAuto-win-Setup.exe`.

## License

[MIT](LICENSE).