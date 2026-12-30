# proof-stone-1231: game proof for kCloudedStoneCleanup

Test-only: agent command `weather_stone_dup` (make / check), repro `cloud-stone-cleanup-sv`, queue `proof-stone-1231-ea.json`. Nothing run in game.

## Cleanup (CloudedWeatherStone.cs StoneSettle, read in code)
Runs at every live-mode entry (hook on TrySpawnWeatherStone), needs cloudedborn. Keeps the stone EA's sInstance names (restored from the save), else the first idle one. Destroys other stones that are idle and on a lot with scope kNo. Never destroys the last or kept stone. EA's Dispose clears sInstance only for itself (IL).

## Faults (fixed 2026-12-31, docs/370 §215.10, not run in game)
All four held in code: property not checked; world lot counted as non-household; unbound pass bound the first idle stone and dropped the rest; no origin marker. The repro now expects the made stone KEPT. The destroy path is not reached by any test: its only proof of origin is the game's own spawn, and that stone is normally the kept one.

## Checks (2026-12-31)
ts3fixes and agent built; cloudinggates, keepkinds, savewiring, saveaudit, hhaudit selftests; repro-wiring --self-check, fixes-require, repro-order-check, test-audit --at write. No selftest-all, no builds.json change.

## Unverified / next step
- Repin `agentPackage` and `fixesPackage` (queue top and job) to registered builds of this branch, then rerun dry-run and `test-audit.ts --at write`.
- Not shown in game: the baseline holds one stone on a non-household lot and the second one is placed.
- Rodney: accept that old duplicate stones stay, or persist the spawn-made id in the sidecar (would let the cleanup act after a reload).

## Review fixes, WIP (2026-12-31, context limit reached)

Done in code, package NOT built, NOT RUN:
- Major 1: `StoneKeptProven(boundAtStart, keptIsBound, keptLot, pin)`; `sInstance` rebound only when null or destroyed. Script DLL IL: `sInstance` is written by `TrySpawnWeatherStone`, `PostWorldInit` / `PostWorldShutdown`, `Dispose` (only when it is this stone), `.cctor` and the persist restore at load (docs/924 §1.1); no placement writer. Not checked: whether native `GetObjects` returns inventory stones (the code now handles both).
- Major 2: `RkStonesKept` (every live stone of the lot kept) lifts the StoneLot fact, and `StRcKeepLot` makes any re-cloud of a lot with a live stone a keep op. The second part was needed: only `sRcKeepWant` lots got a keep plan, so the lift alone changed nothing for a duplicate's lot. It also lets the bound stone's lot cloud again through the generic paths, not only once per load.
- Minor 8: only the stone snapshot is in a `try`; after a throw nothing counts as spawned.
- `proven=` added to the `stonecleanup: kept` line.

Open:
- Major 3: queue and repro. The kept line now ends ` proven=True|False`, so the regex `reason=unknown-origin$` in `proof-stone-1231-ea.json` and its regexCases no longer match: update them. Pin state needs a sidecar line: repro make -> `save_game` -> `load_save` (reload) -> live entry; `StoneSettle` then reads the sidecar. Require `reason=unknown-origin proven=True$`; a log with only `proven=False` must read HOLLOW (see `HOLLOW_MARK` in tools/harness/queue.ts). Add the out-and-back step for the stone lot with two stones (`recloud:0x<lot>`, page in, `weather_stone_dup` check, `stonesame`), plus a save while it is out.
- Point 2 evidence still needs that game run: page-in twinning of the second stone's record is read for the bound stone only (docs/370 §215, "Loss and duplication"), [inferred] for a second one.
- Minors 4, 5, 6 (mutants; `StonesKept` and `keptIsBound` have asserts), 7, 9.
- Checks not run: package build, savewiring, saveaudit, hhaudit, test-audit, queue dry run; design note and ledger row not updated.
- Checks run: selftests `cloudinggates` (mutants 183/183 core, 29/29 shape) and `keepkinds` pass.

## Second half (2026-12-31, stopped on the context cap)

Done:
- Point 3: kept-line regex carries `proven=(True|False)`; `cloud-stone-cleanup-sv` re-clouds the stone lot, pages it in, saves `Repro-stonedup`, reloads, checks both stones by object id (agent phases `recloud`, `pagein`). `proven=True` is not required by the queue.
- Point 6: 3 mutants; `cloudinggates` 186/186 core, 29/29 shape, exit 0.
- Packages built against assemblies-ea169: `build/ts3fixes.package`, `build/ts3agent.package` (not parked, not registered).
- `repro-wiring-selftest --self-check` exit 0; queue dry run exit 0 but preflight FAIL until the queue is repinned (old pinned build has no `proven=` line).

Open:
- Register both packages in builds.json (`--lineage`), repin `agentPackage` and `fixesPackage` (queue top and job), rerun dry run.
- Offline tests `keepkinds`, `savewiring`, `saveaudit`, `hhaudit`; `test-audit.ts` at write and start.
- Review points 4, 5, 7, 9: their text is not in this handoff, so nothing was done.
- [inferred]: object ids stay the same over save + reload; the second stone survives page-in and save (needs the game run).

## Review points 4, 5, 7, 9 (2026-12-31, done offline, not run in game)

This replaces the "Offline tests" and "Review points" lines under "Open" above.

- 4: stale stone-cleanup comments now say what `StoneDrops` does.
- 5: `keepkinds` requires `SpawnOrig()` inside the `!done` branch; with the guard replaced by `if (true)` the check failed (1 FAIL), then restored.
- 7: the new docs/370 section is §215.10.
- 9: `kApiVersion` 25 (history comment above it in CloudedCore.cs); `cloudedcensus` pins 25.
- Checks, exit 0: `keepkinds`, `cloudinggates`, `savewiring`, `saveaudit`, `hhaudit`, `cloudedcensus`, ts3fixes build against assemblies-ea169, `test-audit.ts --at write` on the queue.
- Still open: register and repin both packages (the fold does that), then the queue dry run and `test-audit.ts --at start`.

## Re-review findings (2026-12-31, offline only)

- `keepkinds` also requires `sStoneMade.Add` after the single `SpawnOrig()` (the moved-spawn mutant: 1 FAIL).
- Sail port with a stone: `StRcKeepLot` had skipped `HsKeepPlan`. Fixed; the sail plan names no stone kind, so the port lot with a stone is refused whole.
- Queue: after the reload the repro needs a `proven=True` kept line on the sidecar pin lot, else HOLLOW. The kept line now carries `lot=`. `sStoneMade` is empty after a reload, which only sets the reason (`unknown-origin`); `proven` needs the restored bound stone and the sidecar pin [inferred, not run].
- Destroy path: no existing command makes the scene. A stone the game spawns is the bound one, so it is the kept one, and a reload forgets it. New agent command needed (not built):
  1. `weather_stone_dup` phase `made`, on a world loaded from `Repro-stonedup` (bound stone on the sidecar pin lot).
  2. Create one more stone on a known non-household lot, as `make` does.
  3. Add its id to `Fixes.sStoneMade` by reflection (this stands in for the game's spawn).
  4. Build mode on and off runs the cleanup; expect `stonecleanup: destroyed stone=<its id>`.
  5. Check that the placed stones, one of them on a household lot, still exist.

## Audit fixes (2026-12-31, stopped on the context cap, not run in game)

Done in source:
- Hard step after step 5: the `unknown-origin proven=` kept line. Cleanup off or never run now fails there.
- Household proof: phase `made` puts `sWsHouse` in `sStoneMade` too and returns `house`. The kept line has a new reason `household-lot` (made, scope kYes, idle, proven), because `claim-busy-or-unproven` is also what a busy, unproven or unknown-scope stone gives. New last step requires `reason=household-lot proven=True`.
- `keepkinds`: `sStoneMade.Add` of our own spawn (CloudedWeatherStone.cs:90) is required. Exit 0; with the line removed 1 FAIL; line restored. A second `must` pins the `household-lot` condition.
- Step 14 is anchored after `stonercl: back` of step 9, so a sidecar line from before the reload no longer counts.
- Claim and notes say "scene stress"; not proven in game: that a game spawn is noted, deeded lots, lots with a selected Sim.

Open, in order (the queue is still pinned to the old packages, which lack `household-lot`: do not run it before these):
1. Build ts3agent and ts3fixes against assemblies-ea169, register with `--lineage proof-stone-1231`, repin only `proof-stone-1231-ea.json` (top and job).
2. `fix-repro-check`, `test-audit.ts` at write and start, queue dry run.
3. Step 14 regexCases: add a noMatch with the sidecar line and no `stonercl: back` line.

## Audit fixes finished (2026-12-31, offline only)

This replaces the "Open, in order" list above.

- Step 14 regexCases: noMatch added (sidecar pin line and `proven=True` kept line, no `stonercl: back`).
- The ts3fixes C# change since the earlier pin is one log line (the `household-lot` reason); `StoneDrops` and its inputs are unchanged, so the same stones are kept.
- Built against assemblies-ea169, registered as `ts3fixes.package.proof-stone1231b-ea169` and `ts3agent.package.proof-stone1231b-ea169` (lineage proof-stone-1231, `builds.ts add`, no other repin); the queue is pinned to them.
- Exit 0: keepkinds, hhaudit, householdexempt, cloudedcensus, fix-repro-check, fixes-require --self-test, interaction-sweep-report --self-check, test-audit at write and start, repro-wiring --self-check, queue dry run.
- Still open: the game run. Nothing here was run in game, and no selftest-all or gate.
- `householdexempt` first exited 1: `sites.json` still pinned the pre-1deabd1a9c lines of `StoneLotScope`. Reviewed: the new code answers kNo (the only answer that allows a destroy) in a subset of the old cases (adds world lot and deeded property as not kNo). `sites.json` repinned; the household / home / active lot line, which that scanner does not list, is pinned in `keepkinds`. Exit 0 after.
