# CLAUDE.md

## Working style

- Plans: extremely concise (grammar optional); end each with unresolved questions — ask about edge cases/error handling/unclear reqs before proceeding.
- Applying `.cem-instructions`/other `.md`: iterate EVERY section; grep each "Where to look" pattern before skipping.
- YAGNI, one-liners. No `#region`. No trailing newline at EOF — except frontend files (JS/TS/JSX/TSX/JSON/CSS), which keep one.

## Code style

- DDD, no primitive obsession: intent methods over flag setters (`StartBuying()`, not `SetBuying(bool)`); derived state as computed members on the value object (`BotStatus.IsTrading => Buying || Selling`), not recomputed inline; wrap ids/money/quantities in value objects, not raw `string`/`decimal`/`bool`.
- Tests: no failure-message strings on `Assert.That`/`mock.Verify` — name + expression already state intent.
- Tests: multiple asserts use **`using (Assert.EnterMultipleScope())`**, never `Assert.Multiple(() => { … })`. The lambda form cannot contain `await` (CS4034), so an async assertion has to be hoisted into a local or smuggled through `.Result` — the scope form just takes it. NUnit ≥ 4.2; the repo is 100% on it, so a new lambda form is a regression.
- Comments explain WHY, not WHAT — add one only for non-obvious reasoning (hidden constraint, bug workaround, subtle invariant). Skip anything a competent reader already gets; don't narrate the code.
- Client frontend: **no browser storage** (`localStorage`/`sessionStorage`/IndexedDB/cookies). The packaged app serves the UI on `127.0.0.1:0` — a new port, so a new origin, every launch — and the webview keys storage by origin, so it's wiped on each start (the setup wizard's "Done" was lost this way). State that must survive → the local API (`Settings`/DB + migration); state that needn't → memory (React Query, zustand without `persist`). ESLint enforces it. `web/` has a fixed origin and is unaffected.

## EF migrations (scripts only, never hand-write)

- `pwsh client/db-migration.ps1 -Command AddMigration -MigrationName <Name>` — context `ClientDbContext` (proj `SkinAuto.Client.Infrastructure`). Also: RemoveLastMigration/RevertToMigration/UpdateDatabase/ResetDatabase.

## Testing

- Gate **≥80% line AND branch** on both surfaces, via `client/coverage.sh` (merge unit+integration Cobertura — only the union is real) + vitest thresholds. Never lower a threshold.
- Diamond: integration is widest — test real seams (SQLite, real DI, in-memory host, real SignalR) over mocks; unit-test only awkward pure logic. Reuse the client harness (`ClientAppHost`, `IntegrationTest`); keep tests isolated + parallel-safe.
- Exclude only plumbing via `*/coverlet.runsettings` (DI, `*Worker`s, bootstrap, generated `*Log`, migrations) — never real logic.

## Before "done" — run CI's gates, not local subsets (subsets pass while CI fails)

- Whole-project lint: `cd client/src/SkinAuto.Client.Frontend && npx eslint .`. `react-hooks/*` are errors — no `setState`/ref `.current` during render; no sync `setState` in an effect body (use callback/rAF/event or derive during render); for an unstable dep (react-query object) use a latest-ref assigned in an effect, not a dep.
- Full suites, not `--filter`: `npm test`, `bash client/coverage.sh`.
- Zero warnings (Roslyn + Sonar, Debug and Release) and formatted: `dotnet format client/SkinAuto.Client.slnx --verify-no-changes`, `npm run format:check`. A false positive is suppressed in place with its reason, never project-wide.
- New files must be committed, not gitignored: `git status` lists them, `git check-ignore <path>` is empty. A silently-ignored source folder (the VS `.gitignore` once ate `Backup*/`) builds locally but is missing on CI.

## Client API codegen

FE hooks/types are orval-generated from `client/src/SkinAuto.Client.Frontend/openapi.json` (Debug-only OpenAPI in the Shell). After changing a client endpoint/DTO: run `FrontendApiSpecTests` (rewrites the spec as it fails) → `npm run gen:api` → commit both; CI fails on either being stale. A string field holding one of a few words gets `[AllowedValues(...)]` so TS gets a union. Raw-file endpoints (list/backup export, list import) stay hand-written in `src/api/fileTransfer.ts`.

## Dry run

Separate dry-run toggle: `#if DEBUG` (`ToggleableBuyPolicy`) in all Debug builds; Release ships `LiveBuyPolicy` only.

## Releases

Push a `vX.Y.Z` tag: `.github/workflows/release.yml` builds `client/publish.sh` on Windows, installer-smoke-tests it, publishes a GitHub Release with `vpk upload github`, then `client/update-smoke.ps1` installs the previous release and updates it to the new one through the published feed. The app self-updates from that feed (`Updates:GitHubRepo`). Never change the pack id `SkinAuto`: it is the update identity, and a new one orphans every installed copy.

## Live smoke tests

`client/tests/SkinAuto.Client.Smoke.Tests` trade real money (`[Explicit]`, `Category=Smoke`) and run locally only, from `SKINAUTO_SMOKE_*` env vars and files in the gitignored `secrets/`. Never commit anything from `secrets/`.