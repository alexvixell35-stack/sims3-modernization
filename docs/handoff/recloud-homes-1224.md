# recloud-homes-1224 handoff (2026-12-24, second agent)

Branch `feature/recloud-homes-1224`, not pushed, not run in game. Needs fold.

## Done
- `kCloudedRecloudHomes` default ON, household checks repeated at the commit, per-cause skip tally.
- Native and managed compile; recloudtrigger 203 mutants killed, 0 survived.
- Late-spawned resident: covered by existing page-in hooks (docs/416 sec. 6), no code change.
- Build `ts3fixes.package.recloud-homes-1224` (tuning acd1fac6176e, from 322bfc317f). Queue `tools/harness/queues/recloud-homes-1224.json`, dry run rc 0, pins thirdfold1223t-steam167 asi/ini/agent.

## Left
1. Owned-object count from lane household-leftovers-1224: add it to the `RtCounts` output (`mods/ts3fixes/src/CloudedRecloudTrigger.cs`) or as a step beside `same(...)` in `tools/harness/gen/recloud-auto-visits-1212.mjs` (regenerate the homes entry in repros.json in place), then rebuild and register.
2. selftest-all, gate-check (incl. `--record-mutation`), fix-ledger row if the gate asks, push.
3. The dry run created a `game-copy` junction in this worktree: remove the worktree only with `tools/harness/cleanup.ts worktrees`.

## Rule review of 11c081879b: PASS, five minors (2026-12-24, third agent)
1. `UnloadDesim.cs:671-683` (suspected): `BeforeEnter` ignores a failed or deferred page-in; `RtHomesOn` does not require the `Instantiate` hooks patched.
2. `CloudedVenues.cs:204` (verified): arrival guard installed only with `kCloudedVenues` on, against `CloudedArrive.cs:13`.
3. `CloudedRecloud.cs` `RcObjectsRefusal`/`RcFacts` (suspected): no fire check seen for an empty NPC home.
4. `gen/recloud-auto-visits-1212.mjs` (verified): save only after the home is back; need save+reload with `home-outs` >= 1, also several homes out.
5. Same file `SAME` (verified): new NPC household or added object fails falsely; match `new=[0-9]+`, objects `lost=0`.

## State after the third agent (2026-12-24, context limit)
Fixed: unloaddesim test compile (C# 5, pre-existing at 11c081879b); minor 1 (`sUdInstOk` in `RtHomesOn`); minor 2 (`ApplyArrivalGuard` always, `sCaGuardOk` in `RtHomesOn`; saves can now hold a `VnSim` frame with venues off, savedstacks path as v0.3.4); minor 3 (no fire check found, "lot on fire (retry)" added).
`BeforeEnter` still ignores a failed/deferred page-in; the arrival guard (retry next tick) is the backstop [inferred].
Left:
- Minor 4 and 5 (`gen/recloud-auto-visits-1212.mjs`, `RtCounts` `lost=N`, regexCases, regenerate repros.json entry).
- Unchecked review points: parties/services read again at commit; mail, bills, cars, plants, death elsewhere, story progression for a home that is out; `CbPageInForSave` with several homes out.
- Compile (nothing compiled since fix 1), register under a new name, repin, dry-run; selftest-all. `recloud` selftest after fix 3: rc 0, 205 of 205 mutations and 45 wiring mutations caught.

## Fourth agent (2026-12-24, stopped at context limit; no source changed)
`recloud` selftest on c919f5a6f0: 205/205 mutants caught, 45 wiring mutations caught, 52 sites pinned (log rc.log in temp).

Open review points, read from code (not run in game):
- Parties/services: Sims are read again at commit (`RtNpcHold`, CloudedRecloudTrigger.cs:362, called from CloudedRecloud.cs:1671/1747) [verified]. Service requests and script refs are read only before the job (CloudedCensus.cs:229-235) [verified]; NPC party hooks page in only a lot already out (CloudedSpawnerSweep.cs:134-141) [verified]; a start inside the job window relies on the arrival guard [inferred].
- Mail: carrier and newspaper serve household lots only (CloudedCensus.cs, comment on `CldServiceRefers`) [inferred]. Bills: active household only [inferred].
- Cars: a household-owned vehicle holds the lot (`CldHeld`, CloudedBorn.cs:793) [verified]; NPC cars page out with it [inferred].
- Plants: catch-up exists (CloudedCatchUp.cs:462), not traced on the re-cloud path [inferred].
- Death: a household move-out pages in first (`Lot.MoveOut` hook, CloudedBorn.cs:375) [verified]; urn placement for a resident dying elsewhere not checked. Story progression: MoveIn, MoveOut and NPC pick hooked (CloudedBorn.cs:374-376) [verified].
- `CbPageInForSave` (CloudedBorn.cs:3070) is a harness op that skips every occupied lot: it never picks a home [verified]. Do not use it in item 4.
- Arrival guard: `BeforeEnter` ignores the page-in result (UnloadDesim.cs:671) [verified]; `VnSim.SetLotHook` calls `CaArrive` (CloudedVenues.cs:340-392), which pages in and retries 300 ticks (CloudedArrive.cs `CaStep`), live state only. Claim holds by reading, not tested.
- No defect fixed; none found that is clearly real.

Next, in order:
1. Compile.
2. Item 5: `RtCounts` (CloudedRecloudTrigger.cs:681) add `lost=N` = `RecloudCore.Missing(snapObjs, objs).Count` (check argument order); in the gen file `SAME` = `^recloud-auto: counts objects=[0-9]+/[0-9]+ classes=[a-z]+ lost=0 sims=[0-9]+/[0-9]+ gone=0 new=[0-9]+`; add regexCases, a recloudtrigger wiring mutant.
3. Item 4: gen file `homes` steps: `save_game` + reload while `home-outs` >= 1 (before the resident returns), and a second home out before a save (only JHOME exists as a test home now; pick another).
4. Earlier left item 1 (owned-object count of lane household-leftovers-1224) still open.
5. Register under a new build name, repin, dry-run, docs index, PLAN.md, full selftest-all, gate-check.

## Fifth agent (2026-12-24, stopped at context limit)
- Compile clean at a1d10bc8d1. Item 5 (`lost=N`) and item 4 (repro `recloud-auto-homesave-sv`, job `sv-rcauto-homesave-1224`) done, 63cdc29ea5; recloudtrigger 210 mutants killed, 0 survived.
- Build `ts3fixes.package.recloud-homes-1224b` (lineage `recloud-homes`, so it repins nothing else), queue repinned, dry run rc 0. Docs 0b01b4391d.
- Next: `node tools/selftest-all.ts --max-hours 1` (started on 0b01b4391d, not finished when this was written; rerun), then `gate-check.ts --branch feature/recloud-homes-1224` with `--record-mutation`.
- Open: two homes out at one save; urn placement for a resident of a paged-out home who dies elsewhere; owned-object count of lane household-leftovers-1224; minor 1 (`BeforeEnter`) covered only by reading.

## Selftest FAILs fixed (2026-12-24)
- `faron`: `cloudedrecloudhomes` moved to `switchesOn` in tools/setup/far-on.json (default ON); two stale "off" comments updated.
- `rhcloud`: shape now requires `{ v = ...kWait; occupied = true; }`; three source mutants caught. Mod source unchanged.
- `faron`, `rhcloud`, `recloudtrigger` rc 0. Known from base, fixed elsewhere: `farlease`, `farview`, `interaction-sweep-report`.

## Sixth agent (2026-12-24): rule-review minors, stopped at context limit (f72a0c956b)
Merged bugfix/followup-fold-selftests-1224 (6a5cab2014); unloaddesim test conflict resolved to the bugfix side.
Done in f72a0c956b (NOT compiled):
1. `lost=` compares id:class census lines. Ids are kept by EA's lot load for objects in memory at the save (docs/370 D1, verified static); a script that rebuilds an object at load would read as lost (false FAIL, not false PASS).
2. `moved=N` (resident homeless, moved or in another household) and `residents=N`; repro requires `moved=0`, and `RcIsOut(home)` true directly before `save_game`; regex cases with failing ones; repros.json regenerated.
3. `ApplyArrivalGuard` returns unless `kCloudedVenues` or `cloudedrecloudhomes`.
5. Skip tally runs only with NPC homes on.
4. Documented, no code change [by reading]: `BeforeEnter` (UnloadDesim.cs:671) ignores a failed page-in, the Sim is still made. Backstops: `VnSim.SetLotHook` (CloudedVenues.cs:340) calls `CaArrive` (CloudedArrive.cs:44: household = sync page-in, unseen NPC = far take, else page in); `CaStep` retries 300 ticks with the page-in backoff; then the 1 s `CbScanBody` still sees a Sim on the born lot (SimsOn) and pages in or, for an NPC that may be de-simmed, de-sims it (kept, restored at page-in). Returning null from `InstHook` would break EA callers and could lose the Sim.
Checks on f72a0c956b content: recloudtrigger --mutate 212 killed, 0 survived; savedlanding ok (32 mutants); gen --self-check ok.

Left, in order:
1. Compile (managed), build a new package (suggest `ts3fixes.package.recloud-homes-1224c`, lineage `recloud-homes`), register, repin `tools/harness/queues/recloud-homes-1224.json`, dry run.
2. Run selftests rhcloud, recloudtrigger, faron, unloaddesim, recloud, and others that read the changed files.
3. Urn case NOT traced: resident dies elsewhere, urn placed on a home that is out. Start at game-copy/decompiled/Sims3GameplaySystems/Sims3.Gameplay.Objects/Urnstone.cs; our side: CloudedBornUrn.cs, `CbKeepUrnOn` (CloudedBorn.cs:277), `Lot.MoveOut` hook (CloudedBorn.cs:375).
4. `cloudedownedhold` in `RtHomesOn` NOT done: add `&& OhOn()` (CloudedOwnedHold.cs:22) at CloudedRecloudTrigger.cs:75, then update the two shapes for that line in tools/selftest/recloudtrigger/run.ts (line 43 area and its mutants).
5. Earlier open items above (two homes out, owned-object count, selftest-all, gate-check, PLAN.md, docs index).
No background runs alive. Not pushed.

## Seventh agent (2026-12-24)
- f72a0c956b compiled clean. `RtHomesOn` now also requires `cloudedownedhold` (`OhOn()`), shape and mutant added.
- Build `ts3fixes.package.recloud-homes-1224c` registered; queue repinned by hand, dry run rc 0.
- rhcloud, faron, unloaddesim, recloud (205/205), savedlanding, recloudtrigger --mutate (213 killed, 0 survived): rc 0.
- Urn traced (decompiled, read only): no EA path puts the urn of a resident who dies elsewhere on their home.
  - Grim Reaper and the death interaction place it where the Sim dies (GrimReaperSituation.cs:683, 1020; Sim.cs:27116). An NPC grave then goes to a mausoleum or is destroyed by EA (`HandleNPCGrave`).
  - Story progression puts it in a mausoleum inventory (KillSim.cs:199-205, KillRoommate.cs, AddGraveToRandomMausoleum).
  - The only "urn to home" path is return from travel (GameStates.cs:1960-1996), for the active household's home, which is never re-clouded (`Cb2HomeGate`, CloudedSecondMark.cs:232).
  - A household urn a player leaves on an NPC home keeps that lot in (`GraveHold`, CloudedOwnedHold.cs:29; now required by `RtHomesOn`). No code change for the urn.
- Left: two homes out at one save; owned-object count of lane household-leftovers-1224; selftest-all, gate-check, PLAN.md, docs index, push. No background runs alive.
