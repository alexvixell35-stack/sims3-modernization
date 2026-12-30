# 1025. Retired-module cleanup (`[Cleanup] RetiredModules`)

Status 2026-12-17: built, selftested, NOT RUN in game. Ledger §867. Branch `feature/retired-module-cleanup-1217`. Source: `native/ts3native/retired.cpp`, `retired-test.h`, list `docs/data/retired-modules.json` (generated into `retired-modules.inc` by `tools/gen-retired-modules.ts`).

## 1. Problem
Players update by unzipping over the old install. A module we shipped once and later renamed or removed (an `.asi`, `.dll` or a package under `Mods\Packages`) keeps loading next to its replacement and can conflict with it. The installer (Apex launcher) may clean up later; until then ts3native does it.

## 2. Design
- Switch `[Cleanup] RetiredModules=1` in `ts3native.ini`. Behaviour switch, default ON because it only touches files named in our own list (Rodney 2026-12-10 rule applies to cleanup of our own retired files; set 0 to disable).
- List: `docs/data/retired-modules.json`, entries `{name, where: bin|packages, sha256: [released versions]}`. Seed list is EMPTY: audited 2026-12-17, nothing we shipped has been retired yet. Add an entry in the same commit that renames or removes a shipped module (RELEASE.md checklist).
- Run (`RmRun`, called after `ApexDetect` in `Run`): `bin` = top level of the exe's folder; `packages` = anywhere under `Mods\Packages`, depth <= 8, junctions not followed. Hash = own SHA-256 (no CNG: DllMain must not load libraries). Files over 512 MB are skipped.
- Hash listed: MOVED (never deleted) to `Documents\Electronic Arts\The Sims 3\Mods\ts3modernization-retired\<date>\{bin,packages}\<name>`. `Mods\` outside Packages and Overrides is not scanned by the game [verified Resource.cfg layout, community], so the parked copy is inert.
- Hash not listed (player edited or reused the name): file stays, one warning line.
- Loaded `.asi/.dll` (GetModuleHandle): same move (Windows allows renaming a mapped image on the same volume); gone at next launch, log says restart needed (`restartNeeded`).
- Move fails (other volume, locked): rename in place to `<name>.retired-<date>`, which neither the ASI loader nor the package scan reads.
- Installer hook: if `Game\Bin\ts3native.manifest.json` exists the installer owns cleanup; skipped (`manifestSkip`).
- Never touched: anything off the list, other mods, CC, saves, our own current files (own-name guard).
- Log: `cleanup: RetiredModules v1 on listed=N scanned=N moved=N ...`. Counters in own exported block `ts3native_retired` (no shared counter slot; native-v237 released).
- Household rule: not applicable (files only, no Sim decision).

## 3. Order against the package scan
The ASI loader runs before the exe's entry point (ts3native.cpp DllMain comment) [verified in source]; the game's package scan is game code after the entry point [inferred, ledger §853], so a package moved here is not indexed that session.

## 4. Tests
`TestRetired()` in selftest (retired-test.h): SHA-256 vectors, hash match / mismatch, move and rename fallback, depth limit and junction skip, manifest skip, own-name guard, loaded-module detection. Generator: `node tools/gen-retired-modules.ts --self-check` and check mode. Mutation: see section 7.

## 5. Static review
Diff read against this design: no delete call anywhere (`MoveFileExW` / rename only); the source path comes only from the list name joined to a fixed root (no wildcards from player input); enumeration skips reparse points; failures never throw (counters + log). Open: 512 MB cap and the default-on-when-key-missing read are untested by selftest (expected survivors).

## 6. Pre-mortem
- A player's own file shares a listed name: hash differs, stays, warning.
- A released-version hash is missing from the list: file survives (harmless, add the hash).
- Antivirus sees a move of an `.asi`: it is a rename, logged, parked copy is recoverable.
- Moving a loaded `.asi` fails on another volume: falls to the in-place rename; if that fails too, `failed` counts and the file stays.
- Documents on a network drive: slow scan; depth and Packages-only bound it.
- Installer and ts3native both act: manifest skip prevents it.

## 7. Mutation result
Recorded with `gate-check.ts --record-mutation native/ts3native/retired.cpp` (see PLAN.md line for numbers).

## 8. Open items
Queue smoke (not run): log regex `^cleanup: RetiredModules v1 on listed=\d+ scanned=\d+ moved=\d+` with `regexCases`, `gateBranch`. First real list entry waits for the first retired module. FAQ line about `Mods\ts3modernization-retired` added.
