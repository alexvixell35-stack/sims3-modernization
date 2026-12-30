# Handoff: frozen page-out gap fixes (2026-12-10, branch bugfix/frozen-pageout-gaps-1210)

Base: dev `merge/clouded-cost-1208v` + `docs/frozen-pageout-checks-1210`; master merged in (ba886cf78, conflicts in .gitignore / AGENTS.md / selftest-all.ts resolved as a union; 2bbcdd025 drops a duplicate import the merge left). Fork point for `selftest-all --changed --base`: `60659ae5e`.
Docs: docs/399 sec. 10.2 (done) and sec. 10.3 (to write). Counters 6201-6205 (built), **6219-6223 (`fixes-6219`, now used in code)**: +0 kill ids noted, +1 killed after page-in, +2 handles shifted from their own start, +3 threaded objects refused, +4 cascade pre-pass runs. The registry line for 6219 is in the main checkout's uncommitted registry.md; copy it into this branch's docs/registry.md (next to the 6201 line).

## Done (WIP commit after 2bbcdd025; package compiles: `node tools/setup/build-fixes.ts --tag fpo-gaps-1210` OK)
- O2: `FpoThreaded(g)` (`GetScriptExecuteType() == Threaded`, a throw = threaded) -> core `ResetExcluded(names, threaded)` in `FpoResetScan`, counter 6222.
- O3-b: core `GameCensus(..., killD, found)`; `FpoEnd` stores `sFpoKill[lot]`, logs `KillLines` (`recloud: frozen-check lot=0x.. kill-after-pagein=[ids]`), counter 6219; `RcFinish` calls `FpoKillAfterPageIn` after `FpRcIn`, before `AcApply` (never a Sim, counter 6220); cleared in `FpoReset`.
- **Save choice: (a) flush.** `RcSavePageInOne` pages in a lot with a pending kill list even when its row is a born row (`!SavePageIn(st) && !FpoKillPending(id)`), so `RcFinish` runs the kill before EA writes. Reason: (b) "cancel the freeze when a save starts" does not cover the gap: a save in F already cancels F and a save in D already flushes the drop (`RcSliceFlushAny("save")`); the kill list exists only after the drop end, when the freeze is over. Write this into docs/399 sec. 10.3.
- O4 snapshot: `sFpoLotH` (handle -> first tick seen), `FpoLotSnap` at `FpoBegin`, after each `FpoFDrive` drive, after each frozen `RcSliceTick`; `FpoRelease` shifts each lot handle by core `HandleDt(now, freeze, known, start)` (unseen = 0), counter 6221 when start > freeze.
- Cascade: `RcSlice.OwnNoted`, `FpoOwnNoteAll` pre-pass (log `recloud: frozen own-note lot=.. objects= kids= ms=`, counter 6223); `sFpoOwn` is `Dictionary<ulong, List<Type>>` via core `OwnAdd` (4 per kid, `kOwnPerKid`); `FpoDisposeOnStack(List<Type>)` walks the stack once with core `AnyOwner`.
- FrozenTest.cs: cascade simulation (DECOY/SOIL/PLANT/SEED: with pre-pass found=0, without {SOIL,SEED}), OwnAdd/AnyOwner/PreNote/HandleDt/O2/O3-b/KillLines checks. run.ts: pins fixed for the new signatures, new sec. 10.3 pins, 16 core + 16 wiring mutants.

## NOT done (next agent, in order)
1. **run.ts does not parse** (`ERR_INVALID_TYPESCRIPT_SYNTAX`): my node -e edit turned the `\n` inside three new single-quoted TS strings into real newlines (pin `O4: snapshot at the freeze...` and wiring mutants `O4 snapshot not after F`, `cascade kid counted on every note`). Replace those real line breaks with `\n`. Then `node tools/selftest/frozenpageout/run.ts --mutate --coverage` until 0 FAIL, all mutants caught.
2. Copy the 6219 registry line; `householdexempt` selftest (no new scope site expected: the kill list is the game's own destroy, O2/O4/cascade change no Sim).
3. Build `ts3fixes.package.fpo-gaps-1210` (build-fixes.ts, copy to game-copy, `builds.ts add` + `builds.ts check`). Dry-run `clouded-frozen-pageout-1210` and `-rerun1-1210` (consider a logRequire on `frozen own-note`). Native selftest.
4. `node tools/selftest-all.ts --changed --base 60659ae5e`, then one full run (takes the lock).
5. docs/399 sec. 10.3 (incl. the save choice above, [verified] O2 from decompiled 1.67 `GameObject.cs:6206` public virtual), ledger (`tools/registry.ts reserve ledger`), PLAN line. Commit (end lines `Assisted with AI` + `Claude-Session: https://claude.ai/code/session_015cgGG6Y9bxEta2XfukrH56`), push to dev. No game run.

## Continuation (2026-12-10): steps 1-5 done
run.ts parses; the cascade pre-pass is sliced (`RcSlice.OwnNext`, core `NoteSlice` / `NoteOnly`, `FpoOwnNoteSlice`); package built and registered; both queues require the `frozen own-note` line and dry-run; docs/399 sec. 10.3, ledger §791, PLAN. Next: the merger folds this branch; the game runs the two queues.
selftest-all --changed --base 60659ae5e: 235 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP (824.7 s). Full locked run NOT done (stopped at the context limit): the merger runs it.
