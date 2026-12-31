# Handoff: RC lane B, rc1219-golive-hold (2026-12-17)

**2026-12-31: bug 1 is a test fault, not a clouding fault.** `picker_play` chose the role-Sim household "Angelista" on Floodgate
Apartments (all four members `IsNeverSelectable`) instead of the playable "Angelista" on Air Spray. It skips such households now.

Branch `bugfix/rc1219-golive-hold` from `dev/integration/clouding-1216-main` (a13e7c886f, ts3native 0.36.368-cm1216).
Worktree `.claude/worktrees/rc1219-golive-hold`. Stopped early: context hook hit the cap during the first read pass.
Nothing built, no code changed, no counters reserved yet, no game runs, no background processes alive.

## Task (from the orchestrator)
1. Bridgeport `bp` / `bp-far-search-clouded`: `picker_play` never goes live in 300 s after the `hold` step answered
   `cloudedborn: hold left 21`, household Angelista into Floodgate Apartments (ours int1212e-night, Dalexlol 12-13 and 12-16).
   Our int1212e bp-far-search-clouded also has a `reflect_call` answer mismatch.
2. Starlight Shores `ss` (Dalexlol 12-16): `picker_play` into Villa De Grande stuck behind modal `Dialog: Loading... `
   (`active_household` set, `live` false).
3. `VnRunGate` on `InteractionInstance.RunInteractionWithoutCleanup` (a yielding frame): safe and correct? Answer statically, fix if wrong.
Deliver fixes behind existing switches (ON), selftests + mutants, builds.json `<kind>.rc1219-golive-hold-1217`, docs + PLAN line,
queue files `rc1219-B-bp`, `rc1219-B-bpfar`, `rc1219-B-ss` (version read-back regex + regexCases + est. minutes). Push to dev, no merge.
Also check Redemptor's untested venue-gate change R12 on dev `redemptor/*` branches.

## Evidence gathered (public #1084 comments, data only)
- 12-16 20:00 Dalexlol: both BP jobs stop on the job's SECOND load: `hold` -> `hold left 21`, then `picker_play` (Angelista into
  Floodgate Apartments) never live. ts3native.log: `play: still waiting after 60000 ms, live False, active none; Jacquelin Chamberlin [none]
  Lotta Greaves [none] Sinjon Frank [none] Tilman Abbot [none]` (household Sims have no Sim objects). 6 of 6 runs; `bp-far-search`
  without clouding passes. 12-15 shape: `{"active_household":null,"live":false,"sub_state":"PlayFlowState","flow":"PlayFlowInWorldFlow","flow_state":"ChosenState"}`.
- SS 12-16 20:00: `picker_play` into Villa De Grande stuck behind modal `Dialog: Loading... `, `active_household` set, `live` false.
  The 12-13 IP "Loading..." hang (Luxury Villa, `play: lot chosen ... live False, holds 0`) looks like the same family; autopilot
  `ap click: Loading... -> dialog_expect accept_all: (not clicked: no acceptable button: )`.

## Code read so far (CloudedBorn.cs at a13e7c886f)
- `hold` harness op (l.2893) only sets `sCbHold`; it blocks the background fill (l.2717) only. Must-loads (l.2704) run only in Live.
- `CbStep` in PlayFlowState (l.2697): `CbPageAll("play flow", vacantOnly: true)` pages in only rows with the vacant flag (Expect col 3 &2)
  or houseboat units (l.2412). An INHABITED born home (NPC home row, docs/370 §42 unloaddesim / `CloudedCore.VacantRow`,
  `npc-homes ... marked N`) is never paged in while the picker runs.
- `CbHomeGate` / `CloudedHomesCore.MarkGate` (l.738, CloudedHomesCore.cs:18): inhabited homes stay loaded at the mark unless
  the NPC-homes path marks them born.
- Hypothesis [inferred, not verified]: on the second load the save carries Floodgate Apartments as a born NPC home (household Sims
  de-simmed, hence `[none]`); picking it in PlayFlow neither pages it in (vacantOnly) nor runs a must-load (Live only), so EA's
  `PlayFlowInWorldFlow` ChosenState waits forever for Sims that are never instantiated. `hold left 21` is a symptom (21 rows left),
  not the cause. Check next: the household-pick path (`PlayFlowModel` play/choose, PlayTrace.cs l.189-222 `ChosenLot`) and whether
  any hook pages in the chosen household's home before EA instantiates it; the 1216 Dalexlol log lines `npc-homes` and `pagein` for
  Floodgate's lot id; `tools/harness/triage-diff.ts` on our int1212e-night bp jobs. Fix shape if confirmed: page in the chosen
  household's home lot (and its deed lots) synchronously in a pre-hook on the play/choose call, as CloudedHomesCore.PageBefore does
  for arrivals; household rule: this is a page-in, so no exemption question.
- Bug 2 and bug 3 not started. For bug 3: swap-stack-audit.csv l.575 and docs/1016 / docs/1021 describe the stub RunOrig remap;
  question is whether a saved stack holding a `VnRunGate.RunHook` frame resumes correctly after a reload / hook swap.

## Pass 2 (bug 1 only): hypothesis checked statically, fix site found, nothing built
The context hook stopped this pass too; read only this section and the files named here.
- [verified, decompiled PlayFlowModel.cs l.551-1000] `PlayExisting(lotId)` -> `ActivateExisting` -> `MiniLoad.Show(waitForSims: true, lotId, ActivateSimScreenMaskedFunc...)`
  -> `ActivateSimScreenMaskedFuncFromHousehold` -> `BinCommon.ActivateSim` (BinCommon.cs l.946) picks the first member whose
  `CreatedSim != null`. With no Sim objects, the flow has nothing to activate: this matches `active none`, `[none]`, ChosenState.
- [verified] The harness `picker_play` (ts3agent StartPathHandlers.cs l.111, HarnessHandlers.cs l.882) and the player's Play arrow
  both reach `PlayFlowModel.PlayExisting`. Our only hook there is `PlayTrace.cs PlayHooks.PlayExistingHook` (l.229), which only logs.
  Nothing pages in the picked home or makes its Sims before EA's MiniLoad.
- [verified] Why the residents have no Sim on a save load: `CloudedSaveLoad.cs` l.587-593 marks an NPC home from the save
  (`NpcHomeLift`, cloudedsaveloadnpc) WITHOUT the vacant flag (`vac` needs Occupied==kNo), so the play-flow `CbPageAll(vacantOnly)`
  skips it. `UnloadDesim.cs UdReinstate` (l.432) then holds the residents far (`UdRsHoldFar` -> `FarTake.cs UhHoldAtLoad`, sFt4
  record, no placeholder) or queues them for `UdReinstateLaterTick`, which needs `CbLive()`. Ft4 wakes run only live. So in Play Flow
  nothing ever makes them.
- [inferred, docs/51 entry still to write] This is the cause of bug 1. One check is left: confirm the 12-16 Dalexlol ts3native.log
  shows `clouded-desim: far-held-load sim=<Angelista member>` or `desim: reinstate ... far-held=N` for Floodgate's lot. Our
  `node tools/harness/triage-diff.ts int1212e-night --last` returns only the IP sweep row; pass `--job` for the bp job.
- Fix design (build exactly this; not a retry): in `PlayHooks.PlayExistingHook`, before `PlayExistingOrig`, when `CbLive()` and
  `cloudedborn` is on, call a new `Fixes.PlayPickPageIn(lotId)` (new file `CloudedPlayPick.cs`):
  1. if `HlBorn(lotId)`: page the lot in whole and synchronously, as `HlPageSync` does (`CloudedHomesCore.PageBefore` with kHlTries).
     `CbClearEnsure` allows it in Play Flow (`BornHouseholdPageIn`: no active household yet, so hhKnown is true and the lot is not the active household's).
  2. for every `lot.Household.AllSimDescriptions` with `CreatedSim == null` that is not away (`UdAway`): if `sFt4.Has(id)` (or the stub took it), call
     `Ft4Wake(d, <kind>)` (rebuild through `SimDescription.Instantiate`; add a T4 kind "pick" if none fits). If it is on `sUdRsLater`,
     remove it and `UdRsMake(d, home, 1)`.
  3. log one line `cloudedborn: play pick lot=0x.. born=<0|1> paged=<0|1> made=N left=N` (queue regex). `left > 0` is a FAIL line.
  Household rule: this makes the picked household's own Sims exist as in vanilla (page-in and reinstatement, no skip or fake), so no
  exemption question. Put the decision (which members to make) in a pure core function with selftests and mutants.
  Also do the same in `PlayBinHook` only if its lot is born (a bin family moves onto a born lot): `Lot.MoveIn` already pages in via HlPageSync, so probably not needed; check.
- Queues still to write: `rc1219-B-bp`, `rc1219-B-bpfar` (bp / bp-far-search-clouded, two loads, regex on the play-pick line and on `live True`).

## Next agent: start here
1. Reserve counters/versions via `ts3-agent-merge` skill before building.
2. Verify the bug-1 hypothesis statically, then fix + selftest + mutants.
3. Bugs 2 and 3, R12 check (`git branch -a --list '*redemptor*'`), queues, builds.json, PLAN line, gate-check, push to dev.

## Pass 3 (bug 1 build, 2026-12-17, context stop at ~140k)
- Step 1 result: the 12-16 Dalexlol ts3native.log is NOT on this machine (only his #1084 comments): `far-held-load` for Floodgate's Sims is [inferred], not confirmed. The `[none]` Sims in his `play: still waiting` line fit it. The new play-pick line shows it in the next run (`made=N`).
- BUILT [compiles with build-fixes.ts, TS3_REF_DIR=<main game-copy>/assemblies]: `CloudedPlayPickCore.cs` (pure: Action/MakeAfterWake/Owed/On/Line), `CloudedPlayPick.cs` (`Fixes.PlayPickPageIn`), call in `PlayTrace.cs PlayExistingHook` after `PwLotWhole`, before `PlayExistingOrig`. Switch `kCloudedPlayPick` (default true, clouding fix; also in build-fixes.ts TUNING_XML). Page-in = `CloudedHomesCore.PageBefore` with `HlPage`, kHlTries; residents: far-held/stub -> `Ft4Wake(d, KScope)` (no new T4 kind: kK changes the counter layout), else `UdRsMake`; eligibility = `UnloadDesimCore.Reinstate(..., player=false, ...)` (with no active household IsPlayerDesc answers household for all: the G2 case). Line: `cloudedborn: play pick lot=0x<16hex> born=<0|1> paged=<0|1> made=N left=N` (`left>0` = FAIL).
- Selftest `tools/selftest/playpick/run.ts` (registered in selftest-all.ts): 18 cases, wiring, regex case, mutants 11/11 killed.
- STILL TO DO: (a) counters/versions via ts3-agent-merge (no counter slot used by this change); (b) builds.json `ts3fixes.rc1219-golive-hold-1217` (build is in scratch only; rebuild to `build/` and `builds.ts register --lineage`); (c) queues `rc1219-B-bp`, `rc1219-B-bpfar` (two loads; regex on the play-pick line with `left=0`, `live True`, `scriptErrorsMax 0`, `gateBranch bugfix/rc1219-golive-hold`, regexCases), dry-run; (d) full `node tools/selftest-all.ts` + the householdexempt sweep (my shell calls no IsPlayerDesc/HouseholdExempt; the sweep may flag the `UnloadDesimCore.Reinstate` line: add to sites.json class `vanilla` if so); (e) docs/51 entry for the cause; PLAN line; gate-check; (f) PlayBinHook not changed (Lot.MoveIn pages in via HlPageSync when homes-at-load is on) [inferred].
- Risk: the page-in is synchronous but CbPageIn can defer (lag/flush); then `paged=0` and the Sims stay queued (UdReinstateLaterTick), so `left>0` shows in the queue; not a retry. Wake kind KScope is a mislabel in farsimt4 counters only.

## Pass 4 (2026-12-17)
- Gap closed: `CloudedPlayPickCore.WaitMore` + a spin loop in `PlayPickPageIn` retries `HlPage` every 20 ms while the lot is still born, hard ceiling 60 s (no Thread in this mscorlib: spins on `CbNowUs`). Past it `left>0` = FAIL. Selftest playpick: 14/14 mutants.
- Build `ts3fixes.rc1219-golive-hold-1217` (lineage rc1219-golive-hold) in builds.json; package staged as `game-copy/ts3fixes.package.rc1219-golive-hold-1217` (main checkout game-copy).
- Queues `tools/harness/queues/rc1219-B-bp.json` (repro clouded-born-bp), `rc1219-B-bpfar.json` (repro farsim-search-clouded). Dry-run: only the three pins fail (the clouding-1216-main asi/ini/agent set is not staged on this machine); the merger stages it. No `live True` regex: no stable log line for it found; the `play: still waiting` forbid and `left=0` require carry it.
- No new counter slot: no reserve needed. docs/51 sec. 864, PLAN line written.
- Still to do: bugs 2 and 3, queue `rc1219-B-ss`, mutation record, gate-check, push.

## Pass 5 (2026-12-17, context stop at ~118k)
- Design check [verified, code read]: CbPageIn's defers need the sim thread. `script-handles` cause: the destroyed object's script handle goes at the next ScriptTick (CloudedRecloud.cs RcDropPending comment, 0xD745A0 queues / 0xD80BC0 drains); `native-event` defer waits for CbStep (CloudedVenues.cs NevDeferPageIn). Only the `settle` cause (1 s since flush) is time-only. A spin on the sim thread could never clear the first two: the pass-4 spin was broken by design.
- Fix: `PlayPickPageIn(lotId, play)` now takes EA's PlayExisting as a delegate and runs it exactly once. Lot in after the first sync try: as before, inline. Still born: a `LoopTask` (the PwGuarded/PwLotIn pattern: the hook is not a task, PwLotWhole comment) waits with `Simulator.Sleep(0)`, `HlPage` every kStepMs, ceiling kCeilingMs (60 s), then `PpMake` + play; past the ceiling play still goes on with `left>0` (FAIL line). `sPpGen`: a newer Play press takes over, the older task quits without playing. Core (`WaitMore`) unchanged.
- Selftest playpick: wiring checks for the yielding task / no CbNowUs / play-once; 14/14 mutants killed (core unchanged). Compiles (`tools/setup/build-fixes.ts`, TS3_REF_DIR=main game-copy/assemblies).
- $TEMP/st2.log: 311 PASS, 0 FAIL; no householdexempt flag: sites.json unchanged.
- STILL TO DO (next agent): `node tools/selftest-all.ts --changed`; rebuild to `build/` and re-register `ts3fixes.rc1219-golive-hold-1217` (`builds.ts register --lineage rc1219-golive-hold`, sha changes); `gate-check --record-mutation mods/ts3fixes/src/CloudedPlayPickCore.cs --killed 14`; `gate-check --branch bugfix/rc1219-golive-hold --json`; bugs 2 and 3, queue `rc1219-B-ss`.

## Pass 6 (2026-12-17, gate pass)
- `selftest-all --changed`: 311 PASS, 0 FAIL (stamped). Build rebuilt from 4761c62d46; `ts3fixes.rc1219-golive-hold-1217` re-registered in builds.json, sha256 d0619bd7fccb... (was 80991eb2...), lineage rc1219-golive-hold. Queues rc1219-B-bp and rc1219-B-bpfar pin by build name, so no queue edit was needed; dry-run fails only on the three unstaged clouding-1216-main asi / ini / agent pins (expected).
- Mutation recorded: CloudedPlayPickCore.cs killed 14, survived 0.
- Bugs 2 and 3 and queue `rc1219-B-ss` (named in Pass 5 "STILL TO DO") belong to lane `bugfix/rc1219-ss-vnrungate` (B2), not this lane (B1). Nothing left here but the merger staging the clouding-1216-main set.

## Stopped 12-17 night
- Head 9aa01c37c8 (pushed). UNCOMMITTED in worktree: builds.json entry renamed to `ts3fixes.package.rc1219-golive-hold-1217` (queues pin that name; was `ts3fixes.rc1219-golive-hold-1217`), regexCases entry for "cloudedborn: play pick threw" added to rc1219-B-bp / rc1219-B-bpfar. game-copy/ts3fixes.package.rc1219-golive-hold-1217 overwritten with build/ts3fixes.package (sha d0619bd7..., was stale 80991eb2).
- Gate (`--base dev/integration/clouding-1216-main`, run ~7 min, `--json` stdout lands in file only at end) FAIL rows: selftest (no stamp for tree 2aa5c2cfe5), mutation (tools/selftest-all.ts, tools/setup/build-fixes.ts: one-line edits, no records), docs (fix-ledger.jsonl not touched), build+queues (unregistered pin: fixed above, regexCases: fixed above, dry-run not re-verified).
- Next: re-run dry-run of both queues; `node tools/selftest-all.ts` once; record mutation (or justify) for the two tools files; add fix-ledger row; commit, push dev; gate --base again.
