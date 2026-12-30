# Handoff: houseboat SAILING clouding lane (2026-12-11)

Branch `feature/clouded-hb-sailing-1211` (worktree `.claude/worktrees/clouded-hb-sailing-1211`, game-copy junction linked) off dev
`feature/far-clouding-1208y-1211` @e4c464d6f. Design: docs/394 (§15 = this lane). Ledger docs/51 §811. Reserved: ts3fixes
6251-6264, native v236 `0x6D14-0x6D2B`. Lane announced on dev PR #3.

## State: STOPPED for main's go (coordinator 12-11: evaluate the hybrid before building T1+)
Done: T0 static RE (docs/394 §15.2); hybrid evaluation (§15.3); `HbSailCore.cs` rules + `tools/selftest/hbsail` (design-neutral
parts: gate, tables, double-book guard, seen-save policy, alarm odds; the path/ETA part is only needed by the §2.4 design); the
`HouseboatVisual` alignment fix (`clouded-hbvis.inl`, compiled + native selftest ok, not registered, not run).

**Action for main now:** the 28-hbdock queue runs `HouseboatVisual=1` on the 1208y set, which has the unaligned `movaps` bug
(§15.2). Expect `hbvis fault` / stand-down on odd capture rows. Fold the fix into the 1208y set and repin, or accept a FAIL there.

## Decision for main / Rodney: hybrid (recommended) or §2.4 native per-frame design
| | Hybrid: live hull (keep row), deck + dock clouded | §2.4: hull pages out, moving imposter |
|---|---|---|
| Sailing | EA's driverless autopilot (`LeavePort(null)`, `SetPortGangway`, `ReturnToPort(null)`) | our waypoint replay |
| Path recorder T1 | not needed | needed (1 IP recording run) |
| Per-frame transform | none if I-811-3 holds; else one pose call per frame | native per-frame driver |
| Arrival override T5 | not needed (EA docks the live hull; the unit re-forms at the new port, §14.3 pairing) | needed, new EA state |
| Stand-in alarm (Q5) | still needed (EA's alarm needs a crew Sim on the lot), but only triggers EA's path | needed, triggers our trip |
| Saves | EA state (live hull); deck pages in via save-complete | finish/override before every save |
| Risks | live hull over a paged-out lot: any hull `Dispose` deletes the lot (guard needed); I-811-3 unproven | more code, I-749-8/10 unproven |
| Memory gain | hull object stays (10 hulls on IP; small) | hull out too |
| Estimate | ~5-6 builds, 4 runs | ~10-14 builds, 7 runs |

Pushback: none on the hybrid. The per-frame design wins only if I-811-3 fails (EA drops the renderer of a clouded lot); then the
hybrid still keeps EA sailing and needs only the per-frame pose of §15.2 bound to the live hull's pose (no path recorder).

## Option C (Rodney 12-11) evaluated: docs/394 §15.4
C1 (stand-in object with the baked model) reduces to B: the bake is already a lot-id-keyed model resource in group `+0x264`,
which EA links to the hull; a game object on top only adds save and household risk. C2 (deck clouded only while unseen, page
in near the camera) is the fallback if H0 fails. **Recommend B, then C2, then A.**

## Remaining tasks in order (hybrid)
1. **H0 RUN FIRST (IP, 1 job):** keep one NPC hull live with its deck + dock clouded (`ImposterVeto=1`), force a driverless sail from a
   ts3fixes test step, read back `+0x3D5`/`+0x2A8`, the attach and a screenshot; arrival `SetDocked`. Decides I-811-3 / I-811-4.
2. **H1 keep kind 5 (hull of an NPC unit):** keep row for the hull (docs/413 keep rows; base on `feature/clouded-pins-keep-1211`,
   which holds kind 4 gangways, not on this dev base yet), deck + dock cloud; `Dispose` guard (`hbsail: hull-destroy-blocked`).
   Household gate: `HbSailCore.Gate` with `Fixes.HouseholdExempt` / `HhExempt`; unknown scope = household.
3. **H2 stand-in alarm (Q5)** on clouded NPC boats with EA's odds, then EA's driverless path; destination via keep kind 4
   (the port pages in at `SetPortGangway`, docs/370 §217.3). Double-book fix switch `kHbDockDoubleBookFix` (Q3, default ON):
   re-test `IsUnoccupiedPortLot` in the same tick before `SetPortGangway` (our trips; EA's player `MoveToPort` would need an
   interaction replacement: decide).
4. **H3 seen save / household target (Q1):** wait for the dock up to 30 sim-min, then snap (EA placement calls, §15.2).
5. **H4 visual fallback** only if H0 fails: C2 (page the deck in near the camera, seen-NPC 2 s rule); A's per-frame pose last.
6. **H6 helm proxy (docs/394 §15.5):** one ts3fixes definition on the live hull while the deck is clouded, household / selected
   Sims only: lists the helm's sail entries, a pick pages the unit in (household target page-in, ~5 s edge wait), re-lists on the
   real helm and pushes the matching entry as vanilla.
7. **H5 T8** move dialog: kept gangways already list correctly (kind 4); check `CbPageAll` with a sailing hull.
8. Queues (IP, `independentJobs: true`, reachability dry-run): NPC boat sails while clouded; seen-save mid-trip; household boards an
   NPC boat; save/load roundtrip; double-booking fix. Chain `probe-out/queue/backlog/29-hb-sailing.sh` (waits for 28-hbdock END,
   then no chain/game job), armed detached.
If main picks §2.4 instead: T1 path recorder, T3 per-frame driver, T4, T5 + I-749-12, T6, T8, Q5 alarm (docs/394 §11), `HbSailCore`
already has the path/ETA rules.

## Session 3 (12-11): steps 1-4 + H0 probe BUILT (docs/394 §15.6), compiled; stopped at the context cap. TODO next agent, in order:
1. Selftests: `--changed` timed out at 590 s with 2 FAIL to fix first: `tools/selftest/keepidentity/run.ts` ("IC version 12 both sides":
   bump its expectation to 13) and `tools/apply-tuning-gate.ts --self-check` (likely the two new tunables need gate rows). Rerun, then
   the full locked run (no pipe into tail).
2. Rebuild in the worktree (managed `node tools/setup/build-fixes.ts`; native via a .cmd wrapper with `Start-Process` + BelowNormal
   into `build/native-hbs1211`), register `ts3native.asi.clouded-hb-sailing-1211` / `ts3fixes.package.clouded-hb-sailing-1211` with
   `node tools/builds.ts add` (ini + agent: reuse `*.clouded-cost-1208y`).
3. Queues from `tools/harness/queues/clouded-hbdock-ip-1209-1208y.json` (repros id `clouded-hbdock-ip`), `independentJobs: true`:
   H0 first (read-back regexes `hbsail: H0 lot=0x[0-9A-F]{16} hull=0x[0-9A-F]{16} bits=`, `settings on: (.*, )?kCloudedHbSail(, |$)`,
   `0.36.342-hbs1211`), then the sail jobs; allow `census=differs` at the old dock only in these jobs (no keep kind 4). Reachability dry-run.
4. Chain `probe-out/queue/backlog/29-hb-sailing.sh`: wait for the 28-hbdock END, then no chain or game job; arm detached.
Decisions from main (12-11): mid-trip save snap OK; labels = EA's own GetInteractionName (done); no keep kind 4.



## Session 2 (12-11, Rodney picked B + double-book switch covers EA's player Move to Port, default ON): design pinned, NO code yet
Stopped at the context cap before writing code. Everything below is read [verified, decompiled / source] unless marked.
- **Do not merge `dev/feature/clouded-pins-keep-1211`** (124 commits apart, conflicts). Keep kind 4 is absent here: H0 and the
  sail queue pick a LIVE unoccupied destination port (`Helm.GetRandomValidPortForHousehold` lists live gangways only).
- **Hull keep row (no new keep infra):** `HbBuildUnits` (CloudedHouseboats.cs:87-89): for an NPC-owned hull (owner != null, not
  household, `HbSailCore.Gate` ok) record unit -> {hull, gangway}. `HbMarkUnits` (:284-301): for the port row of such a unit OR
  `CloudedCore.kFlagKeeps` into the Mark(1) flags, then `CloudedIc.Mark(6, lot, obj)` for every dock object except hull, gangway
  and their children (same as CloudedBorn.cs:582-587), and SKIP the Mark(10) visual capture (hull is live). Vacant boats stay whole.
- **Hooks (Patch(type, name, hookType, "XHook", "XOrig"), instance pattern `(Houseboat)(object)this`, CloudedBorn.cs:2584):**
  `Houseboat.SetPortGangway` double-book guard (all callers incl. EA MoveToPort.Run Helm.cs:543-547; refuse only when another live
  hull's own `GetPortGangway()==g`, pass that id as gangwayHull to `MayClaimGangway`, else stale back-refs block legit moves;
  refused = hull keeps its old port, EA's ReturnToPort continuation sails home); `Houseboat.NpcMovePortCallback` (private) stand-in:
  call Orig (re-arms, returns: no crew on a born deck), then if deck born (`CbIndex(hbLotId)>=0`) mirror EA (:2168-2203): roll
  `HbSailCore.Fires`, dest `Helm.GetRandomValidPortForHousehold`, else at sea -> own port; `Houseboat.Dispose` (:1388, deletes the
  lot) -> `HbPageUnit(lotId, HbUnitBorn(lotId), "hbsail hull dispose")` first. Install from Fixes.cs:571 next to ApplyCloudedBorn.
- **Trip task:** `Simulator.AddObject(new LoopTask(...))` (PlayTrace.cs:27): Docked -> `LeavePort(null)`, `SetPortGangway(dest)`,
  `ReturnToPort(null)` (driverless, Houseboat.cs:1663). Snap = `CancelAutopilot()`, `CurrentRoute.Stop(StopMode.kStop_Soft)`,
  `SetPosition/SetForward(g.GetPositionOfSlot/GetForwardOfSlot(HouseboatUtils.GetInfo(Size).DockingSlot))`, `SetDocked()`
  (Gangway.cs:178-185). Save hook: `CslBeforeSave` (CloudedSaveLoad.cs:277), call first; a save cannot advance sim time, so
  save = snap (decision for Rodney); household target / helm hand-off = wait <= 30 sim-min, then snap.
- **Helm hand-off:** EA helm sail entries `Helm.MoveToPort.Definition` (public), `ReturnToPort` / `GoCruising` Definitions are
  PRIVATE: match by `GetType().FullName` from `helm.GetAllInteractionsForActor`. Test/push pattern BathroomWait.cs:187-192.
  Proxy `Houseboat.HouseboatProxy` lists `GetPreferredHelm(actor, houseboatLot)` (Helm.cs:392-401). Labels English-only (shortcut).
- **Native H0 probe:** add Mark op 14 before `if (!g_clMarkFor[0])` (clouded.cpp:2224), body in clouded-hbvis.inl: bits 1 renderer
  (`ClFindLot(lot)+0x364`), 2 byte +0x3D5, 4 +0x2A8/+0x2AC == hull, 8 link +0x2A4, 16 link +0x80 translation (floats 12-14) ==
  hull scene obj (`CL_HBV_SOM_FIND`) within 0.05 [layout inferred], 32 hull scene obj found; `__try` -> -9. Bump `CL_IC_VERSION`
  12 -> 13 (clouded.cpp:75), version "0.36.342-hbs1211"; native v236 counter slots unused unless H0 fails.
- Tunables: Instantiator.cs ~614 + tools/setup/build-fixes.ts:334 (`kCloudedHbSail`, `kHbDockDoubleBookFix`, both True per
  Rodney 12-10 clouding-all-on and 12-11 Q3). Langversion 5 (no `?.`, no `$""`).
- Queue template: tools/harness/queues/clouded-hbdock-ip-1209-1208y.json + repros.json id `clouded-hbdock-ip` (index 1467);
  hold the fill with `CloudedBornCheck("hold")` right after Play of game 2 so units stay born. Counters 6251-6264 plan: trips,
  refused, arrived, failed, save snaps, hh waits, hh snaps, rolls fired, double-book refusals, dispose page-ins, hand-offs pushed,
  hand-offs dropped, H0 probes, sail units kept.

## Session 4 handoff (12-11): FIRST STEP for the next session (coordinator decision, no code written yet)
Lenovo's pins kind 4 (dev `feature/clouded-pins-keep-1211` @02870d6d3) also hooks `Houseboat.SetPortGangway`; Lenovo OWNS that hook.
Our double-book guard (`kHbDockDoubleBookFix`, `HsHullHook.SetPortGangwayHook` in CloudedHbSail.cs, patched in `ApplyHbSail`) must become a
call inside their hook, NOT a second swap of the same method. Do this before any merge of the two branches: drop our `Patch(typeof(Houseboat),
"SetPortGangway", ...)`, expose the guard as an internal static (hull, gangway) -> bool, and call it from their hook when `kHbDockDoubleBookFix`.
Done this session: tuning-gate fix (ApplyHbSail in ApplyTuned), builds registered (ts3fixes/native .clouded-hb-sailing-1211, 0.36.342-hbs1211),
HbSailCheck test entry (status/sail/helm), repros clouded-hbsail + clouded-hbsail-h0, queue clouded-hbsail-1211-hbs1211 (H0 first; dry-run 0 reach errors),
keepidentity selftest at IC 13, backlog script probe-out/queue/backlog/29-hb-sailing.sh (watchdog starts it; setsid is absent in this shell).
Open: the first-world-load fallback of ApplyTuned adds HsWorldLoaded after that load fired (app-startup path is the normal one).
Selftest: full locked run last had 2 lane FAILs, both fixed here (swap-stack-audit csv recomputed for the 3 hbsail swaps; householdexempt sites.json +10 CloudedHbSail.cs entries); rerun `node tools/selftest-all.ts` (takes >10 min: use run_in_background, no timeout 590) to confirm 0 FAIL.
