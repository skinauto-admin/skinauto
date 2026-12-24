---
name: api-contract-check
description: >
  Check the client's market.csgo.com and Steam contracts against the live venues.
  Trigger when asked to check/verify the market or Steam API, the API contracts or DTOs, or after an unexplained
  market/Steam error (a purchase stuck, a read returning nothing, a JsonException in the log).
---

## Why

market.csgo.com changes JSON types without notice (Dec 2026: `buy` `id` and `get-buy-info-by-custom-id` `stage`/`trade_id`
went string -> number) and Steam retires endpoints (`/market/mylistings`, `/market/myhistory` -> `/market/actions`). The
integration tests use WireMock stubs, so they keep passing. Only the docs and the live replies show the drift.

## Steps

### 1. Dump the market docs

The method text loads only when its nav link is clicked, so plain fetch or `chrome --dump-dom` gets only the index. The
script clicks every `a[data-method]` and writes `<method>.txt` per method. It reuses the frontend's `playwright-core` with
system Chrome (`CHROME_PATH` overrides). Run `npm ci` in `client/src/SkinAuto.Client.Frontend` first if `node_modules` is
missing.

```bash
node .claude/skills/api-contract-check/dump-market-docs.mjs "$TEMP/market-docs"
```

Write the output outside the repo. Check that `buy.txt` and `get-buy-info-by-custom-id.txt` exist and are not empty. If
nothing is captured, the page layout changed: the script expects each method to be a `div.child#<method>`.

### 2. Compare the docs with our contract

Source of truth: `client/src/SkinAuto.Client.Infrastructure/Operators/Tm/ITmApi.cs` (endpoints + DTOs). Also read
`TmClient.cs` (how fields are interpreted) and `TmJson.cs` (string<->number tolerance). For every endpoint in `ITmApi`,
compare these with `<method>.txt`:

- Path and query/body parameter names.
- Each field a DTO reads: its name, and its type (string, number or decimal).
- Units: prices are integers in units (1 USD = 1000, 1 RUB = 100), except where the doc shows decimals (`get-money`, `bid-ask`, `buy-info` `paid`).
- Enum values such as `stage` and the `items` `status`.
- Rate limits and the `changelog.txt` entries newer than the last check.

Report the differences as a table: endpoint | ours | docs | risk. Numbers and strings are both tolerated (`TmJson.Options`
reads a string from a number, Web defaults read a number from a string), so a type flip matters only for `bool`, objects
and arrays, or for `long` fields that get a non-numeric string. The docs are often stale. They are a hint, and the live
reply decides.

### 3. Run the live contract tests

Steam has no public docs for the endpoints we use. For Steam, this step is the whole check.

```bash
SKINAUTO_SMOKE_BACKUP_PATH=<path to secrets/*.encb> SKINAUTO_SMOKE_BACKUP_PASSPHRASE=<passphrase> \
  dotnet test client/tests/SkinAuto.Client.Smoke.Tests --filter "TestCategory=Contract"
```

The tests are read-only: they never buy, list, place or cancel orders, send offers or go online/offline. They are
`[Explicit]`, so the filter is what selects them. One test runs per endpoint, so a failing test names the endpoint that
drifted. The tests live in `Contracts/MarketContractTests.cs` and `Contracts/SteamContractTests.cs`; `ContractHost` builds the
app's own DI in process and restores the backup into it. Never print or commit anything from `secrets/`.

If you run them several times in a row, Steam starts throttling. You get a 429, or a listings query answers eResult 10 with no
rows. Wait a few minutes before you treat a Steam failure as a broken contract.

### 4. Fix and pin the live shape

For each break:

1. Fix the DTO in `ITmApi.cs` or `Operators/Steam/*Contracts.cs`. Make the smallest change that reads both the old and the new shape.
2. Add an integration test that reproduces the live reply verbatim, with ids anonymised. Follow the pattern of
   `client/tests/SkinAuto.Client.Integration.Tests/Operators/TmClientWriteContractTests.cs`
   `GetBuyInfo_ReadsTheFieldsWhenTheMarketSendsNumbers`.
3. Rerun the Contract tests. Then run the repo gates: `dotnet format --verify-no-changes`, the Debug and Release builds
   with 0 warnings, and `bash client/coverage.sh`.