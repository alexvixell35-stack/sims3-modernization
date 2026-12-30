# Independent review of merge/cand-1212e-ea-1213 (2026-12-13)

Branch `bugfix/cand-review-1213` off `merge/cand-1212e-ea-1213` @55f895768. Not folded. NOT RUN in the game.
Scope: diff `401ae1a9d..55f895768` in `mods/` and `native/` (42 files). The reviewed worktree was not edited.

## Verdict
No fault found that must stop the merge. Two faults fixed in the first round, F-D, F-E, F-B and two merge faults in the
second; F-F is open.

## Fixed on this branch (failing offline test first, one commit each, EA 1.69 and Steam 1.67 compile)
1. `a88d4a181` **K4 rest, approach wake of an evicted household** [proven by reading]. `Ft4Frame` (FarSimT4.cs) woke a
   record on approach without asking the home or the bin; G3 dropped such records only before a flush and only with a
   placeholder. Sequence: far or clouding take of an NPC resident, player evicts the household in Edit Town, camera
   comes near the stored spot: a body is made for a household in the game bin. Now `Ft4Frame` runs `Ft4DropHomeLost`
   before the wake loop once a real second, and a take is dropped when its household has no home and is in the bin
   (`EventCrowdCore.Evicted`, after `IsPlayerDesc`). A homeless townie take is not in the bin and stays.
   Test: `node tools/selftest/farsimt4/run.ts` (4 pins), `householdexempt` 520 sites.
2. `d1577464a` **desimrefs gone pass: one alarm walk per Sim** [structure proven by reading, ms not measured].
   `DhReport` read every Global alarm through reflection once per Sim gone in a frame, with both switches off too (the
   DEADREF detection is always on). Now once per pass; read again only after timers were really ended.
   Test: `node tools/selftest/desimrefs/run.ts` (35 of 35).

## Second round (coordinator, same day): the open findings and five merges
Fixes, failing offline pin first, one commit each, ts3fixes compiles against EA 1.69 and Steam 1.67:
- **F-D fixed** `0f3d819fc` [sequence proven by reading and EA's IL, not run]. EA makes a missing member only at the switch
  (`Household.PrepareToBecomeActiveHousehold`, one caller `PlayFlowModel.ActivateSimScreenMaskedFuncFromHousehold`, same IL
  in both editions). A save between the switch and `DsHouseholdTick`'s make (Edit Town, buy mode, one make a second) wrote
  a household member with no Sim. `DsBeforeSave` now does the tick's two steps itself (`DsHouseholdSave`). A member still
  without a Sim is named: `desimsave: ERROR household member has no Sim in this save sim=`.
- **F-E fixed** `049cc0409`: `LgHostsBack` counts footpath searches, not found spots (cap 2 per EA call).
- **F-B fixed** `9bbe41d6a`: the walk-off tick and the urn ghost ask `DhKeeps` only on the frame the body would go. A miss is
  still never remembered, so the answer on that frame is as fresh as before.
- **F-C not a fault to fix** (comment only). Deciding after `RcObjectsRefusal` would let that function page a live placeholder
  out with the lot as a plain object (it passes every test there). In the current order the record is a take on a loaded lot
  until the next pass; the Sim is never lost.
- **F-F** stays open: one EA 1.69 run must read the `CbStarted` line.

Merges, three-way, one commit each, in this order:
1. `bugfix/far-park-crowd-1213` (bcd2e6801) `b6fcccb9c`. The merged tree did not compile: `LaForce` (farsimaway, candidate)
   called `LgVenue` with the old signature; repaired in the merge. Ledger ids V-1213-30 .. I-1213-37 of the branch were taken:
   now 40 .. 47 (ledger, its handoff, its PLAN line). Two faults where it meets farsimaway, fixed in `9a8de7918`: the
   venue-first floor ended early when only away Sims could come (`&& !LaOn()`), and an away Sim brought for a venue was not
   marked as a venue wake (a refusing venue would draw every away Sim).
2. `bugfix/clouded-deeds-1213` (cf7147515): ledger conflict only.
3. `bugfix/ini-recloudkeep-1213` (9b166e9a5): clean. `cloudedini` green on the merged tree.
4. `bugfix/beside-skip-on-ea-1213` (cf4f01ba9) `963b3710c`: ledger conflict only. Checked in both exe images: the transform
   context vtable has exactly 9 slots (Steam 0x0104486C, EA 0x0108F87C), slot 3 is 0x95AD70 / 0x95B480. BesideSkip defaults
   unchanged. Native not compiled on this branch.
5. `045adaf24` of the candidate.
Not merged, as told: `feature/rabbitholecloud-on-1213`, `bugfix/beside-skip-ea-default-1213`.

Self-check repairs (the candidate's selftest-all had 7 FAIL, none in player code): fix-repro-check exemptions and the
farsim-search-clouded case (fixes-require failed on the same), the sweep-* block last in repros.json, proven-fixes excluded
block, desimrefs classed SLOW, selftest-lock short TEMP (from a79e5cfbb), and dryrun-memo: its real cause was that
`matchRule` got a `budget` argument, so the memo had been off in every dry run.

## EA behaviour checked in both editions (own IL reads, System.Reflection.Metadata)
Verified, EA 1.69 and Steam 1.67 identical:
- `Sim.Placeholder` of the exact type is made only through `Placeholder.Dematerialize`, called only by the age-up NPC
  situation; the caregiver placeholder is its own type. So the G1 belt cannot destroy an EA placeholder.
- `Sim.Dispose` (same IL in both): sets `SimDescription.CreatedSim = null` first, never clears `mSimDescription`, tells
  the reserved vehicle and `sAllSituations`. The wait-for-dispose and scope reads of FarTake and DhTick hold.
- `Situation`: `mChild`, `mParent`, `sAllSituations`, exit flag set up the chain, `Exit` clears no Sim field, `PostLoad`
  drops exited ones. DhRoot and DhStored hold.
- Reflection names: `AlarmManager.mTimers` (dictionary of lists), `Timer.CallBack/Handle/ObjectRef`,
  `LoadSaveManager.mObjectGroups`, `Simulator.GetProxy`, `ActiveNodeBase.Owner`, `Bin.Singleton.Households`.
- `BinCommon.CreateActors` instantiates only a description with no `CreatedSim`: a dropped record does not block a later
  move-in of the binned household.
Not checked by me (the authors claim both editions): the object group's `mObjects` field (a miss leaves the roster "no",
so the fix does less, never more), the EvictHousehold / `Bin.StoreHousehold` chain, `PrepareToBecomeActiveHousehold`,
`CarOwnable.OnReservingSimDisposed`, the native addresses of sec. 231 and the BesideSkip bytes in the EA exe.

## What was read
Fully: the whole diff except the parts below; DesimRefs.cs, DesimRefsCore.cs, DesimSave.cs; the changed functions of
FarSimT4.cs, FarTake.cs, UnloadDesim.cs, CloudedBorn.cs, CloudedCore.cs, CloudedIdentity*.cs, CloudedRecloud.cs,
CloudedSaveBarrier.cs, EventCrowd.cs with their callers.
Not read: FarReproChecks.cs and FarReproCore.cs (harness, function list only), the PatchHandlers.cs name lists,
`native/` beyond the clouded.cpp diff lines (no exe bytes compared). Of the lane handoffs only cand-1212e-ea-1213.md
(first half) and travel-save-graves-1213.md were compared; both agree with the code as read.

## Not run
No native build, no `selftest-all`, no mutants, no game job (machine busy with the chain). Run after the chain:
`node tools/selftest-all.ts`, then `node tools/selftest/desimrefs/run.ts --mutate`.
Game proof of fix 1: evict an NPC household with a held resident, move the camera to the home; expect
`farsimt4: N placeholder record(s) dropped, the household has no home` and no body.

## For Rodney
- Nothing here ran in the game. F-D changes what a save does for the active household (it makes a missing member): it
  wants one game check (switch to a family with a fading member in Edit Town, save there, load).
