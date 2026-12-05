# 358. FarLight and the FarHold core: build notes (FO-3 part 1, FO-4 FarLight part) (2026-11-26)

Built, selftests pass, queues written and dry-run, NOT RUN in the game. Branch `feature/farlight-farhold-1126` (rebased on
master after the rule review). Specs: docs/350 (far-object machine, `FarLight`), docs/346 (hold hook), docs/351 (names),
docs/348 (lot hub gaps), docs/340 FO / MS rows. Ledger: docs/51 §627. This note only says what was built from them and
where the build differs.

**For the merger:** copy §7 into docs/351 §8 (a pointer is there), and regenerate the "next free" row of docs/registry.md
(`node tools/registry.ts fix-next docs/registry.md`): this branch's row says 1898+ and other lanes hold reservations.

## 0. Short answer

- **FarLight is built**: a lot past the far edge (200 m from the nearest viewer, docs/322 points) for 30 sim minutes,
  with no Sim on or near it and on no never-far row, skips `Lot.UpdateReactions`, `Lot.UpdateNumZombiesOnLot` and
  `Lot.UpdateDoorPrivacy`. Alarms, detail priority and display level run as EA wrote them. No model. Leaving FarLight
  is docs/350 L6: pulse timers reset, the skipped zombie time paid once.
- **FarHold core is built**: the owner table (parked lots, held Sims, one owner tag per id), Hook A on
  `AlarmManager.Simulate` for the parked-lot case, release on world quit, switch off, Edit Town and lot gone, the
  exemption re-read on every call. Nothing in play parks a lot yet (that needs the FO-4 model); a test entry parks one.
- **FarHub is built**: one registry of lanes, world load / quit order, the pause gate, a 2 ms frame budget.
- Six ts3fixes switches, all default off: `farhold`, `farholdshadow`, `farobj`, `farobjlight`, `farobjshadow`,
  `farobjpulseprobe`. With all off there is no task, no record and each hook is a generation compare and the original.
- Counters 1834-1897 (`fixes-1834`), agent names in camelCase as docs/351 §6. Selftests `tools/selftest/farhold`, `farhub`, `farobj`.
- Builds: docs/data/builds.json rows `ts3fixes.package.farlight-farhold-1126` and `ts3agent.package.farlight-farhold-1126`
  (the hashes are there; the copies in `game-copy/` carry the same names). No native change: asi and ini are master set m1126b.
- Queues: `farhold-farobj-correct-1126` (11 jobs, ~150 min), `farhold-farobj-time-1126` (ABBA BP / IP / SV, needs
  quiet machine, ~100 min). Both dry-run only.
- Not built: take mode for held Sims and pass-through timers, Hook B, `FarParked`, sidecar, `FarSave` (§6).

## 1. Files

| File | Lane | Content |
|---|---|---|
| `mods/ts3fixes/src/FarHoldCore.cs` | MS | owner table, conflict rule, pass-through set, Hook A decision. No EA types |
| `mods/ts3fixes/src/FarHold.cs` | MS | Hook A, `FarLotExempt`, the docs/351 §2 API, `FarHoldDiag` |
| `mods/ts3fixes/src/FarHubCore.cs` | MS | lane registry, event order, frame budget. No EA types |
| `mods/ts3fixes/src/FarHub.cs` | MS | world events, `FarHubPaused`, frame task, `FarViewerDist`, `FarHubDiag` |
| `mods/ts3fixes/src/FarObjModel.cs` | FO | lot record, states and transitions of the FarLight part. No EA types |
| `mods/ts3fixes/src/FarObj.cs` | FO | boundary pass, never-far rows, the three pulse hooks, pulse probe, `FarObjDiag` |
| `tools/harness/farobj-report.ts` | FO | per-arm pulse ms/s by distance band from `<tag>-ab-fixes.jsonl` |

## 2. FarHold and FarHub as built

Hook A (`FhAlarmHook.SimHook` on `AlarmManager.Simulate`), per call:

1. switch generation changed: re-read `farhold` / `farholdshadow` (every switch write and every world load bumps it);
2. parked set empty, or both switches off: the original;
3. the manager's lot id (`AlarmManager.mLotId`, reflection) is in the parked set: `FarHoldCore.Decide`:
   exempt lot = removed from the set and logged (docs/350 EP5), simulated; frozen = simulated; pass-through set not
   empty = simulated (take mode is not built); shadow = counted, simulated; else **not simulated** (docs/346 §3.2 step 2).

`FarLotExempt(lot)` is true for: no lot, a destroyed lot, the world lot, no active household, the active lot, the home
lot, no selected Sim, the selected Sim's lot, a lot a household Sim is on, a lot holding any Sim for which `IsPlayerSim`
is true (selectable or unknown scope), any exception. `[Experimental] HouseholdToo` is not read (docs/346 §3.6).

API (docs/351 §2), all on `Fixes`: `FarHoldSim` (always false here: take mode not built), `FarReleaseSim`,
`FarIsSimHeld`, `FarParkLot` (false when the switch is off, the hook is missing or the lot is exempt; in shadow the id
is tabled for counting and the answer stays false), `FarReleaseLot`, `FarIsLotParked` (false in shadow and for an
exempt lot), `FarReleaseAll(reason)`, `FarPassThrough`, `FarHoldDiag`. `FarHoldDiag("parkfar")` only takes a lot that is
not exempt, on no never-far row of the FarLight pass (§3) and empty. Without `AlarmManager.mLotId` Hook A is not patched
(logged) and FarHub still starts.

FarHub: lanes call `FarHubRegister(owner, load, flush, reset, step, lotGone)` once and `FarHubWant(owner, on)` when
their switch state changes. The frame task exists only while some lane wants it. Per frame: nothing while
`FarHubPaused()`; nothing in a frame over 25 ms (frame length from `SrcNowUs`), except that the 8th such frame in a row
steps with a 0.5 ms budget (the count restarts on a normal frame, on pause and on world quit; recorded in docs/331 §7
and docs/351 §4); else every lane's `step(more)` in the order FS, FO, LZ inside one 2 ms budget. World quit, travel, quit to menu: every flush, `FarReleaseAll(worldQuit)`, every reset. All switches off:
the same with reason `switchOff`, on the first running frame, then the task ends. Entering Edit Town: the same with
reason `standDown`.

## 3. FarLight as built

States kept: `GoFarPending` and `FarLight` have a record (lot id -> state, dwell start, lot circle); `Live` and
`Excluded` lots have none. Transitions of docs/350 §5.1 built: L1, L2, L4, L6, L11, L12, L13, L14.

The pass and its records run with `farobj` alone; `farobjlight` (or the shadow) only decides whether a lot at its dwell
takes FarLight. So the off arm of an A/B on `farobjlight` keeps every record and its dwell, and the on arm skips again
from its first pass.

**Boundary pass** (docs/350 EP1 + EP2 in one call), every 5 sim minutes, lots in id order, sliced by the hub budget
(at least 7 lots per frame). At the start of every slice the never-far rows and every Sim's position are read fresh;
nothing yields inside a slice, so a row is read on the tick of the transition it guards.

| Row (docs/350 §4.3) | Built as |
|---|---|
| X1 | `Household.ActiveHousehold.LotHome` |
| X2 | `LotManager.ActiveLot`, the selected Sim's `LotCurrent` |
| X3 | `LotCurrent` of every Sim in `LotManager.Actors` for which `IsPlayerSim` is true |
| X4 | for those Sims: the lot of every queued interaction's target, the work lot (`Sim.CareerLocation`), the school lot |
| X5 | only through X4 (interaction targets). Owned objects placed elsewhere, cars, reference lists: not checked |
| X6 | lots of the active household's `RealEstateManager.AllProperties` |
| X7 | the lot of every `Situation` in `Situation.sAllSituations` (any situation, household or not) |
| X8 | no active household, no selected Sim, or any row read that throws: every lot excluded for that slice |
| X9 | `Lot.IsWorldLot` |
| X10 | `Lot.FireManager.FireCount > 0` (any fire) |
| X11 | Edit Town drops everything (FarHub); Build / Buy and CAS freeze the pass; map-view or lot-info observation: not checked |
| X12 | not checked |
| X13 | covered by the dwell: a new lot needs 30 sim minutes of passes before it can take FarLight |
| ours | houseboat lots are never far (their position moves) |

G-sim: a lot with any Sim or animal on it (`GetAllActorsCount`) stays live. For a lot at or past its dwell, every Sim's
position is also tested against the lot's circle plus `R_pulse` (the largest `BroadcasterParams.PulseRadius` on the
lot, at least 10 m). Every Sim counts: no far-Sim model owns any yet.

**Per pulse** (docs/350 EP4), for a `FarLight` lot: frozen (`FarHubPaused`, read live on every call, before any cached
answer) = body runs. Else once per lot tick (the three hooks share the answer): a viewer within 150 m of the lot's
circle, scope not fully readable, the lot being the home / active / selected-Sim lot or a household or player Sim's
current lot, or any actor on the lot = body runs **and the record is dropped in that call**. Viewers are the camera
target and position, the active household's Sims, the selected Sim and every Sim outside the household for which
`IsPlayerSim` is true (listed by the pass). The scope counts as known only when every read worked: the flag is set
false first and true as the last statement, inside a try; a listed Sim that is gone makes it unknown until the next pass. Otherwise the body is skipped (shadow: counted and run). Every 16th skip is cross-checked with
`FarLotExempt`; a hit logs `farobj: HOUSEHOLD CHECK MISSED`, drops the record and counts 1874, which must stay 0. A lot
that is being destroyed is dropped there without counting.

**Leaving FarLight (docs/350 L6)**, only for a lot on which a pulse was really skipped (never in shadow):

- Pulse timers: `ReactionBroadcaster.mTimeSinceLastSimulate` of every broadcaster of the lot is set to 0 (counter 1897).
- Zombie body: every skipped `UpdateNumZombiesOnLot` call adds its `timePassed` to the record. At go-near the sum moves
  to a per-lot row and is added to the `timePassed` of the lot's next zombie call, once (counter 1896), in the lot's own
  task, where EA's body may yield. So the search interval and `ZombieDanceTimeOut` see the same total time as in vanilla.
  Rows of lots that are gone are pruned at the end of each pass; world quit drops them; 1879 counts the rows.
- Door privacy needs nothing: `UpdateDoorPrivacy` clears `mbNeedPrivacyUpdate` only when it runs, so a skipped update
  runs on the first live tick.
- `Lot.Simulate` computes `timePassed` from `mLastTime` before the call, so no accumulated time arrives on the first
  live tick [verified, decompiled `Lot.cs`].
- Callers [verified by grep of the three script assemblies]: `UpdateReactions` and `UpdateNumZombiesOnLot` are called
  only from `Lot.Simulate`; `UpdateDoorPrivacy` also from the `PortalPathPlan` remove accessor, which sets the flag first.

Not paid back [inferred, I-627-2, I-627-7]: zombie time still owed when the game is saved is not in the save (no
`FarSave` yet), so after a reload that lot's time-out is late by the owed minutes.

Hook order: the three FarLight hooks are swapped in at start-up after `doorprivacynull`; WakePark's and HitchCause's
hooks on the same methods are swapped later (tuning time) and so wrap ours. A skipped pulse skips `doorprivacynull`'s
copy too, and the outer probes still see the call.

## 4. Switches, counters, read-backs

| Switch (tuning) | Default | Meaning |
|---|---|---|
| `farhold` (`kFarHold`) | off | a parked, non-exempt lot's alarm manager is not simulated |
| `farholdshadow` (`kFarHoldShadow`) | off | diagnostic: the same decision is counted, the manager is simulated; wins over `farhold` |
| `farobj` (`kFarObj`) | off | far-object master; alone it runs the pass and keeps records, and changes nothing in the game |
| `farobjlight` (`kFarObjLight`) | off | FarLight pulse skip (needs `farobj`) |
| `farobjshadow` (`kFarObjShadow`) | off | diagnostic: pass and records run, pulses counted as would-skip; wins over `farobjlight`. Stands in for `[Diag] FarObjShadow` of docs/350 §14 until FO-5 |
| `farobjpulseprobe` (`kFarObjPulseProbe`) | off | diagnostic: every 16th `UpdateReactions` body timed by docs/322 band (needs `farobj`) |

| Slots | Agent names (camelCase, docs/351 §6) | Queue check |
|---|---|---|
| 1834-1847 | `farHoldLots`, `farHoldLotsHigh`, `farHoldSims`, `farHoldParks`, `farHoldReleases`, `farHoldReleaseAlls`, `ownerConflict` (shared), `farHoldSkipped`, `farHoldWould`, `farHoldEvicted`, `farHoldRefused`, `farHoldPassBlocked`, `farHoldErrors`, `farHoldGone` | `ownerConflict` 0, `farHoldErrors` 0, `farHoldLots` 0 at the end; shadow: `farHoldSkipped` 0 |
| 1848-1855 | `farHubLoads`, `farHubQuits`, `farHubSteps`, `farHubPausedFrames`, `farHubOverFrames`, `farHubErrors`, `farHubBudgetOut`, `farHubDrops` | `farHubErrors` 0 |
| 1856-1867 | `farobjRecords`, `farobjRecordsHigh`, `farobjByState0..5` (Live, GoFarPending, FarLight, FarParked, PendingLive, Excluded), `farobjPasses`, `farobjLight`, `farobjGoNear`, `farobjGone` | `farobjRecords` 0 after switch off |
| 1868-1873 | `farobjSkipReact` / `Zombie` / `Door`, `farobjWouldReact` / `Zombie` / `Door` | shadow: skips 0 |
| 1874 | `farobjHhPulseSkip` | **0, hard fail** |
| 1875-1884 | `farobjHhCaughtLight`, `farobjSimArrive`, `farobjNearCall`, `farobjBlockSim`, `farobjOwedLots`, `farobjExclHousehold`, `farobjExclOther`, `farobjErrors`, `farobjPassUsMax`, `farobjDrops` | `farobjErrors` 0 |
| 1885-1895 | `farobjProbeUsB0..B4`, `farobjProbeNB0..B4`, `farobjProbeYielded` | timing |
| 1896-1897 | `farobjCatchUp` (lots whose owed zombie time was paid), `farobjTimerResets` (broadcaster timers reset) | shadow: both 0 |

Leak rules: tables hold ids and numbers only; one drop function (`FarObjModel.Drop`) removes a record and releases the
lot from FarHold; records of lots the pass no longer finds are swept; world quit, Edit Town and switch off empty every
table; the player-Sim list (Sim references) is rebuilt at every pass slice and dropped on reset; size counters 1834,
1856 (with high-water marks) and 1879; selftests churn 10,000 lots and 100 load / quit cycles to 0.

Read-backs (reflect_call): `Fixes.FarHoldDiag`, `Fixes.FarHubDiag`, `Fixes.FarObjDiag` print one line each with the
switch values and counts (`ts3fixes: farhold: ...`, `farhub: ...`, `farobj: ...`). The queues' regex cases are built
from these format strings (allowed by the regex rule), not captured from a run [inferred, I-627-4]: replace them with
real lines after the first run. The version case is an instance of ts3native's version line format; its time is the
run's. Rewind: ts3fixes counters and switch values come back to the snapshot (docs/270), so every rewound job counts
from 0 and the shadow checks (`skipped 0/0/0`, `farHoldSkipped<=0`) hold after a live job.

Agent pin: `tools/harness/queue.ts` now checks the `agentPackage` file against docs/data/builds.json by its base name
(sha256 mismatch = the job refuses, not registered = warning). Harness change on this branch: merge between game runs.

## 5. Scaling (docs/320 rule)

Tables are dictionaries keyed by lot id; no size is tied to the world. Per frame the pass does at most 2 ms. One
shortcut: each slice reads every Sim, and a lot at its dwell is tested against every Sim (Sims x candidate lots per
pass). At 4x lots and Sims that is ~16x the tests, spread over more frames by the budget, so passes get slower, not
frames longer. A grid by world cell is the fix when a world has thousands of lots. A streamed world needs the lot hub
events (docs/348 §6.1) in place of the sweep.

## 6. Gaps against the specs

| Gap | Effect | Owner |
|---|---|---|
| Take mode (docs/346 §3.2 steps 3-4), Hook B on `AlarmManager.Write` | no Sim can be held; a parked lot with a pass-through timer is simulated | MS (FO-3 part 2), before FS-3 |
| `FarParked`, `PendingLive`, model, due queue, seed, sidecar, `FarSave` | `G-model` always fails: lots stop at FarLight. No flush before a save: a test-parked lot's queue is untouched, but zombie time owed by FarLight lots is not paid before the save (late time-out after a reload, I-627-7) | FO-4 .. FO-7, MS |
| Lot hub events (docs/348 §6.1) not used | a parked id of a gone lot is found by a sweep every 64 frames; a record by the next pass | CP / MS |
| X5 beyond interaction targets, X11 observation, X12 mod rows | not needed for exactness of FarLight (the per-pulse check covers household Sims), needed before a lot parks | FO-4 |
| Routes towards a FarLight lot are not a near trigger | the lot goes live when the Sim is on it or within 150 m (household) / at the next pass (NPC within `R_pulse`) | FO-4 |
| NPC within `R_pulse` but not on the lot, between passes | that NPC gets no reaction from the lot's broadcasters for up to 5 sim minutes; never a household Sim (150 m rule) | accepted, uncontrolled Sims |
| `farobjFlap` | not counted: with a dwell of 10 minutes or more a park within 10 minutes of a go-near cannot happen | - |
| Frames over 25 ms | docs/331 §7 says no step; here the 8th long frame in a row steps with a 0.5 ms budget, so a slow game is not starved (recorded in docs/331 §7 and docs/351 §4) | MS |
| docs/351 §8 names | listed in §7 below, to be copied into docs/351 §8 at merge (pointer left there) | merger |

## 7. Names added (for docs/351 §8)

| Name | File | Package | Date |
|---|---|---|---|
| switches `farholdshadow`, `farobjshadow`, `farobjpulseprobe` | `Instantiator.cs`, `Fixes.cs` | FO-3 / FO-4 | 2026-11-26 |
| `FarHubRegister` sixth argument `lotGone`, `FarHubWant(owner, on)` (owner 0 = farhold) | `FarHub.cs` | FO-3 | 2026-11-26 |
| `FarHubPaused()` wraps `SsState() != 1` of `LotHub.cs` (docs/351 Q2) | `FarHub.cs` | FO-3 | 2026-11-26 |
| `FarViewerDist`, `FarSwGen`, `FarHubDiag`, `FarObjDiag` | `FarHub.cs`, `FarHold.cs`, `FarObj.cs` | FO-3 / FO-4 | 2026-11-26 |
| drop reason `standDown` for Edit Town | `FarHub.cs` | FO-3 | 2026-11-26 |
| counter names `farHold*`, `farHub*`, `farobj*` and the shared `ownerConflict` (agent, camelCase as docs/351 §6) | `PatchHandlers.cs` | FO-3 / FO-4 | 2026-11-26 |
| `FoViewerDist`, `FoNeverFar` (never-far rows outside a pass, used by `FarHoldDiag`) | `FarObj.cs` | FO-4 | 2026-11-26 |
| repros `far-readback`, `farobj-light-visit`, `farobj-save-reload`, `farobj-zombie-return`, `farhold-park-testlot`; queues `farhold-farobj-correct-1126`, `-time-1126` | `tools/harness` | FO-3 / FO-4 | 2026-11-26 |

## 8. Queues

- `farhold-farobj-correct-1126` (run first, 11 jobs): smoke (every shadow on, 3 min, stops the queue), BP shadow 10
  min, BP live 10 min, visit repro in shadow and live (the selected Sim crosses town through FarLight lots), zombie
  return (I-627-2), FarHold test lot in shadow and live, IP and SV live 10 min, save and reload with `farobjlight` and
  `farhold` on (I-627-5; fresh start, no rewind). Every job has a `farobj: counts` read-back line with its switch
  values (natural jobs through repro `far-readback`). Pass: 0 script errors, `farobjHhPulseSkip` 0, no error counter,
  shadow jobs skip nothing and reset no timer, live jobs skip.
- `farhold-farobj-time-1126` (after correctness, quiet machine): 25 min ABBA `--ab farobjlight` on BP, IP, SV with the
  master switch and the probe on in both arms. `node tools/harness/farobj-report.ts <tag>-ab-fixes.jsonl` prints the
  switch values and FarLight lot count per slice and pulse ms/s per arm and band; it exits 1 when a slice ran with
  other switch values or an on slice ended with no FarLight lot.
  Estimate docs/350 §15 [inferred]: 16-23 / 19-29 / 6-10 ms/s (BP / IP / SV); see I-627-3 for why the part reachable
  before far Sims exist may be smaller.
- Not written: the save matrix. It is the gate for any ON decision (the hooks sit on yielding lot-task methods).

## 9. FO-4: FarParked, promote, owner flag (2026-12-04)

Built, selftests pass, queue written and dry-run, NOT RUN in the game. Branch `feature/fo4-fo5-1204`. Switch `farobjlot`,
default off. Specs: docs/350 §3.1, §5 (L3, L5, L8-L11), §8, §9.1, §10 (EP2, EP4, EP5); docs/340 row FO-4. Review item it
answers: issue #841 comment 7379119719 ("FarParkLot parks under FO's owner tag without FO's state").

### 9.1 What it guarantees

| # | Guarantee | Where | Marker |
|---|---|---|---|
| G1 | A lot the far-object machine parks has far-object state: a `FarParked` record with `parkStart`, `nextDue` and a snapshot row (due tick, repeat ticks) per armed timer of the lot's alarm manager, and the state flag `FarHoldCore.Model` on its `FarHold` row | `FarObjModel.Park`, `FarHoldCore.ParkLotModel` | [verified, selftest "L5"] |
| G2 | No timer of a parked lot fires late and none is replayed: Hook A skips the manager only while `nextDue >= now` and the manager's timer count equals the snapshot's. EA fires a timer on the first `Simulate` whose clock is past its due (`due < now`) [verified, `AlarmManager.Simulate`], so on that tick the lot leaves `FarHold` first and EA fires the timer itself | `FarObjModel.Due`, `Fixes.FoDue`, `FhSkip` | [verified, selftest "due row"; in game: pending] |
| G3 | Only the machine's drop function releases its park. `FarReleaseLot` / `FarHoldCore.ReleaseLot` refuse a row with the state flag (`farHoldForeignRelease`) | `FarHoldCore.ReleaseLot`, `ReleaseLotModel` | [verified, selftest "owner flag"] |
| G4 | The machine releases no park it did not make: a record drop touches only a row with the state flag. A row without it (the `FarHoldDiag` test park) stays its caller's | `FarObjModel.Drop` | [verified, selftest "does not release a park it did not make"] |
| G5 | Household: a lot parks only after the boundary pass's rows (X1-X4, X6-X10, any Sim on or near it) and `FarLotExempt` on the tick of the park (EP2). Hook A asks `FarLotExempt` on every call before a skip (EP5) and every pulse re-checks (EP4). Every 16th skip is cross-checked against the pass's own household lots: `farobjParkedHousehold`, must be 0. `[Experimental] HouseholdToo` is not read: a park is a skip | `FoJudge`, `FhSkip`, `FoParkedHh` | [inferred until a game run] |
| G6 | Both directions of V2 are counted: a `FarParked` record without its row and a flagged row without a record (`farobjOrphans`, must be 0); each falls back to EA simulating the manager | `FarObjModel.Judge`, `Due` | [verified, selftest "V2"] |
| G7 | Determinism: no draw, no wall clock, no float in a decision of the park path. The docs/350 §8.2 vector is reproduced (D1), a model version bump changes the seed (D8), the same inputs give the same trace hash | `FarObjModel.SeedObj`, `Draw`, `Range`, `Log` | [verified, selftest] |

### 9.2 G-model as built, and where it differs from docs/350

No timer row has a machine yet (FO-6) and no release action exists (FO-7). So a park is exact only while nothing of the
lot's own comes due, and this build ends the park there instead of replaying:

- A lot parks only when its earliest timer is at least `MinParkMin` (30 sim minutes) away, it has at most
  `TimerRowsMax` (512) armed timers, its manager is readable and no pass-through row exists. Refusals: `farobjBlock`.
- Promote (L8-L10 in one step) = the row leaves `FarHold`, the lot stays `FarLight`. Nothing is applied, because nothing
  was skipped that EA has to get back. Reasons: due timer, timer count changed (outside write), near viewer, Sim on or
  near the lot, household row, switch off, lot gone, world quit.
- `PendingLive` never lasts, the due queue is Hook A itself (one dictionary read per parked manager per call), L7 and
  L15 are not built. The lot's timers on the global manager and its own-thread objects run as EA wrote them.
- `farobjlot` needs `farobjlight`: a `FarParked` lot is a `FarLight` lot whose manager is not simulated.
- Gain of this build alone is near zero by design (an empty `Simulate` is cheap). It is the base FO-6 / FO-7 widen:
  a row with a machine stops bounding `nextDue`.
- Known limit: a timer re-timed while its lot is parked (`UpdateAlarmTime`, `SetNewAlarmTime`: same count) is seen at
  the next boundary pass, not on its tick. `farobjLate` counts a timer found past its due there (must be 0).
- Not needed for exactness yet, needed before any row gets a machine: X5 beyond interaction targets, X11, X12, routes
  towards a lot as a near trigger (docs/350 EP6).
- Deviation from D9: the model file keeps the float fields of the FarLight part (lot circle, zombie minutes).

### 9.3 Names, counters, tests

- `Fixes.FarParkCheck(what)`: `counts`, `minpark:<sim min>`, `vector`, `foreign`. Read-back line `farpark: ...`.
- Counters 5180-5191 (`fixes-5180`): `farobjParkedLots`, `farobjParkedHigh`, `farobjPark`, `farobjPromote`,
  `farobjPromoteDue`, `farobjPromoteWrite`, `farobjHhCaughtParked`, `farobjParkedHousehold` (0), `farobjOrphans` (0),
  `farobjLate` (0), `farHoldForeignRelease`, `farobjBlock`.
- Selftests: `tools/selftest/farobj` (park guards, snapshot, owner flag, due / write / late promotes, EP4 / EP5, V2,
  trace, 10,000-lot churn, 100 load / quit cycles), `tools/selftest/farhold` (state flag).
- Repro `farobj-park-promote`; queue `tools/harness/queues/fo4-farpark-correct-1204.json` (2 jobs).
- 4x or streamed world: the pass reads the timers of each `FarLight` lot that asks to park (`RetryAt` keeps a blocked
  lot from asking before its blocking timer has fired) and of each parked lot, sliced by the hub budget; Hook A cost is
  per parked manager per call. Nothing is sized by a lot count.

## 10. FO-5: save flush, sidecar block, history ring, shadow (2026-12-04)

Built, selftests pass, queue written and dry-run, NOT RUN in the game. Branch `feature/fo4-fo5-1204`, on top of §9.
Specs: docs/350 §9.4, §12, §14 (`[Diag] FarObjShadow`), D6; docs/343 §3, §8, §10; docs/340 row FO-5 (gate: queue PASS,
`parkedHousehold` 0, save equal).

### 10.1 What it guarantees

| # | Guarantee | Where | Marker |
|---|---|---|---|
| S1 | No lot is parked while EA writes a save: before `OptionsModel.SaveGame` every `FarParked` lot leaves `FarHold` and asks to park again only a dwell later. `farobjSaveWhileParked` counts rows left (must be 0) | `Fixes.FarSaveFlush` in `DisposeSaveHook`, `FarObjModel.FlushParked` | [verified, selftest "save flush"; in game: pending] |
| S2 | Nothing of ours is in the `.sims3`: a park never changes EA's timer queue (§9 G2), no field, alarm or object of ours is added, the flush only removes rows of a runtime table | - | [inferred until the save job: timers of every lot manager equal before and after park + flush + save with the clock paused] |
| S3 | Far state goes only to the sidecar block, and no household lot is in it: the builder drops lot lines by the pass's household lots, then the writer refuses by `FarLotExempt` (`farSidecarHouseholdRefused`, must be 0). `[Experimental] HouseholdToo` is not read | `Fixes.FsBuild`, `FarSidecarCore.Event` | [verified, selftest "refused"] |
| S4 | The block is deterministic: field order, decimal-string ids and ticks, enum values by name, sort order of docs/343 §3.3; the same content in another insertion order gives the same bytes | `FarSidecarCore.Lines` | [verified, selftest] |
| S5 | Shadow before live: `farobjlotshadow` asks every guard, keeps the record and the timer snapshot and touches neither `FarHold` nor the manager. Each pass compares the snapshot with EA's live queue | `FarObjModel.Park` / `Resnap` (shadow) | [verified, selftest "shadow"] |
| S6 | History ring: at most 512 entries, an entry only when a value changes, dropped at world quit | `FarSidecarCore.HistAdd` | [verified, selftest "ring"] |

### 10.2 Built, and not built

- Built: `FarSidecarCore.cs` (W, K, H, E lines, CRC-32, Z line, reader for W / K / H, history ring), `FarSidecar.cs`
  (flush, block build after a save that returned true, history sample once per boundary pass: season, weather,
  temperature in whole degrees; `FarSidecarCheck`).
- **Not built: the file.** docs/343 §9 gives the file, the header line, the stamp check, the carry-over of other
  worlds' blocks and the atomic write to ts3native (`farsidecar.cpp`) and asks FO-5 to pick a transport. Neither
  transport is built, so a block is built, counted and logged at each save and nothing is written to disk. The world
  seed is per session, derived from the world name and the sim clock (docs/343 §9, "open answers 0"). No model draws yet.
- Not built: `FarSave` hub of docs/353 (quiesce / commit; the flush is one call in `DisposeSaveHook`), read-back at
  load (`CleanOnLoad`, K and H lines into the machine), holiday samples, S / D / A / P lines, a save path of another
  mod that skips `OptionsModel.SaveGame` (`farobjSaveWhileParked` cannot see it).
- "Save equal" as testable today: the timer compare of S2 plus `farobjSaveWhileParked` 0. A compare of two `.sims3`
  files (docs/350 D6: object count, ids, script records, on arm against off arm) has no tool yet.
- Shadow numbers to read: `farobjShadowPark` (lots that would park), `farobjShadowDiff` (would-parks whose timers
  changed with nothing due: the rate at which the live count check or `farobjLate` would be met), `ticks` on the
  `farsidecar:` line (sim ticks spent would-parked: the upper bound of what later packages can save).

### 10.3 Names, counters, tests

- Switch `farobjlotshadow` (diagnostic, default off; needs `farobj`, `farobjlight`; wins over `farobjlot`).
- `Fixes.FarSidecarCheck(what)`: `counts`, `block`, `flush`, `sample`, `mark`, `compare`. Read-back line `farsidecar: ...`.
- Counters 5192-5199 (`fixes-5180`): `farobjFlushLots`, `farobjSaveWhileParked` (0), `farSidecarLines`,
  `farSidecarHouseholdRefused` (0), `farSidecarHistory`, `farobjShadowPark`, `farobjShadowDiff`, `farSidecarBlocks`.
- Selftests: `tools/selftest/farsidecar` (docs/343 §12 items 1 and 2, refusal, caps, read-back), `tools/selftest/farobj`
  (shadow, flush).
- Repro `farobj-park-save`; queue `tools/harness/queues/fo5-farpark-save-shadow-1204.json` (4 jobs: shadow, save round
  trip, `HouseholdToo=1`, second world).
- 4x or streamed world: the flush is one pass over the records (docs/350 §9.4 keeps the full flush for EA worlds; the
  paged-lot save is Atlas's). The block is capped: 512 H lines, 256 E lines.

## 11. FO-6: named models, closed form and seeded (2026-12-04)

Built, selftests pass, queue written and dry-run, NOT RUN in the game. Branch `feature/fo6-models-1204`, on top of §10.
Specs: docs/350 §6.2, §7.1, §8, §13.1-§13.2 (D2, D5, D9, D11); docs/331 §4.4-§4.9; docs/340 row FO-6. EA bodies read
2026-12-04 (decompiled, not copied).

### 11.1 What is built

`FarObjClasses.cs`: one pure function per class, `Eval(row, tuning, J6 input, lot, to)`, integer only, that advances
the object row to `to` and logs each edge (nominal tick, object id, class-local from / to) into a hash through
`FarObjModel.TraceMix` (a lot line hashes exactly as FO-4's; an object line also mixes its object id).

| Class (docs/350 §6.2 row) | Model | Draws | What EA does that the model computes |
|---|---|---|---|
| `Plant` + `HarvestPlant` (1, 2) | seeded day loop | `autoGrow` 0x11, `yield` 0x12, `quality` 0x13, `fadeDays` 0x14 | a parked lot is never the active household's, so EA runs the auto-grow path: daily 05:00 + jitter, frost dormancy (J6), revive, weeds / fertilizer / water / progress reset, 50 % stage step or harvest delete; harvest entry creates the yield, a delete timer in 1-2 days (tuning), fade end 1 min later sets Mature |
| `ObjectSpawner` (3) | seeded chain | `spawnDelay` 0x20, `spawnOk` 0x21 | spawn roll every 0.5-3 h (90 %) below capacity 5, delete of the oldest untaken item every 3 h at capacity |
| `Wildflower` (4) | closed form | none (the jitter is EA's own field) | 10 days, then the flower's 2-5 day jitter, then fade + destroy; winter restarts the jitter |
| `PreparedFood` (5) | closed form | none | spoil stages Bad, Foul, Putrid, Horrifying every 8 h (cake 24 h) x fridge multiplier |
| `ServingContainer*` (6) | closed form | none | dirty 45 / 90 min after eating, once |
| `TrashPile`, `LitterPile` (7) | closed form | none | Old at 30 min, Ancient 90 min later; litter stink once at 60 min |
| `FishingSpot` (8) | closed form | none | daily depletion / active / inactive hours |
| `TreeOfProsperity` (12) | seeded | `fruit` 0x48 (new slot) | next fruit every `kHoursToTreeReset` from a 5-entry array, EA reshuffles it with RandomUtil (docs/350 said "no draws": wrong); Abundance only in its hour range or with a wishing well |

Tests (`tools/selftest/farobj`, `FarObjClassTest.cs`): per class a golden vector over 30 sim days, D2 (twice, same
hash), D5 (one Eval against hourly steps, 1 / 3 / 30 days) and a mutation the golden vector must catch; D9 regex over
the model source; D11 (1,339 sites, every N-* class mapped). `FarObjClasses.Vector()` is checked against the pinned
value at load in the game's runtime (`farobjModelVectorBad`, must be 0).

### 11.2 What a park still does, and why

The live park is unchanged: it ends on its first due timer (§9.2) and EA fires the timer. A park may skip a due timer
only when its class has a model AND the model's result is applied at promote. Applying is FO-7 (docs/350 §9.2 steps
2-4: fields through EA's setters, events in order, timers Rearm / Remove, compaction, fallback), so no row skips yet.
Also owed before a row skips: the object-row reader at park (J4 fields per class, J11 answers: fridge, indoor, wishing
well, auto-grow lot) and the J5 tuning reader, both EA-side; frost in the history ring (FO-5 samples season, weather
and temperature only).

Wired today, read only: on a park refused because a timer is due soon, the callback of that timer is read and counted
by its named class (`farobjBlockBy<Class>`): the share of refusals each model removes once FO-7 exists. Queue
`fo6-model-blocks-1204` (1 job, shadow) reads it. No new switch: everything runs under `farobjlot` /
`farobjlotshadow`; `farobjfire` stays for the fire model.

### 11.3 Not built (FO-6 remainder, see docs/handoff/fo6-models-1204.md)

- `FishTank` / `FishBowlBase` (row 9), `PuddleManager` (10), `Fire` / `Fireplace` / `FireManager` (11, `farobjfire`),
  `MinorPet` (13, docs/348 Q3 open).
- D10 writer lists (no-gaps duty per class): needs an IL field-writer scan over the three gameplay assemblies
  (`DescWriterScan.cs` reads one field set; a general one is not built).
- Leafless-visual dormancy flip of `Plant`; the non-auto-grow path (water, weeds, death by performance: owned
  properties, which never park); `HarvestPlant` subclasses' slot sets; EA's Gaussian shape (ours: mean of 4 uniforms,
  FO-13 calibrates).
- Edge log order: the hash runs in evaluation order, so one object's edges are canonical; the (tick, lot, object)
  sort of docs/350 §13.1 over a lot belongs to FO-7's go-near log.

### 11.4 Names, counters, tests

- `Fixes.FarParkCheck("models")`: vector, built classes, blocks by class.
- Counters 4840-4859 (`fixes-4840`, outside the contributor range: owner approval pending): 4840 + class id
  `farobjBlockBy<Class>` (0 = no named model), 4854 `farobjBlockUnread`, 4855 `farobjModelClasses`, 4856
  `farobjModelVectorBad` (0), 4857-4859 spare.
- Selftest `tools/selftest/farobj` (models, D9, D11); queue `tools/harness/queues/fo6-model-blocks-1204.json`, build
  set `game-copy/fo6-1204/`.

## 12. FO-7: apply at promote, recorded fires, ordered materialisation (2026-12-04)

Built, selftests pass, queue written and dry-run, NOT RUN in the game. Branch `feature/fo7-promote-1204`, on top of §11.
Switch `farobjapply`, default off (needs `farobjlot`; ignored under `farobjlotshadow`). Specs: docs/350 §9.2, §9.3, §9.4,
§13.2 (D12); docs/340 row FO-7. EA bodies read 2026-12-04 (decompiled, not copied).

### 12.1 What it guarantees

| # | Guarantee | Where | Marker |
|---|---|---|---|
| A1 | A timer row is skipped (does not bound `NextDue`) only when all hold: its class has an FO-6 model AND an apply step (`FarObjApply.Applies`: `PreparedFood`, `ServingContainer*`, `TrashPile` / `LitterPile`), its callback is one of the whitelisted EA methods of that class, the timer is a one-shot, not yielding, alone under its handle, its callback's target is its live owner, and the owner's model row reads cleanly at park | `FaRowOf`, `FaModelRow`, `FarObjModel.Park` | [verified, selftest; EA names verified decompiled except `AddDirtyCallback`, inferred] |
| A2 | Every other row still ends the park on its tick, as FO-4 (§9.1 G2): no park freezes a timer (#841) | `FarObjModel.Park`, `Resnap`, `Due` | [verified, selftest] |
| A3 | At promote (every reason except a gone lot, the save flush included) each overdue skipped row's model is evaluated once to now; its edges are the recorded fires (nominal ticks). The fires of all rows of the lot run in (nominal tick, object id, handle) order | `FarObjApply.Run`, `Replay` | [verified, selftest "promote order"] |
| A4 | Each fire runs EA's own callback (taken out first, as `AlarmManager.Simulate` does with a due one-shot). Re-arm bracket: the handles a call adds for its owner are removed before that row's next call, so the last call's stay; the surviving timer is re-timed to the model's next due. Result equals a stepped run of the same manager: same calls, same order, one timer per chain at the same due | `Replay`, `FaHost` | [verified, selftest "D12" + stepped compare] |
| A5 | Fallback (docs/350 §9.3): a callback that throws stops the lot; rows not started keep their own timer, started chains keep their last re-arm, EA fires each once (vanilla lag). `farobjGoNearFallback` | `Replay` | [verified, selftest "fallback"] |
| A6 | Save: FO-5's flush before `OptionsModel.SaveGame` promotes through the same path, so applied results and re-timed timers are in EA's state before EA writes. Nothing far goes into the `.sims3`: no field, alarm or object of ours is added | `FarObjModel.FlushParked`, `FarObjApply.Run(flush)` | [verified, selftest "save flush"; in game: pending, repro `farobj-apply-save`] |
| A7 | Household lots are never parked (§9.1 G5 unchanged); `HouseholdToo` is not read | - | [inferred until a game run] |
| A8 | Determinism: the model fires come from FO-6's pure models; each applied fire mixes one object line (kind 15) into the FO-4 trace hash (`TraceMix`, existing format). Same park and promote twice give the same hash | `Replay` | [verified, selftest "D2"] |

### 12.2 Classes that can now skip a timer

| Class | Callback (whitelist) | Model input read at park | Apply |
|---|---|---|---|
| `PreparedFood` | `FoodSpoilageAlarmHandler` (calls `ForceSpoil`) | stage from `CookingProcess.Quality` (Bad 1 .. Horrifying 4), minutes per stage = `BaseTimeToNextSpoilageStage` x 60 x `GetFridgeSpoilageMultiplier()` when `IsInFridge()` (whole minutes, else refused) | one `ForceSpoil` per missed stage, chain re-timed |
| `ServingContainer*` | `AddDirtyCallback` [inferred name: if EA's callback is named otherwise, no dish row skips] | due only | the dirty callback once, nothing re-armed |
| `TrashPile` | `AlarmCallbackFreshToOld`, `AlarmCallbackOldToAncient` | age from the armed callback; `kMinutesToAncient` (not public: one FieldInfo) | each missed age step once, in order; the Ancient timer re-timed |
| `LitterPile` | `StartStinkEffect` | due only | the stink once |

Not skipping: `Plant`, `HarvestPlant`, `ObjectSpawner`, `TreeOfProsperity` (EA's callbacks draw with RandomUtil, so a replay is
not the model's run: they need the field-setter apply of docs/350 §9.2 step 2), `Wildflower` and `FishingSpot` (repeating or
daily rows, the destroy path), and the FO-6 remainder.

### 12.3 Promote order as built, and where it differs from docs/350 §9.2

1. The lot leaves `FarHold` (as FO-4). 2. For each skipped row with `due < now`: model evaluated to now, edges recorded.
3. All fires merged and sorted. 4. Per fire: take the timer (first fire of the row) or remove the previous call's re-arms,
call EA's callback, record the handles it added. 5. Per chain: re-time the one survivor to the model's next due
(`UpdateAlarmTime` adds a delta; read back, 1 tick tolerance). A survivor count other than the model's (0 or 1) is counted
(`farobjApplyDiff`, must be 0) and EA's timers are kept. 6. Rows not yet due: Leave (EA fires them on their tick).

- docs/350 step 2 (fields through setters) is not needed for these classes: EA's own callback is the setter (step 3,
  "events through EA's own code"). Remove is EA's own order (the one-shot is taken out before its callback).
- No `PendingLive` spread: a lot is applied in the call that promotes it. Bound per row: food 4 fires, trash 2, dish and
  litter 1. `GoNearOpsPerFrame`, `CreatesPerFrame`, `FallbackMaxPerDay` and `ClassesOff` are not built.
- A lot with skipped rows is promoted (and applied) on any timer change the boundary pass sees, instead of re-snapped.

### 12.4 Readers, frost, and a fix to FO-4

- Readers: public EA members, no reflection, for the model inputs (§12.2). `AlarmManager.Timer` is a private nested type,
  `mTimers` and `AlarmHandle.mId` private fields: those stay on FO-4's reflection path (`publicize.ts` could make `Timer`
  public in the reference copy; not done).
- **FO-4 fix**: `mTimers` is `Dictionary<AlarmHandle, List<Timer>>` [verified decompiled]. FO-4's `FoReadTimers` and FO-6's
  `FmBlockClass` read each value as a `Timer`, so every read threw: no lot could park (`farobjBlock` read bit) and every
  refusal counted as unread. Both now read the list (one row per handle, the earliest timer bounds the park).
- Frost (docs/350 J6): history kind `frost` = `SeasonsManager.FrostLevel` x 100 (public static, the value `Plant` compares
  with `kDormantFrostThreshold` [verified decompiled]), sampled with season, weather and temperature. No applied class reads
  it yet (the plant needs the setter path).

### 12.5 Names, counters, tests

- Switch `farobjapply`. `Fixes.FarApplyCheck(what)`: `counts`, `d12` (D12 in the game's interpreter on the test manager),
  `flush`. Read-back line `farapply: ...`.
- Counters 4870-4879 (`fixes-4870`, outside the contributor range: owner approval pending): `farobjSkipRows`,
  `farobjApplyLots`, `farobjReplayed`, `farobjRearmed`, `farobjBracketRemoved`, `farobjGoNearFallback` (read),
  `farobjApplyDiff` (0), `farobjApplyLeft` (0 in a live world), `farobjApplyAtFlush`, `farobjReaderRefused`.
- Selftests: `tools/selftest/farobj` (`FarObjApplyTest.cs`: D12, park with skipped rows, promote order and stepped compare,
  D2, fallback x2, save flush, no host), `tools/selftest/farsidecar` (frost kind).
- Repros `farobj-apply-skip`, `farobj-apply-order`, `farobj-apply-save`; queue `tools/harness/queues/fo7-promote-1204.json`
  (4 jobs, the last with `HouseholdToo=1`), build set `game-copy/fo7-1204/`.

### 12.6 Open (owner)

- Q-A: `ServingContainer`'s dirty callback name (`AddDirtyCallback` inferred) and whether `ServingContainerGroup` arms one.
- Q-B: `TrashPile.AlarmCallbackOldToAncient` dereferences the disgust broadcaster `FreshToOld` creates; after a load with an
  Old pile it may throw in EA too. A throw here is a fallback (EA's own late fire would hit the same).
- Q-C: food replays create one disgust broadcaster per stage without disposing the old (EA's own behaviour on late fires
  too). Accept, or apply only the last stage's broadcaster?
- Q-D: seeded classes (plant, spawner, tree) need the field-setter apply and the EA setter list (docs/350 Q8) before they
  can skip.
- Q-E: owner approval for 4870-4879.

## 13. FO-8: correctness queue, three fixes to FO-7 (2026-12-04)

Built, selftests pass, queue written and dry-run, NOT RUN in the game. Branch `feature/fo8-fo9-1204`, on top of §12. Specs:
docs/340 row FO-8, docs/350 §18 (M1, M5, M8, M14). EA bodies read 2026-12-04 (decompiled, not copied).

### 13.1 Fixes

- **Food never skipped (FO-7 bug).** `PreparedFood` arms `ForceSpoil` (in `AddSpoilageAlarm` and in `ForceSpoil` itself);
  `FoodSpoilageAlarmHandler` exists but is never armed [verified decompiled]. FO-7's whitelist named the handler, so no food
  row could be skipped. The whitelist is now `FarObjApply.Callback` (pure, pinned by the selftest, the old name must fail).
- **Q-A closed.** `ServingContainer.AddDirtyCallback` is the dish callback (it only sets `CookingProcess.IsDirty`);
  `ServingContainerSingle` arms it 45 min after eating (DeleteOnReset), `ServingContainerGroup` 90 min after the last serving
  is taken (AlwaysPersisted) [verified decompiled].
- Park refusals by class (`farobjBlockBy<Class>`) were counted only with `farobjapply` off; now always, and by the timer
  that blocked (the earliest row that is not skipped), not the earliest timer.
- A world quit (`FarHub` flush with no world) drops records with `WhyGone`: nothing is applied into a world being torn
  down and no row counts as `farobjApplyLeft` (a save / reload job could fail on it before).

### 13.2 Queue `fo8-correct-1204` (8 jobs, build set `game-copy/fo89-1204/`)

| Job | Repro | Covers |
|---|---|---|
| `bp-fo8-park-promote` | `farobj-park-promote` | park and promote, foreign release refused (§9.1 G1-G4) |
| `bp-fo8-park-block` | `farobj-park-block` (new) | park blocked by a due timer, class counted (`farobjBlockByTrashPile`) |
| `bp-fo8-apply-classes` | `farobj-apply-classes` (new) | skip + apply for food, dish, trash; EA state equals the model (M8) |
| `bp-fo8-apply-order` | `farobj-apply-order` | promote order, D12 in the game's interpreter |
| `bp-fo8-save-parked` | `farobj-apply-save` | save while parked: flush applies before `OptionsModel.SaveGame` |
| `bp-fo8-save-roundtrip` | `farobj-park-save` (apply on) | timers equal across park + flush + save, reload clean (M14) |
| `bp-fo8-household-never` | `farobj-household-never` (new) | the home lot never parked or held (M1) |
| `bp-fo8-hhtoo` | `farobj-apply-classes` | `[Experimental] HouseholdToo=1` changes nothing |

Forced setup: `Fixes.FarApplyCheck("seed")` puts a plate of food (EA's `AddSpoilageAlarm`), a plate with the dirty timer
(armed as `ServingContainerSingle` arms it: test setup only) and a trash pile (EA's `OnCreation` arms it) on the first far
lot that is not exempt; `"seeded"` compares EA's state of each with its FO-6 model from the seed tick.
`Fixes.FarParkCheck("home")`: the home lot's state and FarHold row (a parked or held home lot counts `farobjParkedHousehold`).
Counters 4722-4726 (`fixes-4722`, owner approval pending): `farobjApplyFood`, `farobjApplyDish`, `farobjApplyTrash`,
`farobjSeeded`, `farobjSeedBad` (0); 4727-4739 spare for FO-9.

### 13.3 FO-9 not built

The EA setter read (decompiled) shows no draw-free apply for three of the four seeded classes: see
`docs/handoff/fo8-fo9-1204.md`.

### 13.4 RX-5 non-determinism fixes (2026-12-04)

- `FarObjModel.Sweep` and `DropAll` walk their lot ids sorted, never in dictionary order; `DropAll`'s applies (EA
  callbacks) run in lot id order.
- The FO trace hash folds its lines sorted by (tick, lot, object, info) per batch of one call tick (docs/350 §13.1, as
  the FS trace); a read folds the open batch into a copy. Hash values differ from FO-4..FO-7 builds (none was pinned).
- The boundary pass judges `LotsPerSlice` lots (default 32, `FarObjDiag("slice:N")`) per sim tick, at most one slice
  per tick, instead of stopping on the FarHub 2 ms real-time budget. Left: the hub still skips whole frames after an
  over-long frame (`kFrameMaxMs`, real time), which delays a slice to a later tick; not fixed here.
- `FarSeedCore.WorldSeed(world, ticksAtLoad, sims)`: one pure seed (world name, sim ticks and Sim description count read
  at world load); `FarSidecar.FsSeed` reads it. The FS shadow seed can switch to the same helper (not done: FS side).
- Self-tests in `tools/selftest/farobj/FarObjApplyTest.cs`; with the two sorts removed, two of them fail. No new counter.


### 13.5 FO-6 model fixes from the FO-9 setter read (2026-12-04)

EA bodies re-read 2026-12-04 (decompiled, not copied) before each fix [verified]. `FarObjModel.ModelVersion` 1 -> 2
(a changed model bumps it), so every seeded golden value and `kVector` moved; the closed-form classes are unchanged.

| # | EA (verified) | FO-6 model | Fix (`FarObjClasses.cs`) |
|---|---|---|---|
| 1 | `TreeOfProsperity.ChangeFruit` draws `RandomUtil.GetInt(3)` = `GetInt(0, 3)`, 0..3 inclusive | `Pick(.., 3)`, 0..2 | `EvalTree`: `Pick(.., 4)` for the first fruit and the swaps |
| 2 | `SetAlive` -> `HarvestPlant.PostReviveSuccess` -> `SetGrowthStateFromHarvestToNext` | revive kept Harvest | `EvalPlant` revive calls `FromHarvest` |
| 3 | `PostCreateHarvestable`: q + `kHarvestableQualityBoost[region]` (Good 0.05, Great 0.1; never Average) + Green Thumb 0.1 | q only | `PlantRow.Boost` (x100, read at park, default 5), `PlantRow.GreenThumb`, `PlantTune.GreenThumbX100` |
| 4 | `DeleteHarvestables` with no child calls `DeleteHarvestablesEnd` at once | 1 min fade always | `PlantDelete`: fade only with items |
| 5 | `SetGrowthStateFromHarvestToNext` with no lifetime left: barren + `SetDead`, stays Harvest; a later revive keeps it there | Mature | `FromHarvest`: `Barren`, dead; edge kind 3 (1 -> 0) |
| 5b | `GetYield` is 0 with no lifetime left, so `CreateHarvestablesLoop` (mushroom count) never runs | mushroom count always | mushroom count only when the yield is above 0 |

`PlantDelete` and `FromHarvest` also keep EA's guard (only in Harvest), so a revive out of Harvest leaves the harvest
timer harmless as in EA. Self-test `ModelFixes` in `tools/selftest/farobj/FarObjClassTest.cs`: one case per row, each
fails on the FO-6 model (checked: 9 failures with only the new fields added). The plant and tree still have no apply
step (Q-F1, Q-F2 open).

## 14. FO-12: traffic and seasons lot effects (2026-12-04)

Built, selftests pass, queue written and dry-run, NOT RUN in the game. Branch `feature/fo12-traffic-seasons-1204`, on top of
§13 (a7125f54). Specs: docs/340 row FO-12 (gate: 4 repros PASS), docs/331 §4.6-§4.7, docs/350 §4.3 (X5), §6.7 (G-W rows),
§6.8. EA bodies read 2026-12-04 (decompiled, not copied). No new switch: everything acts only on a lot `farobjlot` parked.

### 14.1 Decision per case

A park skips only the lot's own alarm manager (§9). So a world-driven effect (global task, event, native terrain layer)
reaches a parked lot as EA writes it, and a timer it adds to the lot ends the park through Hook A's count check ("wake").
Nothing below needed a model; the one systematic write the count check can miss got an explicit wake (§14.2).

| Case | EA (read 2026-12-04) | Decision | Marker |
|---|---|---|---|
| Ambient traffic (`CarTaxiLightweight`, `LiteDriver`) | `TrafficManager.UpdateTrafficTask` (downtown worlds only) spawns per lot class, places the car on a road off screen and arms its one timer (`DriveAroundFor`, 0.5-1 h) right after; `LiteDriver` reserves and frees a commercial lot's `StreetParking` spot around each drive | live: never touches a parked lot's manager; cost already cut by `unseentraffic` | [verified] code; [inferred] a road point is on the world lot; repro `farobj-traffic-parked` checks it |
| Taxis, carpools, school bus, service cars, food trucks | bring or fetch a Sim | wake: a Sim on or near the lot ends the park (boundary pass, pulse); a timer the car adds there ends it by the count | [verified] the Sim rule (FarObj.cs); [inferred] the cars' timers sit on the world lot |
| Owned vehicles (cars, boats, bikes) of the active household | - | block: X5 vehicle row, the park is refused (the lot keeps FarLight) | [verified] selftest; in game pending (`farobj-vehicle-owned`) |
| Owned vehicles of NPCs | no lot timer found; a park and FO-7's apply never touch a vehicle | live; the repro checks none vanishes or moves while its lot stays parked | [inferred] |
| Nightly clean-up (`Lot.MagicallyCleanUp`, 3 AM via `LotManager.CleanUpLotsAndInventories`, every NPC lot) | throws away food, dishes and trash, removes puddles and burnt tiles, destroys `IDestroyOnMagicalCleanup` objects, then arms the 1-minute season kick (`ChangeSeason`) on the lot's manager | wake: promoted before the body (§14.2) | [verified] |
| Seasonal decorations, festival objects | `ChangeSeason` -> `SeasonalLotMarker.UpdateSeason` swaps the season sets; the spring festival lot gets its `EggHuntController` | wake (the kick runs on the live lot) | [verified] |
| Leaf piles | made only by a Sim raking; no timer; a season change makes them rotten through a `kSeasonTransition` listener | live | [verified] |
| Leaves, snow and frost on terrain and objects, frozen ponds | native layers and global values (`World.SetLeaves`, `SnowLevel`, `FrostLevel`) | live, no lot state | [verified] leaf API; [inferred] snow / frost visuals |
| Snowman | melts on the world event `kWorldFreezingOrMelting` | live | [inferred] from the member names |
| Snow angel | `OnFadeAlarmCallback` on the lot: New -> Old (re-arm), then `AddPuddle` + destroy; no draw, no weather read except `AddPuddle`'s live `DisallowOutdoorPuddles` | ends the park on its tick (FO-4); not modelled (Q-T2) | [verified] |
| Puddles (`PuddleManager`) | evaporation is a lot-manager timer with no owner (`AlwaysPersisted`); a spread re-times a neighbour with `SetNewAlarmTime` | a new puddle wakes (count); evaporation ends the park on its tick; not modelled (Q-T2) | [verified] |
| Ice sculptures, melted heaps | melt-stage timers on the object | end the park on their tick | [inferred] from the names |
| Frost on plants | dormancy has no setter: `UpdateVisuals` reads the live `FrostLevel` (docs/handoff/fo8-fo9-1204.md) | the plant's own daily timer ends the park; EA computes dormancy then | [verified]; Q-F1 open |

### 14.2 Built

- `FarObjModel.Wake` (pure): a parked lot leaves `FarHold`, its skipped rows are applied as on any promote, it keeps
  `FarLight` and may park again on a later pass. A shadow would-park ends with nothing touched.
- `FarTraffic.cs`: the `Lot.MagicallyCleanUp(bool, bool)` swap calls `Wake` before EA's body. Why: the clean-up throws away
  the very objects FO-7 skips (an apply after that has nothing to apply to), and it can remove a puddle timer and add the
  season kick in one call, so the timer count stays equal and the kick would fire late (`farobjLate`).
- X5, vehicles: at the park (`FoJudge`), a lot holding a vehicle whose home is the active household's home lot, or an
  ownable one that is not NPC-generated and has no home (scope unknown), is refused (`FarTrafficCore.HouseholdVehicle`).
  Deviation from docs/350 §4.3: refused, not `Excluded` (the read is one lot query per park attempt, not per pass).
  shortcut: a household vehicle that reaches a lot already parked is seen only after the lot promotes.
- Refused parks whose blocking timer has no FO-6 model are counted by kind (`FarTrafficCore.KindOf`: Puddle, SnowAngel,
  Sculpture, SeasonKick, Vehicle, Other): the data for Q-T2.
- Not built: the traffic model of docs/331 §4.6 (`farobjtraffic`, Q-T1), a precipitation kind in the history ring (no
  FO-12 case reads it; weather kind, temperature and frost are there since FO-5 / FO-7).

### 14.3 Names, counters, tests

- `Fixes.FarTrafficCheck(what)`: `counts`, `cleanup`, `puddle`, `traffic`, `vehicles`. Read-back line `fartraffic: ...`.
- Counters 6090-6109 (`fixes-6090`), `kCounterSlots` 6200: `farobjWakeCleanup`, `farobjBlockHhVehicle`,
  `farobjVehHhParked` (0), `farobjVehGone` (0), `farobjVehSeen`, `farobjTrafficAlarmParked` (0), `farobjTrafficErrors` (0),
  `farobjBlockKind<Kind>` x 6; 6103-6109 spare.
- Selftest `tools/selftest/farobj` (`FarTrafficTest.cs`): wake (applied first, record kept, FarHold released, shadow, no
  second wake), the X5 truth table with four mutations it must catch, the kind table. Swapping `Wake` for a drop fails 2 cases.
- Repros `farobj-season-cleanup-wake`, `farobj-season-puddle-wake`, `farobj-traffic-parked`, `farobj-vehicle-owned`; queue
  `tools/harness/queues/fo12-1204.json` (4 jobs), build set `game-copy/fo12-1204/` (native from `fo89-1204`).
- 4x or streamed world: the wake is per lot on EA's own call; the X5 read is one lot-scoped query per park attempt.

### 14.4 Open (owner)

- Q-T1: docs/331 §4.6's traffic model (skip a parked lot's spawn step, materialise cars later) changes how many cars reach
  the viewer (cars from far lots drive to any commercial lot) and needs route points only EA computes. Keep traffic live
  (today, with `unseentraffic`), or build it?
- Q-T2: model the snow angel, puddle and sculpture timers (closed form, EA's callback replayed at promote)? Blockers: the
  puddle timer has no owner (FO-7 skips only rows whose target is their live owner), and a replayed snow angel reads
  today's `DisallowOutdoorPuddles`, not the one at its nominal tick. The `farobjBlockKind*` counts say whether it pays.
- Q-T3: X5 beyond vehicles (household inventory objects placed in the world, reservations, stolen objects) is still
  unbuilt.

## 15. FO-15: world-lot and lot-less objects (2026-12-04)

Built, selftests pass, queue written and dry-run, NOT RUN in the game. Branch `feature/fo15-worldlot-1204`, on top of §14
(4f52197d). Specs: docs/340 row FO-15 (gate: repros PASS), docs/350 §4.3 (X9), §6.6, §6.7, §15; docs/346 §3.3, §3.6, Q2.
No new switch and no hook: every class below stays live, and the build adds a read-only census and three repros.

### 15.1 Decision per class

A park skips one lot's own alarm manager (§9). An object with no lot, or on the world lot, puts its timers on
`AlarmManager.Global`, the world lot's manager (docs/331 §3) [verified]. That manager is never far (X9; Hook A and
`FarParkLot` exempt the world lot, selftest "world lot: excluded, no record") [verified]. It also runs the Sims' timers,
the no-owner and the system timers: of 534 global census sites, 161 have a Sim owner (docs/345), 153 no owner, 173 a
non-object owner, 47 an object owner (`docs/data/alarm-callback-census.csv`) [verified].

| # | Class | Decision | Why | Marker | Repro |
|---|---|---|---|---|---|
| 1 | world-lot alarm manager | live | skipping the manager freezes every world timer; holding single timers needs Hook B take mode (docs/346 §3.2 steps 3-4), not built (`FarHold.cs`) | [verified] | `farobj-worldlot-never` |
| 2 | world-placed spawners (`ObjectSpawner` on the world lot) | live | one roll every 0.5-3 h per spawner (FO-6 EA read); a via-owner census site, so a spawner on the world lot arms it on the global manager; how many sit there is per world | [verified] rate; [inferred] small cost | `farobj-worldlot-lotless` |
| 3 | fishing spots on the world lot | live | daily depletion / active hours only (FO-6) | [verified] rate; [inferred] cost | `farobj-worldlot-lotless` |
| 4 | other lot-less props with a timer (`GeyserRift`, `SubwayGrate`, `UnchartedIslandMarker`, `AncientCoinPile`, `DogDigHole`, ...) | live | 1-2 census sites each; whether the instance sits on the world lot is per world | [verified] sites; [inferred] placement | `farobj-worldlot-lotless` |
| 5 | objects in an inventory (docs/346 Q2) | live | a far Sim's inventory belongs to the far-Sim lane (docs/345) | [inferred] | `farobj-worldlot-lotless` (counted as lot-less) |
| 6 | roaming objects: traffic and NPC cars (`LiteDriver`), `MarineLifeBase` | live | docs/350 §6.6; FO-12 (§14.1): traffic never touches a parked lot's manager | [verified] code; marine life not read (no EP10 test world) | `farobj-worldlot-roaming` |
| 7 | world singletons (G-W: gnome spawners, meteors, lunar zombies, `ResortManager`, ...) | live | docs/350 §6.7; an object they put on a parked lot with a timer ends the park by Hook A's count check (§9.1 G2); one without a timer just lands | [verified] count check; [inferred] the rest | FO-12 `farobj-season-puddle-wake` (same path) |
| 8 | world-lot reaction pulses (lot-less broadcasters) | live | X9; the world lot always simulates; no split of their cost exists | [inferred] | counted in the census (6121) |
| 9 | global walkers (G-F: wildflowers, daylight, headlights, ...) | not FO-15 | docs/350 §6.7 gives them `farobjwalkers` | - | - |

Cost basis: docs/331 §2.1 measured `WorldLot` (global manager + world-lot pulses) at 20.0 / 27.5 / 24.1 ms/s on BP / IP / SV
[measured there], with no split by owner. docs/350 §15 puts the removable object part at 10-20 % of it by site share
[inferred], and most of that share is objects on real lots (docs/346 side list, Hook B), not lot-less ones. So no data
shows a real cost for the lot-less classes, and a region park was not built. The census below supplies the data.

Why not a world-lot cell park now: it would take single timers off `AlarmManager.Global`, so it needs Hook B take mode
and its write bracket (a taken timer must be back in EA's queue before `AlarmManager.Write`, or the `.sims3` loses it);
neither exists. If the census shows a real share, the cell park keys cells to the FarHub grid, never covers a cell within
`ParkEdgeM` of a household Sim or viewer, takes no timer it cannot give back on its tick (no freeze), and seeds from
`FarSeedCore.WorldSeed`.

### 15.2 Built

- `FarWorldLotCore.cs` (pure): owner kind of a global timer (none, Sim, lot-less object, object on a real lot, other or
  destroyed), the late rule (past due by more than a tolerance), fires per sim day of a repeating timer.
- `FarWorldLot.cs`, `Fixes.FarWorldLotCheck(what)`, read only, runs only when called:
  - `census`: `AlarmManager.Global` by owner kind; lot-less owners beyond `ParkEdgeM` from every viewer; their repeats
    per sim day and the 8 commonest types; timers more than 10 sim minutes past due (must be 0); object-owner timers
    whose lot is parked (the docs/346 side-list rows, live today); world-lot broadcasters.
  - `never`: the world lot has no FarLight / FarParked record and no FarHold row, `FarParkLot` refuses it,
    `FarLotExempt` and the never-far rows hold (a row this read made is released at once).
  - `roaming`: lot-less vehicles against the previous `roaming` call (seen, moved more than 1 m, gone).
    shortcut: vehicles only; marine life is added when a test world has it.

### 15.3 Names, counters, tests

- Read-back line `farworldlot: ...`.
- Counters 6110-6129 (`fixes-6110`, owner approval pending): `farobjWlCensus`, `farobjWlTimers`, `farobjWlNone`,
  `farobjWlSim`, `farobjWlLotless`, `farobjWlOnLot`, `farobjWlOther`, `farobjWlLotlessFar`, `farobjWlLotlessPerDay`,
  `farobjWlLate` (0), `farobjWlOnLotParked`, `farobjWlBroadcasters`, `farobjWlWorldBad` (0), `farobjWlRoaming`,
  `farobjWlRoamMoved`, `farobjWlErrors` (0); 6126-6129 spare.
- Selftest `tools/selftest/farobj` (`FarWorldLotTest.cs`): the owner-kind table, the late boundary and the rate, with
  four, three and two mutations each must catch.
- Repros `farobj-worldlot-never`, `farobj-worldlot-lotless`, `farobj-worldlot-roaming`; queue
  `tools/harness/queues/fo15-1204.json` (3 jobs), build set `game-copy/fo15-1204/` (native from `fo12-1204`).

### 15.4 Open (owner)

- Q-W1: after the queue, does the census (`farobjWlLotless`, `farobjWlLotlessPerDay`, `farobjWlLotlessFar`) show
  enough far lot-less work to build Hook B take mode and a cell park, or does docs/346 Q2 close as "live"?
- Q-W2: the world-lot pulse share of the 20-27 ms/s `WorldLot` row is unmeasured; a timed split (FO-1 probe style) would
  say whether a cell FarLight for lot-less broadcasters pays.
- Q-W3: approval for 6110-6129.

## 16. worldlotsplit: the `WorldLot` row split by owner (2026-12-04)

Built, selftest passes, queue written and dry-run, NOT RUN in the game. Branch `feature/worldlot-split-1204` on §15
(346c1a48). Measurement only, switch `worldlotsplit` (tuning `kWorldLotSplit`), default off. It answers Q-W1 / Q-W2 with
data: is the world lot worth a region park, or does docs/346 Q2 close as "live"?

### 16.1 What is timed

The row is the world lot's Lot.Simulate pass, the native `WorldLot` row of docs/331 §2.1: one interval from the world
lot's `AlarmManager.Simulate` call to its last pulse. No new swap; the stamps ride on hooks already in (swap-stack-audit
rows unchanged):

| Bucket | How | Marker |
|---|---|---|
| `sim`, `none`, `nonobj`, `object`, `lotless`, `roaming`: `AlarmManager.Global` timers by owner | `Timer.get_YieldRequired` (AzTimerHook, read once per fired timer just before its callback, EA 1.67 decompile) ends the timer before and starts this one; `AlarmManager.Simulate` (FhAlarmHook) ends the last. Owner = `Timer.ObjectRef` by FO-15's rule (`FwKind`): Sim / none / non-object or destroyed / live object on a real lot / lot-less (no lot or the world lot: spawners, fishing spots, props) / roaming (a live `Vehicle` or `MarineLifeBase`, any lot) | [verified] dispatch order; split [measured] once run |
| `pulses`: world-lot reaction broadcasters | `Lot.UpdateReactions` on the world lot (FoLotHook) | [measured] once run |
| `rest` | row - all of the above: manager overhead and cleared heads, door privacy, detail priority, display level, zombies, the probe's own owner reads | remainder |

`WorldLotSplitCore.Split` makes the buckets sum to the row exactly (the ME-7 CsSplit rule; rest is signed, < 0 counts
"over"); `tools/selftest/farobj` (`WorldLotSplitTest.cs`) asserts it with three split mutations, three bucket-table
mutations and one pass sequence. A timer's time is its re-queue, its callback and the pop of cleared heads after it.

### 16.2 Output

Every wall minute (sim thread, first world-lot pass after the minute):
`worldlotsplit: <s> s, passes <n>, row <ms> ms (<ms/s> ms/s) = sim .. none .. nonobj .. object .. lotless .. roaming ..
pulses .. rest ..; fires sim .. none .. nonobj .. object .. lotless .. roaming ..; over <n>, yielded <n> (>= <ms> ms run),
sum ok|SUMFAIL`. Counters 6160-6179 (`fixes-6160`, owner approval pending; ts3agent `wlSplit*`): passes, yielded,
over, lines, fires, ms since game start per bucket (6165-6172) and of the row (6173), SUMFAIL minutes (6174, must be
0), errors (6175, must be 0). Queue `tools/harness/queues/worldlot-split-1204.json`: BP and SV 30 min natural, build
set `game-copy/worldlot-1204/` (native from `fo15-1204`).

Run 1 (2026-12-04, sv-worldlot-split, 30 min): 0 lines, every `wlSplit*` counter 0, switch read back on. Cause: the
pass and the minute were reset on every switch generation, and the agent bumps the generation on every `patches` read
(PatchHandlers.cs, also a read with no write); the harness reads `patches` in its 30 s upkeep (60 samples in that
run), so no minute reached 60 s and nothing was flushed. The counters, errors too, are written only at a flush, so
the run showed no error either. Fix: `WspRefresh` starts a fresh pass and minute only when the switch itself changes;
a minute that spans a world load keeps its (long) window. Not rerun yet. The BP job of that run died earlier from a
native access violation (eip 0) after 15 min with 0 lines too; the crash itself was not looked into here.

Run 2 (2026-12-04, same queue on 087b6755, BP then SV, 30 min natural each): both PASS, 30 lines each, 0 SUMFAIL.
Every minute of both jobs points the same way: `none` (global timers with no owner) is 78-89 % of the row, Sims 4-11 %,
objects on real lots under 1 %. Last minute of each:

| | BP | SV |
|---|---|---|
| row ms/s (range over 30 min) | 44.1 (37.9-55.9) | 57.4 (42.9-62.5) |
| passes / min | 1992 | 3668 |
| `none` ms (share), fires | 2194.2 (83 %), 16963 | 2806.4 (81 %), 28685 |
| `sim` ms (share), fires | 194.8 (7 %), 2077 | 308.9 (9 %), 2972 |
| `pulses` ms (share) | 141.7 (5 %) | 109.2 (3 %) |
| `nonobj` / `object` / `lotless` / `roaming` ms | 16.8 / 9.6 / 13.8 / 16.5 | 62.5 / 22.0 / 35.7 / 0.5 |
| `rest` ms | 59.8 | 109.3 |
| yielded | 0 | 1 (>= 2.8 ms) |

The row is about twice docs/331's 20.0-27.5 ms/s. These are two single runs, and other programs may have run on the
PC, so trust the shares more than the ms. Answer to Q-W2: the world-lot row is mostly ownerless global timers, about
280 (BP) to 480 (SV) fires a second, not far objects or pulses. Next: split `none` by callback (declaring type and
method, top entries per minute) to name those timers.

Keyed split (built after run 2): each minute also prints `worldlotsplit none top: <keys> keys, <ms> ms = none ok|KEYFAIL;
<type.method> <ms> ms <fires>x; ...`, the `none` timers by callback (the AlarmKillLog naming, generic arguments cut), the
10 largest. The callback read happens before the timer's start stamp, so its cost lands in `rest`. Up to 400 callbacks
get their own key; later ones share `(more callbacks)`. A slept pass drops its keyed time with the rest of the pass.
KEYFAIL (counter 6176 `wlSplitKeyBad`, must be 0): the keyed time does not add up to the bucket. Self-check: the keyed
sequence, top-n, an unnamed key, an unkeyed fire (KEYFAIL) and the minute clear. Queue `worldlot-split-1204b.json`,
build set `game-copy/worldlot-1204b/`.

Run 3 (2026-12-05, worldlot-split-1204b on 717ec97c, BP then SV, 30 min natural each): both PASS, 30 `none top` lines
each, 0 KEYFAIL. `none` averaged 2326 ms/min (BP) and 2491 ms/min (SV), about 39-42 ms/s. The ten largest callbacks,
averaged over the 30 minutes (ms per wall minute, fires per wall minute; only the per-minute top 10 are summed, so the
tail of the 114+ keys is missing):

| callback | BP ms (fires) | SV ms (fires) |
|---|---|---|
| `wexxamsims.WorkUniforms.Main.Check` (third-party mod) | 417.8 (516) | 306.4 (806) |
| `Ts3Fixes.Fixes.HourlyPasses` | 182.2 (8) | 243.6 (13) |
| `Ts3Fixes.Fixes.<PartnerPullWorldLoad>` timer | 164.2 (1059) | 138.5 (1654) |
| `wexxamsims.SummerOverhaul.ContestPopups.Tick` | 148.5 (516) | 188.9 (806) |
| `WishVariety.Main.SweepTimed` | 120.5 (99) | 142.3 (156) |
| `Sims3.Gameplay.UI.Responder.FireSimMinuteChanged` (EA) | 116.7 (452) | 126.4 (694) |
| `wexxamsims.SpringGrowth.SpringCouples.Check` | 55.9 (12) | 59.7 (11) |
| `wexxamsims.WinterOverhaul.WinterTree.Tick` | 52.3 (145) | 70.4 (246) |
| `wexxamsims.SummerOverhaul.SummerCrowds.Tick` | 27.1 (48) | 30.9 (63) |
| `wexxamsims.SummerOverhaul.SwimAround.Tick` / `SupernaturalSeasons.Main.Tick` | 12.0 (60) / - | - / 11.9 (17) |

Reading: on this mod set the world lot's no-owner timers are mostly mods. One third-party seasonal set runs about
12 ms/s, two of its timers once per sim-minute. ts3fixes' own timers run about 6 ms/s. `HourlyPasses` is about 23 ms
per firing in BP and 19 ms in SV, a hitch once per sim-hour. The PartnerPull pass fires 1000-1650 times a wall minute.
EA's own sim-minute event is about 2 ms/s. Next: what in `HourlyPasses` costs the 20 ms (the `alarmtime` switch logs
each pass of 3 ms or more), and whether the PartnerPull pass needs its 0.5 sim-minute period.

### 16.3 What it cannot see

- A pass that sleeps (an inline callback or a pulse yields) is dropped: its wall time holds other tasks. `yielded`
  counts them, with the run seen before the sleep as a lower bound. The native row keeps their run parts.
- Yielding timers: only their dispatch is here; their callbacks are the `AlarmOneShot` row.
- Roaming cars cost mostly outside this row (`UpdateTrafficTask`, own threads); only their global timers count here.
- The row is the managed pass, not the native task-run sum; compare `row ms/s` with docs/331's 20.0 / 27.5 / 24.1 ms/s
  before trusting the shares. A same-tick sleep (if the scheduler ever resumes a task in the same tick) is not seen.
- The per-fire probe cost (a reflection read and a few type checks) is in `rest`, not in the owner buckets.

## 17. ts3fixes' own world-lot timers: `HourlyPasses` and the PartnerPull pass (2026-12-05)

§16.2 run 3 ranks two of our own timers second and third among the world lot's no-owner timers: `Fixes.HourlyPasses`
(182 ms a wall minute in BP from 8 fires, 244 in SV from 13: 19-23 ms a fire) and the PartnerPull pass (164 / 139 ms from
1059 / 1654 fires: about 0.15 ms a fire). This section says where the time goes and what was built. Nothing here was run
in the game: the costs below are code reads plus the older measurement named, and the queue of §17.5 is written, not run.

### 17.1 The 21 hourly passes

One alarm (`ErrorTrapSims.cs`, 1 sim hour) runs `sHourlyPasses` in one callback. Per-pass cost, release defaults:

| pass | switch (release) | what one run walks | cost |
|---|---|---|---|
| `OutfitWaitSavedPass` | on | every entry of `ScriptCore.Simulator.mObjHash` (all script objects), a proxy cast and a reflection type test each | 12 ms [measured 2026-11-17, docs/617 §9; the walk is unchanged since] |
| `DreamNodeDeadSimPass` | on | every `EventTracker` listener of every event and key | 7 ms [measured 2026-11-17, docs/617 §9; the drop list is a `RefSet665` since] |
| `CelebDeadSimPass` | on | every `SimDescription` of every non-active household, two reflection reads each | 1-2 ms [inferred] |
| `DnpSubjectCachePass` | on | every `NodeSubject` key, one reflection read each | about 1 ms [inferred] |
| `ExitCbSweepPass`, `DnpRemovalKeysPass` | on | `Queries.GetObjects<Sim>()` (a native query each), 1-3 reflection reads a Sim | about 1 ms each [inferred] |
| `BuffStatePass` | on | every Sim: its alarm handles in the global manager's index | about 1 ms [inferred] |
| `ErrorTrapSimsPass`, `ErrorTrapLookupPass`, `ErrorTrapCtlPass`, `OverwatchDeadSimPass` | on | NRaas tables (one entry a Sim or less) | under 0.5 ms each [inferred] |
| `GhostReactDeadSimPass`, `FightOrphanPass` | on | every Sim, one field or the current interaction | under 0.5 ms each [inferred] |
| `TinyUiEventRegPass`, `CustomCtlSweepPass` | on | one native `IsWindowAttached` a registered window | under 0.5 ms each [inferred] |
| `StoreWorldEventsPass`, `CookClickPass` | on | three event lists; the noted cooking processes | under 0.1 ms [inferred] |
| `SeasonsDeadSimPass`, `CasUiHandlersPass`, `SimRefsDeadSimPass`, `DeadSimCountPass` | off | return at the switch test | 0 |

[measured] is the `hourlypass:` log of phase-20261117-1133 (47 fires of about 26 ms; only these two passes were at or
above the 3 ms line). 12 + 7 of today's 19-23 ms: the likely 20 ms is those two, and mostly the first.

### 17.2 Built: `outfitwaitsavedcache` (default off)

The pass needs the `AlarmOneShot` tasks whose callback belongs to a Magic Mirror makeover. [verified, decompiled
`AlarmManager`, and `managed-callgraph.ts callers`]:
- `AlarmOneShot` is built only by `AlarmManager.InvokeYieldingAlarm` (called only by `AlarmManager.Simulate`), which adds
  it to that manager's `mAlarmOneShotList`. It leaves the list when it ends (`AlarmOneShot.Simulate`), or is destroyed by
  `RemoveAlarm` (not started), `RemoveOneShotIfNeeded` or `AlarmManager.Dispose`.
- The list is not saved (`AlarmManager.Write` writes the timers only), so a task that resumes from a save is in no list.
- An `AlarmManager` is built only by `Lot`'s constructor; the global one is the world lot's.

So with the switch on the table is walked once per world load (that catches the saved tasks; their ids are kept and
dropped when the task ends), and a later pass reads only those ids plus the lists of `AlarmManager.Global` and of every
lot. Each id is looked up in the table again, must still be that `AlarmOneShot`, and goes through the old rule
(`OwSavedOne`: makeover callback, actor gone, household rule), so the same tasks end and the same counters move. Not
save data. `outfitwaitsavedcacheverify` (default off) also walks the table in a cached pass and judges the `AlarmOneShot`
tasks the cached set lacks (§17.8: their count 6203 is information; 6210 and 6211 must stay 0).

### 17.3 Built: `hourlyspread` (default off)

`DreamNodeDeadSimPass` has no cheap exact form: a listener can be added for a node whose owner is already gone, and
nothing counts listener adds or destroyed Sims, so a pass that skips "when nothing changed" cannot prove it. Walking only
the no-Sim key (where `ActiveDreamNode.ResetListener` puts a third-party trigger, and where a destroyed Sim's
`EventListener.Key` reads 0) would be about ten times cheaper but drops the old pass's reach into other keys; not built.
Instead the stop is cut: with `hourlyspread` on, the alarm starts a task that runs the same passes in the same order, one
a tick (`Simulator.Sleep(0)` between them), so the longest stop is the longest pass instead of the sum. The work is the
same, and it leaves the world lot's row (it is a task of its own), so read the `hourlypasses:` line, not the §16 key.

### 17.4 PartnerPull: `partnerpullidle` (default off)

Each fire of the 0.5 sim-minute alarm reads the current interaction of every Sim in `LotManager.Actors` and keeps the
few that are a `Bed_ReadToSleep` or a `SocialInteractionA` whose linked half is still queued on the partner. That scan is
how a wait is found; no event or count says "nothing waits", so there is no identical early-out. The period is not
needed by the rule: the grace is 1 sim-minute, so a wait is pulled 1.0-1.5 sim-minutes after it starts. With
`partnerpullidle` on, while no wait is open only every second fire looks (1 sim-minute); with a wait open every fire runs,
so the grace is timed as before. A pull then comes 1.0-2.0 sim-minutes after the wait starts, and the idle cost halves.
`partnerpull` is on in release, so the pass cannot simply stop.

### 17.5 Names, counters, tests

| counter | meaning |
|---|---|
| 6200 `hpOwcCached` / 6201 `hpOwcWalks` | cached passes / table walks with the cache on |
| 6202 `hpOwcVerifySeen` / 6203 `hpOwcVerifyMissed` | `AlarmOneShot` tasks seen by verify walks / of those not in the cached set (information, §17.8) |
| 6210 `hpOwcVerifyEndMissed` / 6211 `hpOwcVerifyStale` | §17.8: tasks the full rule ends that the cached pass did not / ids outside the set on two passes in a row (both must be 0) |
| 6204 `hpSpreadRuns` / 6205 `hpSpreadBusy` | spread runs / hours left to a run still going |
| 6206 `hpPpIdled` / 6207 `hpPpIdleScans` | PartnerPull fires that did not look / that looked, switch on |
| 6208 `hpAqrRemoved` / 6209 `hpAqrQuits` | §17.7: our alarms removed at a world quit / world quits handled |

Log (switch `alarmtime`): `hourlypass: <name> <ms> ms` per pass of 3 ms or more as before, and one
`hourlypasses: <ms> ms, longest <name> <ms> ms, ticks <n>` per hour. Self-checks: `tools/selftest/hourly` (the walk rule,
verify, and a seeded model of 20,000 steps where the cached candidates equal the full walk on every pass, with a control
that verify reports a task outside every list; the spread order), `tools/selftest/alarmquit` (§17.7),
`tools/selftest/partnerpull` (the idle rule: every fire
with the switch off or a wait open, one in two when idle, a new wait seen within two fires). Queue
`perf-hourly-1205.json` (written, NOT RUN): BP 30 min natural, release defaults + `alarmtime` + `worldlotsplit`; arm A the
three switches off, arm B on, arm C on with verify. Build set `game-copy/perf-1205/`.

### 17.6 Found on the way, not changed

- [verified, decompiled] `OutfitWaitSavedPass` ends a task with `Simulator.DestroyObject`. For a task made in this
  session, EA's `mAlarmOneShotList` still holds the dead task (only `AlarmOneShot.Simulate` removes a started one), and
  through it the makeover and its gone actor, until the lot is disposed. A saved task (the pass's case) is in no list.
- 16 world-load starters call `AlarmManager.Global.RemoveAlarm(<static handle>)` with the handle of the world before:
  see §17.7. (The first version of this note said 17 and that the old handle needs no removal. Both were wrong: the
  17th, `EpBatch1bLogic.cs` `sEgStopAlarm`, already forgets its handle at world load, and the removal can be needed.)

### 17.7 A handle of the world before: `alarmquitremove` (default off)

`ErrorTrapSims.cs`, `PartnerPull.cs`, `CallCensus.cs`, `DeadRefs.cs`, `DishPileCap.cs`, `DormantProbe.cs`, `FireGreet.cs`,
`HiddenRoom.cs`, `HorseshoeSolo.cs`, `ModTime.cs`, `NpcStallEnd.cs`, `PcCheck.cs`, `ReactOverlay.cs`, `SaveCleanup.cs`,
`UnseenTeleportGoal.cs` and `VehicleLeaks.cs` each keep the handle of a repeating alarm on `AlarmManager.Global` in a
static and, at every world load, remove that handle before they add the alarm again.

**Is the manager per world, and are handles reused?** Read in the decompiled `AlarmManager`, `AlarmHandle`, `Lot` and
`LotManager`, with `managed-callgraph.ts callers`:
- [verified] A handle is `(lot id, ++mAlarmCounter)`, and two handles are equal when both parts are. The counter is a
  field of one manager: 0 in a new one, the saved value in one read from a save.
- [verified] A manager is built only by a `Lot`. `LotManager.AddLot` builds a new `WorldLot` at world load, and the saved
  world lot's manager then takes its place (`Lot.LoadSaveManager_ObjectGroupsPostLoad`). So `AlarmManager.Global` is a
  new object in every world, with its own counter: the same handle is issued again.
- [verified] Timers with one handle share one list, and `RemoveAlarm(handle)` clears the whole list.
- [verified] When a manager takes the global slot and the slot is not empty, it re-adds every live timer of the old
  manager under its old handle. `GameObject.Dispose` and a few others clear the timers they own; an ownerless timer, as
  all of ours are, is not cleared.
- [inferred] The slot is emptied only by `AlarmManager.ShutdownGlobalAlarmManager`. No script DLL calls it, and
  `LotManager.Shutdown` does not. Native code calls `LotManager.Shutdown` at world quit and may call this one too: the
  game binary was not searched. So our alarm is probably carried into the next world, but that is not proven.

**What can go wrong.** At the second world load of a process the starter removes the old handle from the new manager.
If our alarm was carried, that removal is needed. Either way it also ends every alarm of the new world that has the
same number: a saved one, or one added during the load. The plain case is the same save loaded twice with one more alarm
added before the starters the second time. The first starter's old handle is then the number of that extra alarm; the
starter ends it and takes the next number, which is the second starter's old handle; and so on down the line. In the
model all 16 starters end one alarm of the new world and 15 are left without their own. With the same load order both
times nothing is lost, which is why this went unseen. [inferred] No loss was reproduced in the game, and how often the
two counters meet in play is not known.

**Fix.** With `alarmquitremove` on, Instantiator's world-quit handler removes the 16 alarms from the manager that
issued their handles and sets the handles to the invalid one (`AlarmQuit.cs`). Nothing of ours is carried, and the
starters meet an invalid handle, as in a new process. It is right whether the slot is emptied or not. Two simpler fixes
are not: forgetting the handle without removing the alarm, and skipping the removal when the manager changed, both
leave the carried alarm running beside the new one. Off by default because it is not identical to the old code even
with no shared number: a carried alarm of ours can no longer fire between the quit and the starter.

**Self-check.** `tools/selftest/alarmquit` models the managers as read above and runs the old code, the fix and three
mutants over 1,080 scenarios (two and three world loads, nine save counters, five alarm counts during the load, the slot
never emptied / emptied before / after our quit handler). The fix: one live alarm per starter after every load, no
alarm of the loaded world ended. Where the old code ends no foreign alarm, the fix leaves the same alarms. The three
mutants are caught: the two above double the alarms, and "remove at quit but keep the handle" still ends foreign ones.
The model's saves hold an alarm on every second number, so its share of lossy scenarios says nothing about the game.
Not run in the game; a forced repro (two world loads in one process, one more alarm before the starters) is open.

### 17.8 Arm C failed: the verify counted ended tasks (2026-12-05)

Queue `perf-hourly-1205`, arm C (BP 15 min, seed 12345): `hpOwcVerifyMissed` 52 (wanted 0) over 127 cached passes, 41
walks and 207 tasks seen. Arms A and B passed.

**Cause.** [verified: decompiled `AlarmManager`, `OneShotFunction`, `Lot`, `LotManager`, `GameObject`; `managed-callgraph.ts
callers`; disassembly]
- No other owner exists. `AlarmOneShot` has one `newobj` site, `AlarmManager.InvokeYieldingAlarm`, which adds it to that
  manager's list. `AlarmManager` has one, `Lot`'s constructor (`LotManager.AddLot`: a `Lot` or the `WorldLot`).
  `LotManager.AllLots` holds every lot and `AlarmManager.Global` is the world lot's manager. Objects and Sims add their
  alarms to their lot's manager or to Global (`GameObject.AddAlarm`).
- Every path that takes a task off a list destroys it first: `AlarmOneShot.Simulate` (it runs after
  `OneShotFunction.Simulate`, whose `finally` calls `Simulator.DestroyObject`), `RemoveAlarm` (`TryDestroyIfNotStarted`),
  `RemoveOneShotIfNeeded` (`OnReset`, `OnDispose`) and `Dispose`.
- A destroy is deferred (docs/51 V-631-10): the id is queued and the script tick's drain takes it out of `mObjHash`
  (`Simulator.DerefObj`). The host's task lookup `0xD74240` reads the two handle maps (and the pending-add map), not that
  queue, so `HasBeenDestroyed` is also false until the drain.

So for the rest of its tick an ended task is still in the table and in no list. The verify walked the table and counted
it. The lists were complete; the count was the wrong test. [inferred] The 52 misses are such tasks: no line named them
(the log loss below), and the code leaves no other class. The new verify line names the callbacks.

**Outcome: none.** The rule ends only a makeover `ChangeOutfitCB` alarm whose actor is gone. An ended task is already on
its way out; the full walk would queue its id a second time and count [2083] once more. A live makeover task is always
in the set [verified]: `MagicalMakeover` adds the alarm with `Target.AddAlarm` (the mirror's lot manager, or Global), the
timer does not repeat, so it has left `mTimers` before the callback starts and `OnReset` / `OnDispose` cannot find it.
Only the end of `Simulate` or the lot's `Dispose` takes it off the list.

**Change (verify only; the cached pass without verify runs the same code).**
- [6203] is information.
- The rule now also judges the tasks outside the set and ends what it would end, so with verify on the pass does what
  the full walk does. [6210] `hpOwcVerifyEndMissed` counts those ends: must be 0.
- [6211] `hpOwcVerifyStale` counts ids outside the set on two verified passes in a row. An ended task is gone one tick
  later, so such an id is a live task the cache does not reach: must be 0.
- Either one makes the next pass walk. A count miss alone no longer does (arm C walked 40 times for nothing).
- The line goes to ts3native.log through `HcLine`, with the callbacks of up to four missed tasks.

Limits: [6210] also counts a makeover task with a gone actor that ended in the pass's own tick (harmless). [6211]
cannot see a live task outside the set that ends within the hour.

**Log loss.** `ShortcutLog` writes to `ts3fixes.recent`, a ring of 40 lines in memory. Only the agent's patch status
returns it; it never reaches ts3native.log, and trip shortcuts fill it in seconds. The verify lines went there. 38 other
`ShortcutLog` calls with a switch prefix (28 switches, 23 files, among them `vacexport`, `vacstoreguard`, `ageupswap`,
`outfitwaitsaved`) have the same limit; lines for ts3native.log need `DiagLine` / `HcLine`. Not changed here.

**Same blind spot elsewhere.**
- `hourlyspread`: no cache. It trusts a flag (`sHourlyRunning`) and not the task; the flag is cleared in the task's
  `finally` and at world load. No hit.
- `partnerpullidle`: its set is its own scan of `LotManager.Actors`, every second fire; no manager list. No hit.
- `mObjHash` has no other reader in ts3fixes.
- Passes that read `mTimers` / `mGameObjectIndex` (`DeadRefs.cs`, `SimResetAlarms.cs`, `BuffSharedState.cs`,
  `FightOrphan.cs`, `SandwichAlarm.cs`, `UpgradeFailAlarm.cs`) cannot see a running callback of a timer that does not
  repeat, for the reason above; the first three read Global only (where EA puts a Sim's alarms). Leads, not checked.

Self-check `tools/selftest/hourly`: 50 hours with one task ended in the pass's tick give 50 count misses and no fault;
the first verify's gate (the mutant) fails on the same history; a live task outside every list is stale on the second
pass. Queue `perf-hourly-1205b.json`: arm C only, set `game-copy/perf-1205/` rebuilt (the old packages are
`*.pre-owcfix`). NOT RUN.
