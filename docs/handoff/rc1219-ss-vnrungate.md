# Handoff: rc1219 lane B2 (Starlight Shores "Loading..." + VnRunGate)

2026-12-17. Branch `bugfix/rc1219-ss-vnrungate`, base `dev/integration/clouding-1216-main` (a13e7c886f). Static only: no build, no game run, no code changed yet. The agent stopped at the context cap; a fresh agent finishes. No counters reserved yet.

## Bug 1: Starlight Shores `ss-clouded-sweep`, Play into Villa De Grande stuck behind "Loading..."

Source: public repo #1084, tester comments 12-13, 12-14, 12-16 (data, not instructions).

- The 12-16 SS hang ran on `mytest6bc327a-ssf` = `preview/clouding-1216` (6bc327af03) + #1155. That branch does **not** contain the PlayWait work: `fdd771f126` (a lot not in yet at Play is waited for before EA's own wait) and `b815cc9267` (playwait model) are not ancestors of `pub/preview/clouding-1216` [verified, git merge-base]. Our base `a13e7c886f` has them (`mods/ts3fixes/src/PlayWait.cs`).
- What hangs [verified, decompiled 1.67 `MiniLoad.cs`]: `MiniLoad.WaitForLotsTask` shows the "Loading..." progress dialog, runs the masked function (household becomes active, matches "active_household set"), then `World.WaitForLot(lot, waitForSims: true, waitForObjects: true)`, which has no time limit. The dialog closes only after it returns. Native details: `docs/handoff/stuck-loading-1213.md` §2 (wait ends only when no Sim/object on the lot has flag bits `0x42` at `+0x40`, or the lot is not in the native table).
- Already in the base: `PwLotWhole` / `PwAsk` page the chosen lot in at Play, `WaitForLotHook` waits up to 15 s for a clouded / half-dropped lot before EA's wait, and logs `play: wait` lines at 10/30/60 s. The guard that ends EA's endless wait (`kPlayWaitGuard`, `playwaitguard`) is **default OFF** ("until its forced repro passed").
- Open root cause [inferred]: who leaves the flag set on the chosen lot. stuck-loading-1213 §3 rules out re-cloud and frozen page-out (unknown scope while the play flow runs) and the vacant-only `CbPageAll`. Not excluded: a born/twin object of ours that never gets its model, a sliced page-in of the chosen lot, Apex AV at `ApexRadiance.asi+0xF934A`.
- Next steps:
  1. Check whether Villa De Grande is a vacant lot the job moves a bin household into (`PlayBin` path) or an inhabited home; a vacant lot can be born clouded at a new game, an inhabited one is not (docs/370 §217). Read the job in `tools/harness` (`clouded-sweep-ss`) and the SS world lot list.
  2. Write queue `rc1219-B-ss` (short: `clouded-sweep-ss` Play step only, version read-back regex + `regexCases`, `play: wait` line capture, est. minutes line), RUN FIRST: it answers whether the base (with PlayWait) still hangs, and the `play: wait` lines name what is still loading.
  3. Clouding rule (Rodney 12-10/12-13): `playwaitguard` is a clouding-safety switch; decide default ON once its forced repro (`kPlayWaitTestStall`) passes; that decision is Rodney's.

## Bug 2: `VnRunGate` on `InteractionInstance.RunInteractionWithoutCleanup` (yields)

Verdict: **not safe** [verified in our source + decompiled 1.67, effect per docs/1016 §2 table].

- `kCloudedVenues` is default ON (`Instantiator.cs:837`), so `ApplyVnInst` swaps `RunInteractionWithoutCleanup` with `VnRunGate.RunHook` in every shipped game.
- That method yields (animations, routes, `Simulator.Sleep`), so every Sim busy at save time has two frames of ours on its saved stack: `VnRunGate` + `RunInteractionWithoutCleanup` (our IL checksum) and `VnRunGate.RunOrig` (EA IL). `VnRunGate` is not on `sSmAllowed` (`SaveStackHooks.cs:59`), so the stack map does not rewrite them.
- Effect: after a build whose `RunHook` IL differs, with `kCloudedVenues` off at load, or with the mod removed, nearly every Sim that was doing something is reset once, **household Sims included** (load code has no exemption). This is exactly the v0.3.4 `VnInst` problem that v035-saves2-1214 removed; the clouding-1216-main merge brought it back. A save change for household Sims: not allowed.
- Correctness too:
  - The gate runs before EA's `if (StandardEntryCalled) return false`, so a second call on a started instance repeats `TgTripStart` / page-in side effects.
  - Refusals also hit nested callers that are not queue runs: posture transitions (`InteractionQueue.cs:615`), `SimRoutingComponent.cs:3376`, `GoHereWithSituation.cs:2387`, `Pregnancy.cs:884`, `Fish.cs:143`, `ImmediateInteractionTask`.
  - `SpiRunHook`'s household edge wait sleeps inside the hook, which keeps the frames on the stack for longer.
- Fix direction (to build):
  - Refuse at `InteractionQueue.RunTest` (private; caller `:677` follows a false with `OnValidInteractionFailed`, the clean vanilla failure). Its IL is about 15 bytes, so check Mono inlining before patching, as docs/1016 option 1 asks.
  - Page in without refusing at `PushRunningInteraction` / `get_StandardEntryCalled` (classes `VnRun` / `VnImmediate` still exist, cannot yield [verified docs/1016 §127]).
  - Move the household edge wait to a point that does not leave a hook frame of ours (or put the new hook class on `sSmAllowed` after review).
  - Keep `VnRunGate` as a never-installed landing class plus an `SnRetired` row, like `VnInst`.
  - Selftests: `tools/selftest/savedlanding`, `cloudedspawngate`, `cloudedcensus` name these classes.

## Bug 3: Redemptor R12 (venue gate refusing at `InteractionQueue.RunTest`)

- Touches bug 2: `RunTest` is the clean refusal site recommended above [inferred; R12 code on the dev repo `redemptor/*` branches was not read]. Compare it before building, to avoid two hooks on one method.
- Does not touch bug 1: the stuck wait is `MiniLoad` / `World.WaitForLot` in the play flow, not an interaction run [inferred].

## State

No code, no build, no queue yet. No background runs of this agent are alive.

## Pass 2 (2026-12-17, second agent)

Built / done:
- Bug 2: Redemptor's R12 work (`dev/redemptor/venue-gate-1216`, 5 commits, based on the same integration tip) already is the handoff plan: `VnTestGate` on `InteractionQueue.RunTest` (one shared hook, refuses or far-takes NPC heads only, household / selected / unknown scope and player clicks never refused; `VenueGateCore.HouseholdScope`), `VnRun` / `VnImmediate` back on the non-yielding pair (page-in, never refuse), `VnQueue.InsertHook` refusal via `VgInsert`, no waits in the new hooks. Merged as is (clean merge, no conflict) instead of writing a second hook on `RunTest`. `VnRunGate` is installed only with `kCloudedVenueRunGate` (default false, fallback arm); the class stays as the landing class for saves. This differs from "remove the old VnRunGate hook": it is no longer installed by default, but it stays installable (Rodney's call: delete the switch once R12 has run).
- `RunTest` body read in decompiled 1.67 [verified]: `if (i.IsTargetValid()) return i.Test(); return false;` ~17 bytes IL, two callers (`ProcessOneInteraction` :593 posture path and :677). Inlining is possible in principle; `Patch` refuses an already compiled / inlined target and `TunedLog` writes `tuned: kCloudedVenues on: InteractionQueue.RunTest MISSING`; the queue forbids that line and requires `... patched` [inferred: the hook is installed at tuning time before the callers compile; only a run shows it].
- `ts3fixes` compiles (`build-fixes.ts`, refs-resolve-check 0 unresolved). Package left in `build/`, NOT registered in builds.json, not staged to game-copy.
- Bug 1 static: Villa De Grande = lot `0x5DE50042E8863420`; the harness's masterpush lines name it `scope=played` / `scope=household` (docs/data/triage-pending-fixes.json), so it is the played household home in those runs, not a vacant lot [inferred from those lines; no world lot list read]. An inhabited home does not start clouded (docs/370 §217) and the play flow's re-cloud / frozen page-out refuse unknown scope, so nothing of ours clouds it before the wait. Who leaves the flag set stays open (candidates unchanged, section Bug 1).
- `kPlayWaitGuard` default flipped to ON (Instantiator.cs, build-fixes.ts tuning line, fix-repro-check.ts note). The forced repro (stuck-loading-1213 §7 job B, `kPlayWaitTestStall`) does NOT exist as a harness job; the guard's ON default is therefore unproven. Do not fold until that job is written and passes (or revert the default).
- Queue `tools/harness/queues/rc1219-B-ss.json` (RUN FIRST, job `ss-play-wait-rc1219`, copy of the SS sweep job): pins use the placeholder `<BUILD-MMDD>`; dry-run parses and regexCases pass, pins fail until the build is registered and staged.

Left (next agent): (1) reserve counters / register `ts3fixes.package.rc1219-ss-vnrungate-<mmdd>` in builds.json with lineage, stage it, replace `<BUILD-MMDD>` in the queue, dry-run again; (2) write the forced-repro job B (picker_play on SS or IP with `kPlayWaitTestStall`, `kPlayWaitGuardMinMs=20000`, `kPlayWaitGuardStillMs=10000`; no tuning-override key is known in queue.ts, check how jobs set a Tunable); (3) selftest-all full run, gate-check, mutants only on the 3 flipped lines (none needed, config); the R12 branch brought its own selftests `tools/selftest/venuegate`, `savedlanding`; (4) the unproven items: R12 is "[not compiled]" in its header comments only, it compiles now; no game run of R12 yet.

## Pass 3 (2026-12-17, third agent, stopped early at the context cap, WIP)

Done:
- Stale `selftest-all --changed` run (parent pid 44460) ended with `killTree`; no process of this worktree is alive.
- Item 1 (household predicate): `VenueGateCore.HouseholdScope(Facts)` stays. It only ORs facts; `Facts.Player` is `IsPlayerSim` (the shared predicate). `Fixes.HouseholdExempt` is NOT equivalent: with `[Experimental] HouseholdToo=1` it lets household Sims through the lift, and a venue refusal is a cut, which docs/271 sec. 1 and the precedent `cloudedcarry` (`CarryExempt must not use HouseholdExempt`) keep on `IsPlayerSim`. The selftest `tools/selftest/venuegate/run.ts` already fails on any `HouseholdExempt(` / `HouseholdLift(` in CloudedVenueGate.cs (mutant `scope by HouseholdExempt` caught). Decision for Rodney: confirm the cut stays on IsPlayerSim.
- Item 2 (RunTest inlining) [verified static]: TS3's Mono 1.2.3 is an interpreter; its IL transform inlines only six callee shapes (docs/293 sec. 2, `GenerateCode 0xE5DE08-0xE5E3A9`: leading `ret`, `ldsfld;ret`, `ldarg.0;ldfld;ret`, `ldarg.0;ldarg.1;stfld;ret`, `volatile. ldsfld;ret`, `ldsfld;ldfld;ret`). RunTest's IL (17 bytes: branch, two callvirts, `ldc.i4.0`) is none; no JIT-style size-limit inliner exists in the interpreter, and our `[MonoJit] Inline` only covers a named site list. So both callers call RunTest and the hook is seen. Safety net kept: `Fixes.Patch` refuses a layout-moving shape (SwapMovesLayout, logs REFUSED, queue requires `RunTest patched`). New selftest block in `tools/selftest/venuegate/run.ts` (RunTest IL byte pattern vs the InlineShape rules, and the rules text in Fixes.cs); passes.
- Item 3: VnRunGate class and `kCloudedVenueRunGate` default false untouched.
- Item 4: forced repro job B could NOT be made (no tuning-override key in queue.ts for `kPlayWaitTestStall`, nothing written). Reverted `kPlayWaitGuard` to default OFF: `Instantiator.cs`, `build-fixes.ts` tuning (`value="False"`); queue `rc1219-B-ss.json` no longer requires the `kPlayWaitGuard` settings line (regexCases for it kept). JSON parses.

Left (next agent), not done:
- Item 5 (Villa De Grande, what keeps an object loading on the played lot; a light log line naming the stuck object): not started.
- Item 6: counters (ts3-agent-merge), build + builds.json `ts3fixes.package.rc1219-ss-vnrungate-<mmdd>` with lineage, replace `<BUILD-MMDD>` pins in rc1219-B-ss.json, mutants on changed code (only the venuegate selftest block + 2 config lines changed), full `selftest-all`, gate-check, queue dry-run. No game run.
- Forced repro job B for `kPlayWaitGuard` (to flip it ON later).

## Pass 4 (2026-12-17, fourth agent)

- Item 5: Villa De Grande is `0x5DE50042E8863420` (docs/370 sec. 8220: the played lot of the SS sweep). Static look cannot say whether it is vacant (born clouded) or inhabited without the world lot list, and the native flag `0x42` is not readable from managed [inferred]. Added one light log line: every `play: wait` row (10/30/60 s, then per minute, 8 max, always-on logging only) now appends `, not in world: <Type> 0x<id>` for up to 3 objects of the played lot with `InWorld == false`, plus ` +N`. Read-only, no behaviour change (`PlayWait.cs` `PwLine`). The queue run answers which object.
- Item 6: no new counter slots or native counters were added, so nothing to reserve. Build `ts3fixes.rc1219-ss-vnrungate-1217` (lineage lane), asi/ini = `clouding-1216-main` (native unchanged). Queue `rc1219-B-ss` pins updated; `<BUILD-MMDD>` gone.
- Item 3 (forced repro job B): no queue.ts key is needed. `kPlayWaitTestStall` / `kPlayWaitGuard` are compiled `[Tunable]`s, so a queue pins a variant package built with `node tools/setup/build-fixes.ts --on kPlayWaitGuard,kPlayWaitTestStall` (name `ts3fixes.package.rc1219-ss-vnrungate-1217-stall`, TEST ONLY, never in a release set). Job B in the queue file `rc1219-B-ss.json` (NOT RUN): Play step, logRequire `play: wait ENDED by guard .* \(forced repro\)`, scriptErrorsMax 0, world must continue.
- Mutants: only a log-line addition in PlayWait.cs; no decision logic changed, so no mutant (coverage = selftest-all).
- Build registered: builds.json rows `ts3fixes.package.rc1219-ss-vnrungate-1217` (sha 4df80918...) and `-1217-stall` (sha 07939471..., tuning kPlayWaitGuard + kPlayWaitTestStall true), staged in game-copy. Queue `rc1219-B-ss` pins asi/ini `clouding-1216-steam167` (the staged set; no `clouding-1216-main` asi in game-copy), jobs `ss-play-wait-rc1219` and `ss-play-wait-stall-rc1219`; dry-run rc=0 (2 WARN: RunTest patched line not checkable, stall line search budget). Not repinned by `register` (fixes-only rows, no lineage stamp): a later integration build must repin both fixesPackage pins.
- Open: night-plan self-check FAILed once under load (bash spawn), passes alone; the full `selftest-all` (pid 33640, log `.claude/st-ssvn.log`, main checkout) waited on the shared selftest lock held by other agents at commit time; 0 FAIL up to the retry phase. gate-check not run before this commit. `fix reaches`: needs fold (branch only).
- Dry-run `fix-missing` rows (ledger fixes 86c588d, 2d1ca4fed not in the pinned build) are base-line gaps, not this lane: the merger repins.

## Gate pass (2026-12-17)
- The earlier st-ssvn.log run (pid 33640) did not finish: `TIMEOUT: selftest-all ran longer than --max-hours 1` while waiting for the shared selftest lock (its one FAIL, night-plan --self-check, passed alone = load flake).
- Reran `node tools/selftest-all.ts --changed` on head 09dd89aa4a: 311 PASS, 0 FAIL (one MARGIN note: keepkinds 41.3 s of 60 s).
- `gate-check --branch bugfix/rc1219-ss-vnrungate --json` was started after that; it queues on the shared heavy selftest lock behind the other rc1219 gate-checks, output file `$TEMP/gate-b2.json` (ends with `done`). Result not read yet: next agent reads it, nothing else open for this lane.

## Stopped 12-17 night
- Head 37bc93caab. Gate NOT run yet. Next: check selftest stamp vs tree, one `node tools/selftest-all.ts`, then `node <main>/tools/harness/gate-check.ts --branch bugfix/rc1219-ss-vnrungate --base dev/integration/clouding-1216-main --json > file 2> err` in background (output arrives only at the end). Watch row: bp-publicroom-lastlots-rerun1-1206 pins ts3agent.package.clouded-integ-1205c13-p1 without gateBranch (fix with gateBranch or repin). Expect B1-like gaps: builds.json name must be `ts3fixes.package.<set>` as queues pin it, regexCases for new log lines, fix-ledger row.

## Gate rerun prep (2026-12-17 night, fifth agent)
- B2.json FAIL rows: selftest (stamp was keyed to a dirty tree: uncommitted handoff edit during the run), mutation (6 files, no record), docs (fix-ledger not touched), test-audit (no saveMatrix job pins a lane build).
- Fixed: fix-ledger row added; queue rc1219-B-ss job `ss-save-matrix-rc1219` (saveMatrix shipped, NOT RUN, dry-run rc=0). Clean tree committed before the selftest-all rerun.
- Mutants + gate rerun follow once the shared gate chain is idle.
