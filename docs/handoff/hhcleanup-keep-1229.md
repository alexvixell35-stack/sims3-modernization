# hhcleanup-keep-1229: the household cleanup keeps every household with Sims

Branch `bugfix/hhcleanup-keep-1229` (from fedbcae0c), worktree `C:\ts3wt\hhcleanup-keep-1229`. Approved 2026-12-29, all households. No gate, chain, game or fold.

## Behaviour the test expects (`hhcleanupdup`, default ON; code on `bugfix/hhcleanup-review-1229`, final change pending)
- Duplicate or null entry inside one list: removed. Household without Proxy that has Sims: made again (`Simulator.AddObject`).
- No Sim is taken from any normal household, whatever is recorded as played: a Sim in two normal households stays in both lists, logged.
- A special or tourist household loses a Sim that a normal household also lists.
- A Sim listed only in household h whose home pointer names a household that does not list it: pointer set to h.
- Disposed: normal households with no members, and the tourist one without World Adventures.
- Log: `hhcleanup: hh=<id> ...`; repair lines capped at 40 per load, disposal lines never capped.
- Switch off: EA's own method.

## Checked
- `node tools/selftest/hhcleanup/run.ts` ok. The old-rule comparison is a model of the earlier code, not the earlier code itself, and covers duplicate and missing Proxy only; the fold case has no old-code arm.
- `build-fixes.ts` with Steam and EA 1.69 (`TS3_REF_DIR`) assemblies ok, 0 unresolved. Builds in `build/ts3fixes-hhkeep-{steam,ea}.package`, NOT registered in builds.json.
- NOT run: `selftest-all.ts`, mutants, `test-audit.ts`, gate, game.

## Not proven
- That a re-added household saves, reloads and shows in the UI like a healthy one; that `Household.Members` and `Simulator.AddObject` behave this early in the load.
- A household left with only children or pets after losing a shared Sim is kept as is; what EA does with it is not traced.
- Sidecar read at cleanup time.

## Still to do
1. Damaged-save repro. Agent step that makes, in a throwaway save: duplicate entry, no Proxy (`Simulator.DestroyObject` may dispose the household, so null the `ScriptObject` proxy field by reflection), one Sim in two households, an empty household. Save, reload, list before and after. Refuse on any save not made by the harness.
2. Reuse `household_snapshot` (`tools/harness/household-diff.ts`, `list_households {include_special:true}` with `sims`) from branch `test/household-loss-1229`.
3. Queue `tools/harness/queues/hhcleanup-keep-ea-1229.json`: smoke first, then damaged arm and a plain undamaged control, new save names (`hhcleanup-keep-damaged-1229`, `hhcleanup-keep-plain-1229`), `scriptErrorsMax: 0` after the load (required before release), log regex on `hhcleanup:` with regexCases. Then `test-audit.ts` and a dry run. About 30 min of game time [estimate].
4. Register builds, selftest-all, gate.

## Damage test, WIP (second agent, 2026-12-29)
Review of decad3ab7 failed: product code is being changed on `bugfix/hhcleanup-review-1229`. Not touched here.

Third agent (2026-12-29): wiring, repros and queue written; nothing run in game.

- Agent compiles against Steam and EA 1.69, no fixes. EA package registered as `ts3agent.package.hhcleanup-keep-1229-ea169`.
- `hh_damage` / `hh_check` / `hh_forget` wired in `repro.ts`; repros `hhcleanup-keep-smoke`, `-recorded`, `-unrecorded`. Self-check ok (mutants not run).
- `hh_check` reads `hhcleanup: at cleanup saveId=yes|no played=known|unknown n=<count>` (pattern only in `hhcleanup-check.ts`; the line comes from `bugfix/hhcleanup-review-1229`, check its text before the run). `first: true` also requires one repair line per damaged household, so damage lost by save and load fails. `record: unknown` means this load found no sidecar file: the load records the active household before the cleanup (verified, rerun3 log order), so the line may read `known n=1` with only that household. It does not prove that the stray home pointer survived [inferred gap].
- Queue `tools/harness/queues/hhcleanup-keep-ea-1229.json` (30 min [estimate]). test-audit: no findings but old pending-ledger rows. Dry run: fails only on the placeholder fixes pin.

Fourth agent (2026-12-29): merged c17b82496, then the second review failed it. Test side now follows the rules above: control job (undamaged town, no `hhcleanup: hh=` line), `hh_check {record}`, agent `count_sim` (shared Sim: 2 lists, 1 description, 1 object, after each load; whether the game makes it twice is unproven). Fixes package NOT built, placeholder pin kept. The logged-shared-Sim pattern is loose (`listed`): check the final product text [inferred]. Special/tourist rule has no damage case.

Left, after the final product commit (from the worktree):
1. `git merge bugfix/hhcleanup-review-1229`
2. `TS3_REF_DIR=$PWD/game-copy/assemblies-ea169 TS3_BUILD_DIR=$PWD/build/hhcleanup-keep-1229 node tools/setup/build-fixes.ts`, copy to `game-copy/ts3fixes.package.hhcleanup-keep-1229-ea169`
3. `node tools/builds.ts add game-copy/ts3fixes.package.hhcleanup-keep-1229-ea169 --name ts3fixes.package.hhcleanup-keep-1229-ea169 --commit <head>`, lineage `hhcleanup-keep-ea169`
4. Replace `PLACEHOLDER-ts3fixes.package.hhcleanup-review-1229-ea169` in the queue (4 jobs), dry run, `test-audit.ts --at write`, selftest-all, gate, run.
Not written: the old-code arm. `repro.ts list` crashes on an older entry without `save` (not from this branch).

Leftovers not deleted: `C:\\ts3wt\\hhcleanup-keep-1229-wire.cjs`, `-q.cjs`, `-audit.txt`, `C:\ts3wt\hhcleanup-keep-1229-edit.cjs`, `-docs.cjs`, `-loss.json`, and an IL dump in the main checkout's git-ignored `game-copy/hhk-il/` (178 MB, never commit).

## Final (fifth agent, 2026-12-29)
Merged 814510ca9, fixed the small review findings, fixes package `ts3fixes.package.hhcleanup-keep-1229-ea169` registered (commit 7f252d49f) and pinned in the queue; Steam compile ok; dry run and test-audit exit 0. This replaces "Left" and the pin notes above. Left: gate (selftest-all, gate-check), then the game run.

## rerun2 recorded FAIL (2026-12-30)
- All household checks passed. 4 NREs, all NRaas Overwatch `OnWorldLoadFinished` (SimListing.GetFullResidents x2, GetResidents, SkillBooter), on the reload of the damaged save. All walk `Household.EverySimDescription()`: they hit the null member entry `hh_damage` inserts. That NRaas runs before `Household.Cleanup` is inferred from this; the second reload (repaired save) had no errors.
- Not our code, not EA. Test change: queue content `no-nraas` on the damaged arms; `scriptErrorsMax` stays 0. rerun3: smoke, unrecorded, recorded.
- Open for players: a real null entry would still reach NRaas before the cleanup. Removing it earlier would be a new feature; not done.

## Null entries removed at post-load (bugfix/hhnull-early-1230, 2026-12-30)
- Goal: a save with a null member entry loads without script errors with NRaas mods installed. NRaas is not patched.
- Point: `LoadSaveManager.ObjectGroupsPostLoad` (subscribed in `ApplyHhCleanupDup`, from our static constructor). NRaas registers only `ObjectGroupsPreLoad`, `ObjectGroupSaving` and world events (`NRaas/Common.cs:84-88`) and walks the members from `World.OnWorldLoadFinished`; the game uses post-load for its own fix-ups of loaded objects (Lot, Situation, SharedObjectMarshaler). An event phase, so package load order does not matter.
- [inferred, the queue proves it] The native loader raises post-load after the household data is back and before world-loaded; no managed code calls either. `Household.FixHouseholdsInWorld` is called by reflection, from `InWorldState.Startup`'s `PostWorldInitializers`.
- Scope: `HhCleanupCore.DropNulls`, null entries only, the same lists and households as the full step (no exemption, as before: docs/588 B10 §13). Nothing moved or disposed. Switch: `hhcleanupdup` (default ON). Log: `removed null member entries (n, at post-load)`.
- Static review: one pass over the household list; a household that throws is kept and counted [2967]; the handler swallows everything; the full cleanup is unchanged and still removes nulls if post-load saw none.
- Pre-mortem: post-load raised before the household list is filled (no line in the job, NRaas errors stay); raised again on a later partial load (a second pass finds nothing); another mod adds a null after post-load (the full cleanup still removes it, after that mod).
- Queue: `tools/harness/queues/hhnull-early-1230-ea.json` (smoke 5 min, recorded null save with NRaas 12 min). NOT RUN. Packages `ts3fixes.package.hhnull-early-1230-ea169` and `-steam167` built from a44f9ef83 and registered. Gate base: 8fb0452d9.
