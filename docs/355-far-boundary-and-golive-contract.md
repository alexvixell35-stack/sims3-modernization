# 355. Far boundary, hysteresis and the go-far / go-live contract (SD-3, 2026-11-26)

Status: design plus a small static check. Nothing built, nothing run. Steam 1.67 (`game-copy/bin/TS3W.exe`, raw
disassembly with capstone; decompiled script assemblies, local only). EA 1.69 not checked.
Package SD-3 of docs/340 §6.2. Builds on docs/345 (SD-1), docs/341 (tick RE), docs/346 (alarm hold), docs/350 (lot
machine) and docs/353 (save flush). It does not repeat them: it fixes the parts they left to SD-3.
Ledger: docs/51 §624. Handoff: `docs/handoff/sd3-boundary-contract-1126.md`.

Every number in this doc that is not cited is a first value [inferred]; FS-4 (shadow calibration) replaces it.

## 0. Short answer

- **Near is checked when a viewer moves, not on the 5-minute pass.** docs/345 §4.2 finds both crossings in the
  boundary pass (every 5 sim minutes, about 5 s of real time at speed 1). A camera at 50 m/s covers 250 m in that
  time, more than the whole gap between the radii on Sunset Valley. So the far side stays on the pass, and the near
  side gets its own cheap scan that runs when any viewer point has moved 20 m (§2.2).
- **The ring is a lead segment.** A machine-owned Sim is near when its place is within `R_live + RingMinM` (175 m)
  of the segment from a viewer point to where that point will be in `RingLeadS` (2 s). The segment length is capped
  so near can never reach within 50 m of the far radius (§2.3).
- **Flap cannot happen by construction** (§2.5): the two sets are 50 m apart, every go-live restarts the dwell
  clock, and the ini reader enforces `FarDwellMin >= FlapWindowMin + BoundaryPassMin`. The `flap` counter stays as a
  bug detector.
- **Parking, docs/345 Q4, answered: neither a nor b.** Mechanism c (§3.2): the Sim parks itself, on its own task, at
  the idle point of EA's loop, with EA's own sleep-forever value; `SimUpdate` is removed and re-added with the two
  calls EA uses; go-live wakes the Sim with `Simulator.Wake`. No native hook, no interaction in the queue, no patch
  of a hot loop. The wake half was [inferred] in docs/341 §9.1 and is now [verified, V-624-1].
- **Go-far commits on the Sim's own task** (§3.1). The boundary pass only arms `GoFarPending`. This removes the
  race between "safe point seen" and "Sim queued itself for autonomy" that the polled form of T4 has.
- **Go-live contract: 8 lines, each with a code check, a counter and one repro** (§4, §5). 8 contract repros,
  6 boundary repros and 5 go-far repros; 19 jobs, about 3 h of game time in one correctness queue [inferred].
- **No question for Rodney.** Seven open points, all for builders (§8).

## 1. What this doc changes in earlier docs

| Doc | Was | Now |
|---|---|---|
| docs/345 §4.2 rule 5 | one boundary pass finds far and near crossings | the pass finds far crossings; near crossings come from the near scan (§2.2) and are still logged as I7 before they apply |
| docs/345 §4.2 rule 2 | ring formula left open | §2.3 |
| docs/345 §5.1 T4 | "polled by the boundary pass and on the Sim's queue-empty event" | only at the park point on the Sim's own task (§3.1) |
| docs/345 §9.2, §16 Q4 | mechanism a or b | mechanism c (§3.2) |
| docs/345 §9.3 step 4 | "restore both scheduler entries" | re-add `SimUpdate`, then `Simulator.Wake`; T18 is logged when the Sim's task has resumed (§3.3) |
| docs/345 §4.2 rule 1 | dwell "continuously" | dwell clock defined (§2.4) |
| docs/340 §3.2 | "pre-expand ring sized by time-to-view" | time-to-view orders the queue (§2.6); the ring is the lead segment |
| docs/324 §6.3 | periodic pass every 5 s of real time | sim-time pass for far, movement-driven scan for near; no real-time period anywhere |

Nothing else in docs/345 changes. States, transitions, guards, reasons, seed and PRNG are untouched; model version 1
stays 1, because the changes above are in recorded inputs (I7, I8) and in how EA is driven, not in `F(t)`.

## 2. Boundary

### 2.1 Viewer points

Camera target, camera position and every household Sim, as docs/340 §3.2. They are read once per running sim tick
into a small array (`viewers`, at most about 12 entries). A household Sim inside a vehicle counts at the vehicle's
position. The selected Sim is a household Sim, so it needs no entry of its own.

Nothing is read while the game is paused or not live (docs/345 §11). The array is reset on quit to menu.

### 2.2 Two detectors

| | Far detector | Near detector |
|---|---|---|
| Finds | `Live` Sims that may go far (T1), exclusions (T20, T21) | machine-owned Sims that must go live (T15), `GoFarPending` Sims that must stay live (T2) |
| Runs | boundary pass, every `BoundaryPassMin` sim minutes (docs/345 rule 5), sliced by count | when any viewer point is `NearStepM` or more from its anchor, and once per boundary pass |
| Walks | the sorted id list of resident `SimDescription`s | the place grid only (below) |
| Distance | to the viewer points as sampled | to the lead segments (§2.3) |
| Cost | follows the resident count, spread over the pass | follows the number of machine-owned places inside the scan box |

Near scan steps:

1. For each viewer point `p_i`: if `|p_i - anchor_i| < NearStepM` for all `i`, stop. Otherwise set every anchor to
   its point.
2. Build the lead segment of each viewer point (§2.3).
3. Query the **place grid** for the box around each segment grown by `R_live + RingMinM`. The grid is a hash map
   from a 64 m cell to the machine-owned and `GoFarPending` records whose place is in that cell. It has an entry
   only for cells that hold a record, so it has no world-size constant and an empty town costs nothing.
4. For each record found, test the exact distance. A hit is logged as an I7 input (id, viewer index, sim tick) and
   then requests T15 or T2.

Rules that keep it exact and leak-free:

- A record is in exactly one cell. It moves when its place changes (T8, T11, T13, T22) and leaves when the record is
  dropped. Counter `farsimGridEntries` must equal the number of records in states 1-8; both are 0 at the main menu.
- The near scan never reads a clock for its result. Real time enters only through the viewer speed of §2.3, and
  the result is a recorded input. A replay (DT-1, DT-2) feeds the recorded I7 lines and never runs the scan, so
  H3 of docs/341 §5 holds.
- Household check EP1 / EP3 of docs/345 §10 is unchanged: the scan only ever requests a go-live, and a go-live is
  never refused.

### 2.3 Ring: the lead segment

For viewer point `i`, with `v_i` its velocity in the XZ plane (difference of the last two samples over real seconds,
smoothed over 4 samples):

```
lead_i  = min(|v_i| * RingLeadS, LeadMaxM)
q_i     = p_i + normalize(v_i) * lead_i
near(x) = exists i: dist(x, segment[p_i, q_i]) < R_live + RingMinM
LeadMaxM = max(0, R_far - GapM - R_live - RingMinM)
```

| Key (`[FarSim]`) | Default | Why |
|---|---|---|
| `RingMinM` | 25 | covers one near scan step (`NearStepM` 20) plus slack, so a slow viewer cannot step over the edge between scans |
| `RingLeadS` | 2.0 | docs/324 §6.3 said 1-2 s ahead; the restore queue needs about 0.25-0.5 s for 60 Sims (§2.6) |
| `NearStepM` | 20 | one scan per 20 m of viewer movement: about 2-5 scans per second while the camera pans, none while it rests |
| `GapM` | 50 | docs/345 rule 2: the radii stay at least 50 m apart |
| `JumpM` | 150 | a viewer step this long in one tick is a jump (§2.7), not a speed |

With the working radii: Bridgeport and Isla Paradiso (`R_far` 450) get `LeadMaxM` 225 m, Sunset Valley (300) gets
75 m. Near never reaches past `R_far - 50`.

Two caps on top:

- A Sim that went far through the parked rule (docs/345 rule 1, second half: beyond `HandoffRadiusM` 200 m and in a
  rabbit hole or on an unseen lot for `ParkedDwellMin`) uses `LeadMaxM = max(0, HandoffRadiusM - 25 - R_live -
  RingMinM)`, which is 0 with the defaults. Its near set (175 m) then stays 25 m inside its far set (200 m). It can
  be late by the lead, and that is not visible: such a Sim is inside a rabbit hole or hidden indoors by EA's own
  low-LOD hide (docs/341 §1.5).
- If the ini makes `R_live + RingMinM + GapM > R_far`, the reader lowers `RingMinM` to fit, logs one line and
  counts `farsimRadiiClamped`. If even `RingMinM = 0` does not fit, the feature stands down (`farsimStoodDown`).

The segment test replaces docs/324's "along the camera motion vector" with something that has one definition and
one test: point-to-segment distance.

### 2.4 Dwell clock

`dwellStart(sim)` = the latest of: the tick the Sim last crossed outward past `R_far` (or met the parked
condition), its last near trigger (docs/345 rule 3), its last T2, T3, T18 or T19, and the last scope or eligibility
change. Far (rule 1) holds when `now - dwellStart >= FarDwellMin` (or `ParkedDwellMin` for the parked rule) and the
Sim is still outside.

The ini reader enforces `FarDwellMin >= FlapWindowMin + BoundaryPassMin` and the same for `ParkedDwellMin`; a
smaller value is raised and logged.

The dwell entry is the "small dwell entry" docs/345 §3.1 already names. It is dropped when the Sim comes inside
`R_far`, so the dwell table holds only Sims that are outside right now. Counter `farsimDwellEntries`.

### 2.5 Why a Sim cannot flap

`flap` = a go-far (T4) within `FlapWindowMin` of that Sim's last go-live.

1. Space: a T15 from the near scan needs `d < R_far - GapM` (§2.3). A T1 needs `d > R_far`. No position satisfies
   both.
2. Time: every go-live, whatever its reason, sets `dwellStart` to its own tick (§2.4). The next T1 is then at least
   `FarDwellMin` later, and `FarDwellMin >= FlapWindowMin + BoundaryPassMin` is enforced. So even a go-live at any
   distance (observed, `eaPush`, flush, scope) cannot be followed by a go-far inside the window.
3. A T1 needs no trigger during the dwell, so a Sim that is observed again and again never goes far.

So `flap` > 0 is a bug in the dwell clock or the clamp, not a tuning matter. The cycle rate is bounded too: at most
one go-far per Sim per `FarDwellMin`, 48 per sim day at the default. The shadow build reports
`farsimCyclesPerSimDay` (mean and p99 per Sim); FS-4 raises `FarDwellMin` if the mean is above 4 [inferred target].

### 2.6 Order in the restore queue (time-to-view)

`TTV = max(0, dist(x, p_i) - R_live) / max(v_toward, 5 m/s)`, smallest first, ties by `SimDescriptionId`.
`observed`, `eaPush`, `scope`, `jump` and every forced reason are 0 (docs/345 §9.3). The order changes only when
EA gets a Sim back, never what the Sim's state is: `F(t)` is evaluated at the tick each restore runs.

Throughput [inferred]: `GoLiveOpsPerFrame` 4 gives 120-240 restores per second at 30-60 fps. A camera running
into a dense block (60 far Sims on a 100 m front) needs 0.25-0.5 s; `RingLeadS` 2.0 leaves a factor of 4. A stage
2a restore is a wake, one `AddObject`, a flag write and a move only when the place changed, so it should cost well
under 0.5 ms each [inferred]; the counter is `farsimRestoreUs`.

### 2.7 Jumps

A viewer step of `JumpM` or more in one tick is a jump: camera cut to a Sim or lot, map view pick, household Sim
teleport, vehicle exit far away. The ring cannot lead a jump. Rule:

- the jumping point's velocity is set to 0 for 4 samples (no lead from a jump);
- a near scan runs at once at the new point;
- its hits carry reason `jump`, priority 0, and restore step 3 uses the out-of-view placement of docs/345 §9.3
  (placed at the nearest point outside the frustum, then EA routes the Sim in);
- counter `farsimJump`, and `farsimLateOnScreen` for restores whose place was on screen at step 3.

`Camera.FocusOnSim` and `Camera.FollowSim` on a far Sim are already near triggers (docs/345 rule 3) and fire before
the camera moves; the jump rule covers the Sims around the target.

### 2.8 Lots

docs/350 owns the lot boundary. Three couplings are fixed here so both specs say the same thing:

1. A Sim goes far before its lot may park, and a lot goes live before a Sim goes live onto it (docs/350 §4.2 rule
   3, M12). The restore queue asks the lot machine first and waits for its answer inside the same restore step.
2. The lot's near test uses the same viewer array and the same near scan trigger, with its own radius.
3. A Sim's place is never a household lot and never a lot a household Sim is routing to (docs/345 T11 guard).

### 2.9 Per-world edge and calibration

`t3EdgeM` comes from the sidecar `K` line (docs/343). A change of the edge (FS-4 writes a calibrated value) applies
to new T1 decisions only. It never causes a T15: a Sim already far stays far until a near rule fires. So a
calibration write cannot produce a go-live burst.

### 2.10 Game speed

Radii are metres and dwell is sim minutes, so the far side behaves the same at every speed in sim time. In real
time the dwell is shorter at speed 3, and the near side matters more: the near scan is driven by movement, so its
rate follows the viewer, not the game speed. The restore budget is per frame, so restores per real second do not
drop at speed 3. Repro B6 checks this.

## 3. Go-far

### 3.1 Contract

T4 runs only at the **park point**: the idle branch of the Sim's own loop, after EA's idle call and before EA
tests the autonomy queue [verified order, V-624-3]. It runs on the Sim's own task, so no other script task can
run between the checks and the park (script tasks are cooperative, docs/341 §1.1).

| Line | Rule | Check in code | Counter if refused |
|---|---|---|---|
| GF1 | scope and eligibility again, on this tick (docs/345 EP2, §5.3) | shared predicate + scope known + `G-elig` | `farsimHhBlockedAtGoFar`, `farsimExcl.<name>` |
| GF2 | safe point (docs/345 §5.4 lines 1-6), read on the Sim's own task | queue empty, standing, no carry, no parent, not routing, no reservation | `farsimNotSafe.<line>` |
| GF3 | unseen: not on screen, outside `R_far` by the sampled viewers, not on a household lot | `World.IsObjectOnScreen` false + distance + lot test | `farsimSeenAtGoFar` |
| GF4 | snapshot first, writes after (docs/345 §9.1); the only EA write is the needs phase | snapshot object complete before the first write | `goFarAborted` |
| GF5 | park is all or nothing (§3.2). A step that throws undoes the earlier steps in reverse order, then T2 | try / undo list | `goFarAborted` |
| GF6 | no decision after T4: the Sim is in no `AutonomyManager` queue and its `SimUpdate` is gone before it sleeps | assert at the sleep call | `farsimDecisionsWhileFar` (must be 0) |
| GF7 | never forced: no cancel, no reset, no teleport to make a safe point; `GoFarTimeoutMin` then T3 | - | `noSafePoint` |

The boundary pass does only T1 (arm) and T3 (timeout). A `GoFarPending` Sim tests GF1-GF3 on each idle pass of its
own loop, which EA runs every 2 to 20 sim ticks (docs/341 §1.3). Only pending Sims pay for that test.

### 3.2 Parking: mechanism c

Facts used:

- EA's sleep call clamps the count to `0xFFFFFC17`, and a sleep entry at that value is never counted down: it is
  EA's own "sleep forever" [verified, docs/341 §9.1]. A sleeping task is out of the run map and costs one sleep-map
  visit per `ScriptTick`.
- `Simulator.Wake` is the script call at `0x76CB30`, which calls the host's wake (`0xD77BA0`, host vtable slot
  `+0x24`). When the id is in the sleep map (host `+0x1728`) it writes 0 into the entry's remaining count, so the
  next count-down pass wakes the task. When it is not, it looks the id up in the list at host `+0xBD8` and, if
  found, records a pending wake in the container at host `+0x1764` [verified bytes, V-624-1].
- EA calls `Simulator.Wake` at 12 sites in Sims3GameplaySystems, none of them in the interaction queue
  [verified by grep, V-624-2]. So an interaction that EA adds to a parked Sim does **not** wake it; the `eaPush`
  hook of docs/345 has to.
- The idle branch of the Sim's loop ends with: EA's idle call, then the autonomy test, then a sleep of 2, 10 or 20
  ticks. `AutonomyManager.RemoveActor` exists and is what EA uses to take a Sim out of the queues
  [verified, V-624-3].
- `SimUpdate` is added with `Simulator.AddObject` in `Sim.OnStartup` and removed with `Simulator.DestroyObject` in
  `Sim.Dispose`; its id is kept in one private field of the Sim [verified, docs/341 §1.2].

Park (inside the hook at the park point, after GF1-GF4 passed), in this order:

1. `AutonomyManager.RemoveActor(sim)`.
2. `Simulator.DestroyObject` on the Sim's `SimUpdate` id; set the field to invalid, as `Sim.Dispose` does.
3. Hide with EA's low-LOD flags, marked as ours in the ownership table (docs/345 §9.2).
4. `FarHold` add for the Sim's alarms (docs/346).
5. Record state = `F(t)`, grid entry added, T4 logged.
6. Loop: `Simulator.Sleep(max)`. When the call returns, read the record:
   - state `PendingLive` with the wake flag set: leave the loop (§3.3);
   - anything else: somebody else woke the Sim. Raise `eaPush` (reason `foreignWake`), run the restore right here,
     leave the loop. Counter `farsimForeignWake`.
7. Return into EA's loop. EA's own code then tests the autonomy queue and the Sim starts from idle, which is
   contract line 3 with nothing forged.

Why this meets docs/345 V3: the Sim's task is out of the run map, its `SimUpdate` does not exist, and it is in no
autonomy queue. Nothing of the Sim runs until a wake.

Why not a: no native park is needed, so there is no hook on the walk at `0xD7F8B0`, which S3PP detours and our
TaskSeam and TaskServe already retarget (docs/68). Why not b: a parked interaction sits in the queue, so "queue
empty" is false for a far Sim, the interaction would be written into a save, and `SimUpdate` would still run every
tick.

Cost while parked [inferred]: one sleep-map visit per Sim per `ScriptTick`, tens of nanoseconds; 2,000 parked Sims
are well under 0.1 ms/s. This is the only per-tick cost a far Sim has, and it is EA's loop, not ours. If it ever
shows in a profile, the fallback is to take the entry out of the sleep map natively; not planned.

Hook site: the builder (FS-7) picks the managed method at the park point and checks it with `Fixes.InlineShape`
(docs/293) before `Fixes.Patch`. The hook must test "is this Sim pending or owned" with one table lookup and return
at once for every other Sim, because every idle Sim in town passes through it every 2 to 20 ticks.

### 3.3 Unpark (go-live step 4)

On the restore queue's task, after steps 1-3 of docs/345 §9.3:

1. Clear our hide flags; opacity 1 unless EA's low-LOD hide applies at the spot.
2. `Simulator.AddObject(new SimUpdate(sim))`, id written to the Sim's field, as `Sim.OnStartup` does.
3. `FarHold.Release(id)` (docs/346 §3.4), so EA dispatches the held timers before the Sim's first live tick.
4. Drift apply (docs/345 §6.4).
5. Set the wake flag in the record, then `Simulator.Wake(sim.ObjectId, false)`.

The Sim's task resumes on a later `ScriptTick`, inside our park loop (§3.2 step 6), which sets `resumed`. T18 is
logged then, not at the wake call: a restore counts as done when EA is running the Sim, the same rule docs/324
§6.3 uses for builds. If `resumed` is not set within `WakeTimeoutTicks` (30 sim ticks), the restore failed: T19.

The record and its grid entry are dropped at T18 or T19, never before, so a second near hit in between finds
`PendingLive` and does nothing.

### 3.4 Flush, switch off, quit

- Save flush (docs/353, docs/345 §9.4): the Sim stays asleep. Its queue is empty and its posture is standing, so
  what EA writes is a plain idle Sim. `SimUpdate` is re-added for the save and removed after it only if open point
  P3 says EA persists it; otherwise it stays removed.
- Switch off, stand-down, quit, travel: unpark all, in id order, outside the budget. For quit and travel the wake
  is still issued, so no task is left asleep when EA tears the world down.
- After a load every Sim is `Live` (docs/345 §9.1). A sleep entry of ours cannot survive a load if EA does not
  persist task sleep state; that is open point P2 and repro G5 checks it.

## 4. Go-live contract

Lines 1-8 of docs/340 §3.5. "Check" is an assert in the restore, run before T18; a failed check goes to the
fallback (line 8) and counts under the line's counter. All counters must be 0 in the correctness queue except
where a repro forces them.

| # | Line | Check in code | Counter | Repro |
|---|---|---|---|---|
| 1 | One instance per `SimDescription`, one owner | `CreatedSim` is the parked object and no second Sim object carries the description; the ownership table says machine until T18, EA after | `farsimDupSim`, `farsimTwoOwners` | C1 |
| 2 | Position from EA placement | the spot came from an EA placement call for the place of `F(t)`; route check passed; not inside the frustum, or reason is `jump` / `observed` and the out-of-view rule was used, or reason is `scene` and the Sim's opacity is 0 (§4.1); the lot is live first (§2.8) | `farsimBadSpot`, `farsimLateOnScreen` (0 outside reason `scene`), `sceneShownEarly` | C2 |
| 3 | Motives in range, EA setters, no forged interaction | every motive inside EA's range; no motive write at go-live at all (docs/345 §6.1: the curve is EA's); queue empty at wake; the only push ever made is `VisitLot` for reason `visit`, after T18, or a table row's own interaction for reason `scene` (§4.2) | `farsimMotiveOutOfRange`, `farsimForgedPush` (0 outside table rows) | C3 |
| 4 | Alarms | `FarHold.Release` ran before the wake; held timers that came due were dispatched by EA in due order; no pass-through timer was ever held (docs/346 §3.3) | `farholdLateFire`, `farholdOrderError`, `farholdPassThroughHeld` | C4 |
| 5 | Drift through EA setters, never a household relationship | both ids of a pair pass the predicate (EP7); values written through the setters of docs/347 §1 | `driftHousehold`, `driftDirectWrite` | C5 |
| 6 | Outfit, age and career valid, no dangling reference | outfit category valid for the place; age state not in transition; `IsAtWork` false unless EA's own path set it; posture standing, no carry, no parent (docs/341 §4 lines 3, 5, 7) | `farsimBadOutfit`, `farsimBadCareer`, `farsimBadPosture` | C6 |
| 7 | Budget | at most `GoLiveOpsPerFrame` budgeted restores per sim frame; order by TTV (§2.6); forced reasons outside the budget | `farsimBudgetOver`, `farsimRestoreUs` | C7 |
| 8 | Failure: home through EA, logged once, never half built | on any failed check: queue confirmed empty, `Sim.AttemptToPutInSafeLocation(sendHome: true)`, unpark, release; if that fails, EA's reset; one log line | `goLiveFallback`, `goLiveReset`, `farsimHalfBuilt` (must be 0) | C8 |

`farsimHalfBuilt` is checked by the queue after every job: a Sim that is in no ownership state and still carries
one of our marks (hide flag of ours, held alarm, missing `SimUpdate`, sleep entry of ours).

### 4.1 Line 2 exception: reason `scene` (2026-12-18, `farscene`, default off)

For the scene proof of concept (F2 of the far-Sim liveness design; `FarScene.cs`, rule `FarSceneCore.Rule2`), a
Sim may be placed inside the camera view only while its opacity is 0. It is built at a hidden footpath spot as
before (unseen, EA's own make), set to opacity 0 in the same step, moved by EA's placement onto the viewed lot,
and faded in (`SetOpacityTransition(0, 1, 1)`) only once its fade test passes; with no fade in 10 real seconds it
goes back to far and is never shown. `farsimLateOnScreen` stays 0 for every other reason; `sceneShownEarly`
counts a scene Sim made visible in view before its test passed and must be 0. Household, selected and
unknown-scope Sims never get this reason. Nothing else of line 2 changes.

### 4.2 Line 3 exception: table rows of reason `scene` (2026-12-18, `farsceneact` / `farscenepacks`, default off)

For the activity table (F7 and F8 of the far-Sim liveness design; `FarSceneAct.cs`, rule `FarSceneActCore.Rule3`), a
scene Sim of §4.1 may get one pushed interaction: the EA interaction of the table row whose object it was placed beside,
on that object, at autonomy priority, while the Sim is still hidden (opacity 0) and never for a household, selected or
unknown-scope Sim. The push goes through EA's own queue test, so EA can still refuse it; a refused push leaves the
Sim to EA's autonomy, as in §4.1. Anything else our code would push is refused and counted as `farsimForgedPush`,
which stays 0. A row that fails three times in a session (refused, or no fade on its own test) is off for the session.
Every row is pushed with autonomous = true except the dance floor: EA's tuning refuses an autonomous `Dance`, so it is
pushed non-autonomous, still at autonomy priority (PR #3 comment 7839353615). A non-autonomous push skips the tuning's
disallow-autonomous flag and the autonomous-only parts of EA's tests, so that row checks itself first: ages and hours as
every row, a community lot that is open now, the floor in the world and not charred, and music in the floor's room
(`FarSceneActCore.LotOpen`, `Music`, `WhyObj`).
Rodney's conditions for that push (PR #3 comment 7861463747): only the instance's own autonomous flag is false, the Sim's
autonomy setting is never written; the instance is at EA's normal autonomous priority and cancellable by the player, read
back before the queue add (not at autonomy priority, not cancellable or must-run: never pushed, counted as
`farsimForgedPush`; `FarSceneActCore.ShapeOk`); the same Sim gets that row again only after 30 real minutes
(`Cooling`). A read-only watch logs when the pushed dance ends or is cancelled, whether our code still holds the Sim, and
the Sim's next head interaction (chosen by autonomy or pushed, within about one Sim hour; `Watch`, line
`farsceneact: dance-end`, counters slots 9989-9997). Test: `tools/selftest/farsceneact` (`ReleaseTest.cs`) and the
dance floor checks of `farscenepacks-latenight-bp` (NOT RUN).
Nothing else of line 3 changes: no motive write, queue empty at wake, `VisitLot` stays the only push of every other
reason.

### 4.3 The scene take far: no Sim lost in the destroy window (2026-12-22, `farscene`, default off)

Finding (Alienware, PR #3 comment 7949041439 item 1, code reading, not reproduced): `ScnTake` (`FarScene.cs`, the take far
of §4.1 that farscenelease, the give-up and the save flush share) took the car reservation and the moodlets, destroyed
the Sim, ran the far model's steps (`sFsSims`, the household-lot list, `sFs.Gone`) and only then wrote the far record
(`sFt4Desc` / `sFt4Pos` / `sUhNoPh`, `sFt4.Held`). A throw after the destroy and before `Held` left a description with
no Sim, no far record and no save claim: lost to our code, and the car stayed in `sFt4Car` with no record to give it back.

Fix (branch `duet/farsim-scntake-fix-1222` on `duet/farsim-live-schoolbus`): the steps run in `FarSceneCore.Take` (pure,
selftest `tools/selftest/farview` `TakeTest.cs`), in FS-16's order: give (car and moodlet record to our tables, queue
cancelled, `DhScrub`, items and bed by `UdKeepState`), destroy, the far record, then the model's steps. The fold's own
take (`FxTakeForUnload`) was not reused: it fades on EA's alarm and finishes a minute later in `UhTick`, behind the
`unloaddesimfar` gate, which changes what a scene give-up does; `UdUndo` is fold-only and not on this base. On any throw
(EA's `ResetException` too, rethrown after the repair):
- the Sim is gone (destroyed, doomed or the description has another Sim; a `gone` test that throws counts as gone): the
  record is written again (idempotent), then the model's steps; if the record throws again the description is claimed
  for the save (`DsClaim(d, null)`, DesimSave gives it a Sim beside its home); counters `takeHeldLate`, `takeClaimed`;
  neither is `takeLost` (must be 0). `ScnTake` answers true (taken) so no caller shows or keeps a destroyed Sim;
- the Sim stays: `ScnUndo` ends a record of ours by FS-16's own `Forget`, else puts the reservation back
  (`FarSimT4Core.CarBack`), drops the moodlet record (`FbTake` only read the moodlets) and brings the items back from the
  family inventory (`sUdStash.Back`); counter `takeUndone`; `ScnTake` answers false and the caller shows the Sim as for a
  refused take. Not given back: the bed and the references `DhScrub` cleared (neither is remembered; as the fold's
  `UdUndo`), and the cancelled queue.
Every throw also counts `errors`. The four new counters are in the `farscene:` line only: the reserved slots 9838-9859
hold the first 22 (`FarSceneCore.kSlots`), and 9860 on is farwalk's. Household, selected and unknown-scope Sims are
refused before any step, as before (`IsPlayerSim`, `IsPlayerDesc`). No hook method changed, nothing of ours in a save.
[not compiled] NOT RUN.

**Pre-mortem:**
- The record written before the model's steps changes what the model sees in the same call: it reads neither `sFt4` nor
  the record there (`sFs.Gone` is the far model's own table), and Ft4Demote already writes the record first.
- A claim made by the save flush (`ScnSaveFlush` runs inside DisposeSaveHook): if DesimSave's pass ran before it, that
  description is written with no Sim (EA's own state for an unmade townie); the claim then makes its Sim at the next save.
  Only after two throws in a row.
- `gone` true while EA made another Sim of the description: the record is held for a description that has a Sim; FS-16's
  next wake or the save flush counts it foreign and `Forget` gives the car and moodlets to that Sim.
- The undo runs during a reset: it only touches our tables and the Sim's reservation and inventory, no wait.

**Static review:** diff read against e821a08d9 (`FarScene.cs` ScnTake / ScnUndo / the mirror, `FarSceneCore.cs` Take /
Repair / counters, selftest); cscdiff 0 head-only errors, no new unresolved name; selftest: no throw (order), throw at the
record (held late), model steps throw twice (held, nothing thrown out), record impossible (claimed), claim impossible
(lost counted), throw in give (car, moodlet record, items back), destroy refused (undone) or after it acted (held), EA
reset (repaired, rethrown), `gone` throwing (held), undo throwing (no throw out). The test does not compile at the base
(no seam); the base's behaviour as a mutant (no repair, refused) is killed. Mutants: FarSceneCore.cs 34 killed,
FarScene.cs 5 killed (source pins).

Household: none of the eight lines can touch a household Sim, because only machine-owned Sims are restored and a
household Sim is never machine-owned (docs/345 V2). Each repro below also reads the four household counters of
docs/345 §10 and fails on any non-zero value.

## 5. Repros

Format for FS-10: one entry per row in `tools/harness/repros.json` plus the queue job; setup through
`setup_sims` (never wait for Sims to arrive, AGENTS.md "Repro Sim setup"), camera through `camera` /
`camera_pan`, switches through `patches` / `native_set`, `"rewind": "auto"` at queue level. Saves: Baseline-BP
unless stated. All jobs run with `farsim`, `farsimt3` and `farhold` on, shadow and trace on, and the off arm is
the same job with `farsim` off (it must show the far counters at 0, which proves the job measures the feature).

Test hooks the builders must provide (ts3fixes debug commands, test builds only): `far_force_far <sim>` (skip the
dwell, still needs GF1-GF3), `far_fail <step>` (make restore step N fail once), `far_state <sim>` (print the
record), `far_hold_add <sim> <minutes>` (add a test alarm that falls due while far).

### 5.1 Contract lines (C1-C8)

| Job | Line | Setup and steps | Pass |
|---|---|---|---|
| C1 `farsim-c1-one-instance` | 1 | 10 NPCs far. Then, for each: `reflect_call` EA's instantiate for the same description while it is far; also open the relationship panel and push an interaction in the same tick | every call returns the parked Sim or goes live first; `farsimDupSim` 0, `farsimTwoOwners` 0; Sim object count per description is 1 before and after |
| C2 `farsim-c2-placement` | 2 | 20 NPCs far, in `FarHome`, `FarVenue` and (with `farsimwork`) `FarWork`. Camera pans to each place at 30 m/s, then one camera jump onto a venue | every restore spot is routable and outside the frustum at the restore tick; `farsimBadSpot` 0; for the jump, `farsimLateOnScreen` equals the Sims on that lot and each routes in; no Sim inside geometry (stuck watch 1 sim hour) |
| C3 `farsim-c3-motives-idle` | 3 | 20 NPCs far for 6 sim hours at speed 3, restores at the hour of a curve minimum and of a maximum | no motive write at go-live; all motives in range; queue empty at wake; first interaction after wake is chosen by EA's autonomy (log line names the chooser); `farsimForgedPush` 0 |
| C4 `farsim-c4-alarms` | 4 | 5 NPCs far; `far_hold_add` three alarms each: due while far (2), due after (1). Go-live after the first two are due | the two fire in due order before the Sim's first live tick, the third fires at its original due time; `farholdLateFire` 0, `farholdOrderError` 0; with a pass-through class: the alarm fires on time while the Sim stays live (never held) |
| C5 `farsim-c5-drift` | 5 | `farsimdrift` on; 10 NPCs far for 1 sim day, 3 of them friends of a household Sim (these must be `Excluded` by the tie rule; one is forced in with a test hook to exercise EP7) | drift written only through EA setters; household relationship values equal to the off arm bit for bit; `driftHousehold` 0, forced pair skipped and logged |
| C6 `farsim-c6-outfit-career` | 6 | NPCs far across a shift start (with `farsimwork` on and off), across a day change and across a season outfit change | outfit valid after restore; `IsAtWork` false unless EA placed the Sim; no age-up missed (the `ageUp` exclusion fired first); script errors 0 |
| C7 `farsim-c7-budget` | 7 | 80 NPCs far on one block (`spawn_sims` + `far_force_far`); camera runs at them at 60 m/s; second pass at speed 3 | budgeted restores per frame never above `GoLiveOpsPerFrame`; all live before `d < R_live`; frame time p99 during the burst reported; `farsimBudgetOver` 0 |
| C8 `farsim-c8-fallback` | 8 | `far_fail` on each of steps 1-7 in turn, one Sim each; then a failure of the fallback call itself | Sim at home, standing, empty queue; `goLiveFallback` 7, `goLiveReset` 1; one log line each; `farsimHalfBuilt` 0; held alarms released |

### 5.2 Boundary (B1-B6)

| Job | Steps | Pass |
|---|---|---|
| B1 `farsim-b1-edge-walk` (docs/345 M5) | camera oscillates across `R_far`, then across `R_live + RingMinM`, every 5 sim minutes for 2 sim hours; repeated with a household Sim walking the same line | `flap` 0; cycles per Sim at most 1 per `FarDwellMin` |
| B2 `farsim-b2-fast-pan` | camera crosses the town at 30, 60 and 120 m/s | every restore finishes before `d < R_live`; `farsimLateOnScreen` 0; near scans per second reported |
| B3 `farsim-b3-jump` | camera cut onto a far venue; map-view pick of a far lot; household Sim teleported 500 m | `farsimJump` equals the cuts; Sims appear out of view and route in; no pop in view (frames kept, `recordGif`) |
| B4 `farsim-b4-observed-far` | relationship panel opened every 5 sim minutes on Sims 600 m away, for 2 sim hours | those Sims go live once and never go far while observed; `flap` 0 |
| B5 `farsim-b5-clamp` | ini with `LiveRadiusM` 280, `FarRadiusM` 300; then 300 / 300 | first: `RingMinM` lowered, one log line, `farsimRadiiClamped` 1, feature runs; second: stand-down, everything live |
| B6 `farsim-b6-speed3` | B2 at 60 m/s with game speed 3; pause in the middle of the pan for 30 s | same pass rule as B2; while paused no transition (docs/345 M21) |

### 5.3 Go-far (G1-G5)

| Job | Steps | Pass |
|---|---|---|
| G1 `farsim-g1-own-task` | 20 NPCs made eligible; trace on | every T4 is logged from the Sim's own task id; `farsimDecisionsWhileFar` 0 over 6 sim hours; no `SimUpdate` step for a parked Sim (shadow counter) |
| G2 `farsim-g2-abort` | `far_fail` on park steps 1-5 in turn | Sim stays `Live`, fully normal (autonomy queue membership, `SimUpdate` present, not hidden, no held alarm); `goFarAborted` 5; `farsimHalfBuilt` 0 |
| G3 `farsim-g3-foreign-wake` | `reflect_call` `Simulator.Wake` on a parked Sim; push an interaction on another (docs/345 M10) | both go live at once and whole; `farsimForeignWake` 1; the pushed interaction runs after the restore |
| G4 `farsim-g4-reset` | `reflect_call` EA's reset on a parked Sim; then destroy another (docs/345 M13) | reset: go-live or T24 with no error, no sleep entry left; destroy: T24, sizes drop |
| G5 `farsim-g5-save-load` | save with 20 parked Sims, reload, 3 times; then quit to menu | the `.sims3` equals the off-arm save (FS-10 save check); after load every Sim runs (each logs an idle pass within 30 sim ticks); `farsimRecords`, `farsimGridEntries`, `farsimDwellEntries` 0 at the menu |

Game time [inferred]: 19 jobs of 6-12 minutes each with rewind, about 3 h in one correctness queue. No timing
job is in this list; timing is FS-13.

## 6. Counters and leak rules added by this doc

`farsimGridEntries`, `farsimDwellEntries`, `farsimJump`, `farsimLateOnScreen`, `farsimRadiiClamped`,
`farsimCyclesPerSimDay`, `farsimRestoreUs`, `farsimForeignWake`, `farsimSeenAtGoFar`, `farsimNotSafe.<line>`,
`goFarAborted`, `farsimHalfBuilt`, `farsimDupSim`, `farsimTwoOwners`, `farsimBadSpot`, `farsimForgedPush`,
`farsimMotiveOutOfRange`, `farsimBadOutfit`, `farsimBadCareer`, `farsimBadPosture`, `farsimBudgetOver`. Slots are
reserved by the builders with `tools/registry.ts`.

Leak rules (no-leaks rule of docs/340 §1.3): the place grid, the dwell table and the viewer array each drop an
entry with its record or Sim, reset on quit to menu, have a size counter above and a queue check (G5).

## 7. Who builds what

| Part | Package |
|---|---|
| Dwell clock, far detector and clamps (§2.4, §2.5, §2.9), ownership table | FS-6 |
| Park point hook, mechanism c, unpark, wake timeout, go-far lines GF1-GF7 (§3); restore checks of lines 1-6 and 8 (§4) | FS-7 |
| Line 4 with `FarHold`, `eaPush` and `foreignWake` | FS-8 |
| Test hooks and the 19 jobs (§5) | FS-10 |
| Viewer array, near scan, place grid, lead segment, jumps, TTV order, line 7 (§2.1-2.3, §2.6, §2.7) | FS-11 |
| First values of `RingMinM`, `RingLeadS`, `NearStepM`, `FarDwellMin` | FS-4 (shadow) |

FS-7 comes before FS-11 in docs/340 §6.3. Until FS-11 lands, FS-7 runs the near test inside the boundary pass
with no lead (`RingLeadS` 0) and a shorter `BoundaryPassMin` of 1; the B2, B3 and B6 repros belong to FS-11.

## 8. Open points (none for Rodney)

| # | Point | Who |
|---|---|---|
| P1 | The managed method to patch at the park point, and that EA's transform does not inline it (`Fixes.InlineShape`) | FS-7 |
| P2 | Is a task's sleep state written into a save? If yes, the flush must wake and re-park around the save | FS-7, static read of the task save path; repro G5 |
| P3 | Is `SimUpdate` persisted, or always rebuilt by `Sim.OnStartup` after a load? | FS-7; repro G5 |
| P4 | What does EA's reset do to a task that sleeps with the forever value? The teardown at `0xD80620` handles flagged task contexts (docs/341 §9.1); the sleep-map entry of a torn-down task was not followed | FS-7; repro G4 |
| P5 | The list at host `+0xBD8` and the container at `+0x1764` that `Simulator.Wake` uses for a task that is not asleep: named from the code shape only | only if a builder needs the not-asleep path |
| P6 | Real camera speeds (edge scroll, keyboard, zoomed out) to check `RingLeadS`; no measurement exists | FS-4, from the shadow build's viewer log |
| P7 | EA 1.69: `0x76CB30` and `0xD77BA0` not located there | RX lane (docs/345 Q9) |

### 8.1 Decisions taken by FS-7 (2026-12-04; the owner may override each)

| # | Decision | Basis |
|---|---|---|
| P1 | The park point is `Sim.LoopIdle`, already swapped by the shared `LoopIdleHook` (issue #92 frame limit); the park step runs at the end of `IdleHook` (after EA's idle body and the queuewake step, before EA's autonomy test). No second patch, so `Fixes.InlineShape` adds nothing: the swap exists and is in `docs/data/swap-stack-audit.csv` (row updated: the hook body now sleeps for a parked Sim). The test needs `Simulator.CurrentTask == sim.ObjectId` (GF2), because `LoopIdle` is also called from inside interactions | [verified, FS-6 handoff: decompiled `Sim.DoInteraction`] |
| P2 | EA saves every script task's stack (`TaskStateCollection`, docs/242), so a parked Sim would be saved inside our sleep. The flush therefore unparks and wakes every parked Sim before EA's save (T15 `flush`, T18), no hide toggling; the save holds a woken task inside our hook body that returns into EA's loop (record gone) after the save or the next load. The Sims go far again by the normal rules. Whether EA also saves the remaining sleep count is still not read; the wake makes it 0 either way | stack save [verified, docs/242 / `SavedStacks.cs`]; sleep count [inferred]; repro `farsim-park-save` |
| P3 | `SimUpdate` is never persisted for our purposes: `Sim.OnStartup` always adds a new one, so nothing is re-added around a save | [verified, FS-6 handoff]; not persisted itself [inferred] |
| P4 | EA's reset of a sleeping parked Sim throws into its task: the park loop's `finally` undoes every mark (unhide, `SimUpdate` back, hold released, row released) and logs T15 + T19 (or T24 for a destroyed Sim). The sleep-map entry of a torn-down task (`0xD80620`) is still not followed | [inferred]; repro G4 (FS-10) |
| T4 gate | No switch parks a Sim without the hold (owner review, issue #841). The park asks `FarHoldSim` first, before any write. While it refuses (until FS-8) the go-far stops: nothing written, one capped "would park" line, counter 5172, the record stays `GoFarPending` and times out (T3). The full park / unpark path is built behind that gate and runs offline with a fake hold (`tools/selftest/farsimpark`) | docs/345 §6.5 |
| Hold key | `FarHoldSim` / `FarReleaseSim` get the Sim's `ObjectId.Value` (the alarm owner is `Timer.ObjectRef`, the Sim object, docs/346 §3.3); FS-8 may change the key | [inferred from docs/346] |
| Order | Hold first, then `RemoveActor`, `SimUpdate` destroyed, hide, T4 (the doc's step 4 moved to the front). Nothing else runs between the steps (one task, cooperative), so the order changes no outcome, and a refused hold leaves the Sim untouched | docs/341 §1.1 |
| Line 2 | Stage 2a never moves the object: the restore spot is where EA's own routing left the Sim. The move to the place of `F(t)` (home lot spawn, venue point) is FS-11's place grid. On screen without the `observed` reason fails line 2 and falls back home | - |
| Line 5 | FS-7 writes no drift (docs/345 §6.4 apply is not built); the check counts any drift write as a failure | - |
| Line 7 | Until FS-11: 4 restores per sim frame for near / ring / trigger / due / visit, forced reasons at once | §7 |

### 8.2 Decisions taken by FS-8 (2026-12-04; the owner may override each)

The owner's review on issue #841 replaces docs/345 §6.5's take mode (due timers moved to a side list and fired late at
go-live): no park may freeze a far Sim's timers. FS-8 builds the hold without take mode, in
`FarHoldSims.cs` / `FarHoldSimCore.cs`, under `farhold` (default off).

| # | Decision | Basis |
|---|---|---|
| Hold | `FarHoldSim(ObjectId.Value, OwnerFS)` adds a row to FarHold's Sim set and nothing else. It refuses household, selected and unknown-scope Sims (`IsPlayerSim`, also a Sim it cannot find; `HouseholdToo` is not read), `farhold` off or in shadow, a missing Hook A or queue reader, and a Sim with an alarm already due (a global `Simulate` that slept inside a callback may still fire it, because EA's loop keeps the time it read at its start) | docs/346 §3.6; `Simulate` [verified, decompiled] |
| Key | The Sim's `ObjectId.Value`, as FS-7 guessed: docs/346 §3.1 keeps held Sim object ids, and a Sim alarm's `ObjectRef` is the Sim object | docs/346 §1, §3.3 |
| Due alarm | Hook A (prefix on `AlarmManager.Simulate`, every manager, only while a Sim is held or parked) walks the due part of EA's queue read only. A due, not cleared timer whose owner is a held or parked Sim, or that Sim's `SimDescription`, makes the Sim leave the park there: FS-7's restore (lines 1-6, line-8 fallback, unpark, row released, `Simulator.Wake`) with reason `eaPush` (T15), outside the budget. Then EA's own loop fires the alarm on its tick, in its order. The walk runs again (up to two wake passes) because a restore can yield; a timer still due with its owner held counts `farholdLateFire` [5207], must be 0 | queue = 0-based binary min-heap on the due tick, a head fires while due < now [verified, decompiled `PriorityQueue.RemoveAt`, `AlarmManager.Simulate`] |
| Re-timed | Followed for free: `SetNewAlarmTime` / `UpdateAlarmTime` queue a clone at the new tick and mark the old one cleared; the walk skips cleared timers, so it wakes for the new tick only | [verified, decompiled `SetNewAlarmTime`]; offline `tools/selftest/farholdsim` |
| Persisted vs NeverPersisted | No difference: nothing leaves EA's queue, so `AlarmManager.Write` (walks the queue, writes `Persisted` timers with a callback) writes exactly what vanilla writes. Hook B (docs/346 §3.5) is not needed | [verified, decompiled `Write`] |
| Save | FS-7 unparks every Sim before EA's save (§8.1 P2); held alarms were never out of EA's manager. Rows are runtime only; nothing far is in the `.sims3` | §8.1 |
| eaPush | Wake on push, as this doc's §3.2 says ("the eaPush hook has to"): `InteractionInstance.OnAddedToQueue` (QueueWake's existing swap, one line) wakes the parked Sim's task; the park loop sees a foreign wake and restores inline on the Sim's own task (§3.2 step 6), then the Sim runs the interaction. Cost: one table lookup per add while a Sim is parked | docs/345 §6.2 (work push = eaPush T15) |
| Level change | `Career.PromoteIfShould`, `Career.DemoteSim`, `XpBasedCareer.LevelUp` (every EA level-change entry: `PromoteSim` calls the first, story progression's `PromoteDemote.Execute` calls `PromoteSim` / `DemoteSim`) wake a held or parked owner before EA's body runs. Never a level change on a held Sim | RX-6, docs/901 §3.2 (four paths throw without a Sim); callers [verified, call graph] |
| FarWork / FarSchool | Not built. docs/345 §6.2 leaves the push guard of the computed shift "not designed here", and pay / performance at T9 would run beside EA's own shift unless the work-day push is suppressed (a modelled alarm: needs its own contract and switch). Built instead: the guard. EA's go-to-work alarm is owned by the `SimDescription` [verified, decompiled `Occupation.CreateGoToWorkHandle`], so the due walk wakes the Sim before it fires; school uses the same `Occupation` alarm [inferred]. EA runs every shift, also with `farsimwork` on (then a shadow-plan switch only) | docs/345 §6.2, §16 Q3 |

Open for the owner:

- FarWork / FarSchool model: may FS-x suppress EA's work-day push for a far Sim (its own default-off switch, docs/345 §6.2
  push guard), or should EA always run shifts in stage 2a?
- Churn: a Sim that owns a short repeating alarm wakes at each fire and goes far again after its dwell. The wake log
  names the callback (`farhold: <Sim> leaves the park before its alarm <Type.Method> fires`); FS-13 measures. A park
  could skip Sims whose next own alarm is within the dwell time; not built.
- Career joins (`Career.JumpStartJob`, `SetStartingLevel`) also run `SetLevel` overrides; FS-8 does not guard them (a
  far Sim in stage 2a keeps its object, so nothing throws). Guard them too?
- The in-game repros hold an NPC with a row only (no FS-7 park: that needs FS-10's forced go-far). The walk, the wake
  and the release are the same code; the park and unpark path itself is covered offline by `tools/selftest/farsimpark`.

### 8.3 Decisions taken by FS-9 (2026-12-04; the owner may override each)

FS-9 builds the observation hooks and drift live in `FarSimLive.cs` / `FarSimLiveCore.cs`, no new switch (the far
machine's switches, all default off; drift only with `farsimdrift`). Counters 5211-5219 (docs/registry.md).

| # | Decision | Basis |
|---|---|---|
| Sites | `Camera.FocusOnSim` (the 6-argument overload the other three call) and `Camera.FollowSim(Sim, bool)` (U8), `MapTag.ClickedOn` and `NPCSimMapTag.ClickedOn` (U6; the override does not call the base), the `HudModel.CurrentRelationships` getter (U1, every row of the returned list), and a household Sim adding an interaction whose target is a parked Sim (QueueWake's existing `OnAddedToQueue` swap, one line in `FpPushed`). Six new swaps, rows in `docs/data/swap-stack-audit.csv` | docs/342 §3-4 [verified sites]; `FollowSim`, `ClickedOn` bodies [verified, decompiled] |
| Not hooked | U5 pickers (19 call sites): a picked far Sim gets an EA push or a household interaction, both wake it (FS-8 `eaPush`, the contact line above). U7 selection: a selected Sim is selected scope, so the per-frame scope poll (EP6) promotes it in the frame the restore queue runs; no swap on `PlumbBob.DoSelectActor`, which HitchCause swaps only in diagnostic builds | docs/345 §5.3 scope rule |
| Timing | A hook only queues the id. The far task drains the queue after the scope poll, in id order: T2 (pending) or T15 (far) with reason `observed`, then FS-7's restore at once (forced reason). The Sim is unhidden one frame after EA's camera code read it; stage 2a never moves a parked object, so that read is right, and line 2 accepts the on-screen restore for `observed`. While paused nothing drains (docs/345 §11, no go-live while paused) | docs/355 §8.1 line 2 |
| Travel | `GameStates.StopOperationsThatCannotTravel`, the first call of `TravelToVacationWorld`, unparks every parked Sim before EA's travel save (as the save flush). That it is the first step of every travel entry is [inferred] | `TravelToVacationWorld` [verified, decompiled] |
| Motives | At the park (after T4) a motive with an auto-satisfy curve that EA has not phased (`AutoUpdated` false) gets the snapshot's seeded phase in `MotiveTimeDelta`, `AutoUpdated` true. EA's first update after the go-live then takes the curve at the model's phase instead of a `RandomUtil` draw. No motive value is written; docs/345 §16 Q6 (write access) is answered: both are public fields | `Motive.Update`, `AutoSatisfyMotive` [verified, decompiled]; docs/911 §2.4 |
| Drift | At each restore (before the checks) and at the save / travel flush: every snapshot pair whose other side is far gets the model drift of the midnights both spent far (not the go-far day, so a pair never counts a midnight twice across restores), `RelDriftDay` with the lower id's episode, the per-stretch cap 15, at most 14 days; cut so `CalculateLTRState` keeps the current state; written with `SetLiking(current + delta)` on the existing relationship. The pair then leaves the other side's snapshot (one write per pair). Never a pair with a player side (IsPlayerSim / IsPlayerDesc on both, again at the write), never a pet pair (EA's pet best-friend check draws from `RandomUtil`) | docs/345 §6.4, docs/347 §1.1-1.2 [verified setter and state check]; offline `tools/selftest/farsimlive` |
| Line 5 | The check now fails on a drift write that reached a player pair (`driftHousehold`, counter 5218, also the machine's `CDriftHousehold`, which stands the machine down) instead of on any drift write | docs/345 §6.4 |
| Not built | Skill drift (shadow only until docs/347 I-616-3), career drift (needs FarWork, not built), the move to the place of `F(t)` (FS-11 place grid) | §8.1 line 2, §8.2 |

Open for the owner:

- Place: a restored Sim stands where EA's routing left it, not at the place of `F(t)`. Should FS-9's restore already move
  it (EA placement on the model's lot, out of view), or does that wait for FS-11's place grid as decided in §8.1?
- Drift counts only midnights both sides spent far (the shadow counts the go-far day too). docs/911 §4 item 3 found model
  drift too high on IP; this halves short stretches. Keep, or match the shadow's rule?
- The relationship-panel hook promotes every listed far Sim while the panel is open (docs/342 decision 8). Should a
  listed Sim also be held live while the panel stays open (B4), or is the dwell enough?

### 8.4 Decisions taken by FS-10 (2026-12-04; the owner may override each)

| # | Decision | Basis |
|---|---|---|
| Forced go-far | `FarSimCorrectCheck "force-arm N"`: the N lowest-id NPCs that are eligible (GF1), outside rabbit holes and farther than R_far from every viewer point of the last pass get their dwell clock moved back by `FarDwellMin` and their queue cancelled (as `setup_sims`); then the machine's own T1. GF2-GF7, the snapshot, the hold and the park run unchanged on each Sim's task. No `far_force_far` console command: the harness calls the check by `reflect_call` | §5 test hooks |
| Lines | One repro per line on the lowest-id parked Sim not used before: timer (`farsim-fs10-timer`), level change, EA push (`Sim.MakeSimGoHome`), camera fly-to (`Camera.FocusOnSim`), camera follow (`Camera.FollowSim`, unlocked after; `farsim-fs10-follow` replaces the selection line: `PlumbBob.ForceSelectActor` on an NPC runs EA's `CheckForChangeInActiveHousehold`, which switches the active household, calls `OnBecameUnselectable` on its Sims and marks the NPC household protected [verified, decompiled `PlumbBob.DoSelectActor`]; selection is covered by the scope poll only), household contact (the active Sim adds Chat), travel (the hook's body; EA's travel is not run), drift (`farsimdrift`, ~7 min at speed 3, then the travel flush), save + reload (`farsim-fs10-save-rt`). Each check: the Sim left the park, the line's counter moved, every must-be-0 counter is 0 | §4 lines 1-8 |
| Not built | `far_fail` (G2 / C8: FS-7's `FailStep` covers the park offline and in `farsim-gf5-abort`), `far_hold_add` (the timer line adds its own alarm), C1 / C2 / C3 / C7 jobs and B1-B6 (FS-11 boundary), G1 / G3 / G4 in game | - |
| Save compare | No byte compare in the queue: two saves of a running town always differ. The round trip checks the reload in game; `node tools/harness/save-diff.ts FS10-RT-Off FS10-RT-On` by hand must show no resource type only in the on save | - |

### 8.5 Decisions taken by FS-11 (2026-12-04; the owner may override each)

FS-11 builds §2.1-2.3, §2.6, §2.7 and line 7 in `FarSimRing.cs` / `FarSimRingCore.cs` under `farsimring` (default off,
needs the live driver), and the place move under `farsimplace` (default off). Counters 5300-5309 (docs/registry.md).

| # | Decision | Basis |
|---|---|---|
| Viewers | Sampled every far frame (camera target, camera position, every household Sim), speed over the last 4 steps in real ms (`Environment.TickCount`, the only real-time input, §2.2) | §2.1, §2.3 |
| Near scan | When a viewer moved `NearStepM` 20 from its anchor, at a jump, and once per `BoundaryPassMin`. Grid of 64 m cells over parked Sims only (their object never moves in stage 2a); it is re-synced from the park table whenever the park count or the park total changes, so no exit path needs a hook. A `GoFarPending` Sim (EA's, it moves) is tested by its current position: inside the ring it takes T2 reason `ring`, which restarts its dwell | §2.2 |
| Ring | `RingMinM` is FS-6's `RingCm` (25, clamped there); lead = speed x `RingLeadMs` 2000, capped at `LeadMax = R_far - GapM - R_live - RingMinM`, so no near hit lies within 50 m of `R_far`. With FS-6's `FarDwellMin >= FlapWindowMin + BoundaryPassMin` this is the §2.5 proof; offline the same sweep without the clamp flaps (`tools/selftest/farsimring`) | §2.3, §2.5 |
| Jump | A step of `JumpM` 150 in one sample: speed 0 for 4 samples, scan at once; hits restore with reason `observed` (priority 0, line 2's out-of-view rule as for observed), since the model has no `jump` reason and adding one changes the trace format | §2.7 |
| Spread queue | Budgeted reasons (near, ring, trigger, due, visit) restore in TTV order, ties by id, at most `GoLiveOpsPerFrame` 4 a far frame; forced reasons at once. Parks: at most `GoFarOpsPerFrame` 4 a frame, the rest wait for their next idle pass (counter 5305). Keys through `FarSimShadow "set <key> <n>"` | §2.6, line 7 |
| Place move | `farsimplace`: a restore that passed lines 1-6 moves the Sim, still hidden and asleep, to the lot of `F(t)` with `GlobalFunctions.PlaceAtGoodLocation` (EA's `World.FindGoodLocation` then `SetPosition` / `SetForward` [verified, decompiled]); refused for a world lot, a lot a household owns (`Lot.Household` set, which includes the Sim's own home: FarHome Sims are never moved), a viewer or household-Sim lot, a lot inside the ring, or a Sim on screen. No route push (line 3 allows only `VisitLot`). What EA does with a sleeping hidden Sim that was moved is [inferred] | §8.1 line 2, §2.8 rule 3 |
| Repros | `farsim-fs11-sweep` (the camera lerps onto the parked Sims and home 4 times, waits past the dwell, sweeps again; flap 0, late on screen 0, budget over 0), `farsim-fs11-place`. B1-B6 are not separate jobs: B1 / B2 are the sweep, B5 is `farsim-own-clamp` (FS-6) | §5.2 |

Open for the owner:

- Place move onto the Sim's own home lot: the rule "never a lot a household owns" refuses it, so a FarHome Sim is never moved. Allow the
  Sim's own NPC household's lot?
- Jumps restore with reason `observed`; a `jump` reason in the model (and the trace) would keep the two apart. Worth a model version bump?
- Real camera speeds (§8 P6) still unmeasured: `RingLeadMs` 2000 and `NearStepM` 20 are first values.

### 8.6 Decisions taken by FS-14 (2026-12-04; the owner may override each)

FS-14 builds NRaas StoryProgression precedence in `FarSimNraas.cs` / `FarSimNraasCore.cs` under `farsimnraas` (default
off). Counters 4909-4919 (docs/registry.md).

| # | Decision | Basis |
|---|---|---|
| Precedence | **The Sim wakes first; the action never waits.** A story action that reaches a held or parked Sim makes it leave the park through FS-7's restore (T15 `eaPush`, forced, outside the budget) before EA's body runs; the action then runs on a live EA-owned Sim. A wait would need a deferred-action queue inside NRaas's own flow (not ours to patch) and would leave a parked Sim exposed to whatever runs next. StoryProgression never takes a row (§5.3 `modOwned` is not used) | docs/324 §4 decision 4 ("promotes it first ... the scenario then runs on a real Sim"), docs/347 §3.1 ("promote first, then let it run"), docs/345 §5.3 |
| Already covered | Interaction pushes (SP's `ManagerSituation` push helpers end in EA's queue: FS-8 `eaPush`), alarms of the Sim or its description (EA's ageing and go-to-work: Hook A), career level changes (FS-8), `ManagerSim.Instantiate` / `PushVisit` (stage 2a keeps the object, so they build nothing), a destroy (FS-7 T24: the park loop's `finally`, `FsGonePoll`). Additive writers (relationships, skills, funds, `JobPerformanceScenario`): no hook (docs/347 §3.3) | §8.1, §8.2, §8.3 |
| Added | EA entry points that EA's and NRaas's story progression both reach; no NRaas method is patched: `Household.Add` (move-in, marriage, adoption; DoorGen's swap), `Household.Remove(SimDescription,bool)` (move-out, split, death; doorlockowner's swap), `CareerManager.AcquireOccupation` (job join; sppensionprompt's swap), `Career.LeaveJob` (quit, fired, retire; leavejobdispose's swap), `AgeUp.Execute` (every age-up of a Sim with a body; one new swap, row in `docs/data/swap-stack-audit.csv`). One line each, before EA's body; cost one set lookup while nothing is parked | `Household.Add` / `Remove`, `AgeUp.Execute` [verified, decompiled]; that SP calls these [inferred: docs/347 §3.1, its managers go through EA's household and occupation calls] |
| Detection | Assembly `NRaasStoryProgression` and the types `ManagerSim`, `ManagerHousehold`, `ManagerSituation` (`NRaas.StoryProgressionSpace.Managers`), by name at the first machine start; no reference. Found types are logged and counted (4910); missing names change nothing, since the guard sits on EA's methods | names [verified, docs/data/nraas-source-map.csv] |
| Switch off | No wake; a touch on a parked Sim is counted (4916, read). With StoryProgression loaded and `farsimnraas` off, the machine stands down at its start (docs/345 §14 compat rule: logged once, counter 4919, not `farsimStoodDown`) | docs/345 §14 |
| `ownerConflict` | A touch that finds the Sim still parked after the wake (4917) adds to the machine's `COwnerConflict`, so the next audit stands the machine down. Must be 0 | docs/345 §13.3 V1 |
| Repro | `farsim-fs14-story`: `force-arm 4`, then `Household.Remove` and `Household.Add` of the lowest-id parked Sim whose household has 2 or more members; the Sim leaves the park before EA's Remove body. No NPC is selected (§8.4) | - |

Open for the owner:

- Other job entry points (`Occupation.AssignOccupation`, `CareerManager.AssignJob` / `AssignSchool`) are not guarded: a
  job assigned that way to a parked Sim counts nothing. Which ones does StoryProgression's job finder call?
- Situations SP starts (`PushGathering`, `PushMeetUp`) assign roles before their first push; the push wakes the Sim, so
  the role is set on a parked Sim for a moment. Guard `SituationComponent.AssignRole` too?
- EA's own story progression goes through the same guard (FS-15 runs both nights).

### 8.7 Decisions taken by FS-16 (2026-12-04; PENDING RX-9 SIGN-OFF; the owner may override each)

FS-16 builds the T4 placeholder (docs/324 T4, the Sim half of lazy instantiation, docs/340 §6.5) in `FarSimT4.cs` /
`FarSimT4Core.cs` under `farsimt4` (default off; it also needs `farsim`, `farsimt3` and `farhold` on and
`farsimshadow` off). RX-9 (docs/922 §4, branch `research/rx5-rx9-1204`) is an unsigned draft: nothing here may turn on
before the owner signs it. Counters 5540-5559 (docs/registry.md; 6040-6059 before 2026-12-06). Built, NOT RUN.

| # | Decision | Basis |
|---|---|---|
| What is held | The `SimDescription` (EA keeps it), EA's own `Sim.Placeholder` (base class, object `SimPlaceholder`, P1) at the Sim's spot on its home lot with the description in its field, and our runtime record: description ref, placeholder ref, last position, tick held. No sidecar line: nothing a load needs (every placeholder is rebuilt before a save) | docs/349 §1.3-1.4 [verified, decompiled `Sim.Placeholder`] |
| Demote | Only a Sim FS-7 has parked and asleep, in `FarHome`, standing on its home lot (P3), past R_far + 50 m and not on screen, after 30 sim-min. EA's `DoDematerialize` loop waits until the Sim is idle and standing; a parked Sim already is, so its tail runs inline on the shadow task: `CreatePlaceholder(sim)`, the description field set as `RunDematerialize` does (reflection on `mSimDescription`), FS-7's marks undone and the FS-8 row released while the object id is valid, `Sim.Destroy`. No EA one-shot task: a save inside its 60-tick sleep would leave vanilla a placeholder nobody rebuilds. One demote a frame | P1, P2; one-shot saved [inferred from docs/242 task stacks] |
| Model | The model sees T24 (gone, counted in `gone`): it holds ids of Sim objects only. FS-16 owns the T4 Sim until the rebuild; the next boundary pass finds the rebuilt Sim as `Live` | docs/345 T24 |
| Rebuild | EA's `Placeholder.Rematerialize`: `SimDescription.Instantiate(Position)`, facing, `AttemptToPutInSafeLocation(false)`, outfit, then the placeholder destroys itself (P5). If our placeholder object was destroyed by someone else: the same `Instantiate` at the last position (counted 5556) | [verified, decompiled] |
| Wake first | Before EA's code runs: every career level-change entry (FS-8's `PromoteIfShould`, `DemoteSim`, `XpBasedCareer.LevelUp` swaps), a due alarm owned by the description or its occupation (FS-8's Hook A: go-to-work, work-day end, ageing; rebuilt right after the read-only walk, before EA's `Simulate`), every FS-14 story entry (`Household.Add` / `Remove`, job join / leave, `AgeUp.Execute`). No new swap | docs/922 §4.3 rule 1; docs/901 §3.2; reach of death into `Household.Remove` / `Career.LeaveJob` [inferred] |
| Never demoted | Household, selected, unknown scope (`IsPlayerSim`, `FsExcl` scope first; HouseholdToo not read); children and younger; teens and elders only with `fartakete` off (docs/1056: on by default, elders only with Hook A patched); `Medical` and `LawEnforcement` careers (C-a, C-c, W-1, W-2: the work-day-end, death-cleanup and beeper sites); every `FsExcl` reason (pregnant P7, situation, service, ties, timed buff) | docs/349 §1.4, §2.3 |
| Frame rebuild | Inside R_far of a viewer point or the placeholder on screen (2 a frame), the description joined the active household, aged out of the take ages (young adult / adult; plus teen / elder with `fartakete`, docs/1056; also when the switch goes off), or became invalid. P4: a Sim built by any other path (household switch, moving, prom, NRaas) drops our record and destroys our placeholder | P4, M1-M3 |
| Save | Every placeholder is rebuilt in the save hook before `OptionsModel.SaveGame` writes, and at the travel flush; the `.sims3` holds plain EA Sims and no placeholder of ours. A description left with no Sim counts 5551 (must be 0). Switch off: rebuilt. World quit: dropped, nothing built | docs/340 §3 L2 save rule; §8.1 P2 |
| Repros | `farsim-fs16-placeholder` (demote, camera to the home lot, approach rebuild, the rebuilt Sim followed), `farsim-fs16-level` (`PromoteIfShould` on a placeholder), `farsim-fs16-save`, `farsim-fs16-household` (HouseholdToo=1 job); queue `fs16-1204` | - |

Open for the owner:

- RX-9 sign-off (docs/922 §4.3) before any ON, and RX-2b (NRaas walks) is still missing from it.
- `SocialComponent.FindSimsOfRelationshipType` (docs/922 §4.3 rule 4, O3): its 13 sites are not read; a far friend in
  T4 is absent from those lists.
- The death path's reach into `Household.Remove` / `Career.LeaveJob` before the career cleanup is not read; the two
  careers with throw sites are excluded, so only that cleanup's other careers would run on a placeholder.
- Load: a save never holds our placeholders, so the P4 load sweep (destroy placeholders whose description has a Sim) is
  not built; a crash cannot save one. A save through a path that skips the save hook would.
- A placeholder misses its Sim-owned alarms and buffs (docs/349 §1.5 risk 2) and its inventory is re-seeded at the
  rebuild (vanilla NPC age-up does the same); FS-18 owns career drift and inventory.

### 8.8 Decisions taken by FS-12 (2026-12-04; the owner may override each)

FS-12 builds prebuild, loading-screen batching and visits live in `FarSimVisit.cs` / `FarSimVisitCore.cs` under three
switches, all default off: `farsimprebuild`, `farsimloadbatch`, `farsimvisitlive` (each on the live driver; prebuild and
visits also need `farsimring`). Counters 5450-5461 (docs/registry.md). ME-10 (EA's visit rate) does not exist yet: the two
visit caps are tunables with first values from docs, marked "needs ME-10". NOT RUN.

| # | Decision | Basis |
|---|---|---|
| Prebuild | On near-scan frames, parked Sims whose TTV (§2.6) is under `PrebuildLeadMs` 4000 (2 x `RingLeadMs`) are prebuilt in TTV order, ties by id, once per park episode, each taking one unit of the frame's `GoLiveOpsPerFrame` left after the restores. A prebuild is FS-5's `FarSimBuild` (stage 2a answers with the parked Sim, never a second body; stage 2b builds there) and the apply of the Sim's deferred outfit (`unseenoutfitdefer`'s own apply). Budgeted restores count a hit or a miss (5452 / 5453) | docs/324 §6.3, §6.6; lead [inferred] |
| Load window | The machine starts in `World.OnWorldLoadFinished` at world load and travel return. That runs under the loading screen: EA's own handler (`ToInWorldState`) only queues a task that waits for frame evaluation, detailed lots and scene readiness, then enters `InWorld` [verified, decompiled]. There the first boundary pass runs whole, and every eligible NPC farther than `R_far + LoadMarginM` (50) from every load viewer gets FS-10's dwell credit (it cannot have been seen since the load) and takes T1. The window closes at the first running live frame | docs/324 §6.4 |
| Park in the window | With `farsimloadbatch` on, the park point may park while the window is open (docs/345 §11 has no go-far on a loading screen; this switch overrides that row) and those parks take no `GoFarOpsPerFrame` budget. Whether EA runs Sim idle loops before the scene is ready is [inferred]: 5456 counts parks inside the window. Without them the batch moves go-far earlier by `FarDwellMin` and the parks run at 4 a frame in play | docs/324 §6.4 |
| Go-live at load | None in stage 2a: after a load every Sim is `Live` (docs/345 §9.1) and travel unparks everyone before EA's save (§8.3). The "promote everyone on the destination lot" half of docs/324 §6.4 is stage 2b work | docs/345 §9.1 |
| Venue visits | On near-scan frames a parked Sim whose `F(t)` is `FarVenue` on a lot inside the ring (§2.3 lead segments) is a candidate; only a community lot no household owns (else held back, 5458). Candidates go in draw order (`FarSimModel.Draw`, slot 8 `visitLive` after docs/911's slot 7, the tick's day, ties by id) while the lot had fewer than `VisitLotMax` and the town fewer than `VisitsPerHour` visit go-lives in the last sim hour. Each takes T15 reason `visit` (budgeted, TTV order) | docs/345 T11, docs/911 §3.1 |
| Visit push | After T18, on the Sim's own task only (never in the save or travel flush): EA's `VisitCommunityLot` at autonomous priority, so EA routes the Sim in from where it went live (`farsimplace` refuses a lot inside the ring). `InteractionQueue.Add` runs the definition's Test. This is the one push §4 line 3 allows | §4 line 3, docs/324 §3.9 |
| Household visits | A T16 hand-over (`farsimvisit`) gets EA's `VisitLot` to the active household's home at the visit hour (T16 tick + `PrebuildMin`), only where EA's own visit logic would send it: hours since `Lot.TimeOfLastVisit` at least `kMinTimeSinceLastVisitForActiveLot` (24) or `...ForNPCLot` (3), read from EA's tuning; no relationship below zero with a member; `VisitLot.Definition.Test` (`Lot.CommonVisitTest`, autonomous: visitor cooldowns, 24:00-05:00, someone home) | docs/347 §2.3-2.5 [verified gates] |
| Caps | `VisitLotMax` 4 (the lowest `DesiredNumSims` cap of EA's meta autonomy, docs/347 §2.3 step 3) and `VisitsPerHour` 10 (the 10-Sim visitor burst, docs/324 §6.1): **needs ME-10**. Keys: `FarSimShadow "set <key> <n>"` with `VisitLotMax`, `VisitsPerHour`, `PrebuildLeadMs`, `LoadMarginM` | - |
| Household | Never parked, so never prebuilt, armed or sent; every push re-checks `IsPlayerSim` (5461 must be 0); `HouseholdToo` is not read | docs/345 §10 |
| Repros | `farsim-fs12-prebuild`: force-arm 6, FS-11's camera lerp onto the parked Sims (prebuild, then restore), then save + reload with `farsimloadbatch`. `farsim-fs12-visit`: force-arm 6; "visit-arm" takes the lowest parked Sim as `FarVenue` on the community lot nearest the camera, 300 m or more from its parked spot (a test override of the model state only), camera there; EA queues the push; then `Camera.FollowSim`, never a selection. Queue `fs12-1204` | §8.4 |

Open for the owner:

- Model v2 (docs/911) is on `feature/farsim-calib-1204`, not in this branch. FS-12 reads the `FarVenue` blocks of whatever plan is
  built (v1 here: one try, 40 %, 60-180 min); v2 trips go live once that branch merges. Nothing in FS-12 reads the version.
- Slot 8 is new, but only orders go-lives (`F(t)`, the trace and the sidecar never read it), so the model version is not bumped
  (a bump would also collide with v2). docs/345 §8.3 says any new slot bumps it: keep, or bump with v2?
- Parks inside the load window override docs/345 §11. Keep, or arm only (no park before the first running frame)?
- The per-lot cap counts only FS-12's own visits; EA's desired-Sims test counts every Sim on the lot. ME-10 should give both.
- T16 household visits have no repro (they need a visit draw); the venue repro overrides the model state.

## 9. 4x and streamed worlds

- The near detector's cost follows the machine-owned places inside the scan box, not the town: a 4x world with
  the same density near the viewers costs the same.
- The far detector walks the resident list in slices; its cost per pass follows the resident count, spread over
  5 sim minutes. At 4x residents the slice budget is unchanged and a full pass takes longer, which only delays
  go-far. If a pass takes longer than `FarDwellMin`, the pass period is the limit and is logged
  (`farsimPassOverrun`).
- No radius, cell size or budget is tied to world size. The grid is a hash map keyed by cell, so a streamed world
  needs no bounds.
- A parked Sim's only standing cost is one sleep-map visit per `ScriptTick` (§3.2); 4x Sims is 4x of a number
  that is far below the noise.
- FS-12: the venue and prebuild walks cover the parked set once per near scan (shortcut in `FarSimVisit.cs`); venue places in
  the place grid would make them follow the nearby lots.

## FpIdle restore (rc1219d, 2026-12-19): static review and pre-mortem

Static review [verified, source at 52f2eff161 and 6d84d8ee06; IL checksum diff of the built package]: merge 401741db5 moved the
`FpIdle(me)` call (park point, §3.1) into the frozen `IdleHook_v034`; the live `LoopIdleHook.IdleHook` calls it again after
`QwIdleAfter`, `IdleHook_v034` is back to the v0.3.4 body and `IdleHook_v035` is the frozen released body. Only these three methods
differ in the IL; selftest `unloaddesim` pins both call sites with mutants. Queue `rc1219d2-fpidle-1219` job 1 (repro
`farsim-fs10-force`) fails unless a forced NPC parked, so a missing park point cannot pass.

Pre-mortem: (1) the repro picks no eligible NPC at run time, so the job is HOLLOW, not a fix proof: rerun with another save before
blaming the fix. (2) FpIdle now runs on every Sim idle; with farsim/farsimt3 off it must return at once (switch default off,
read-back by the repro's off arm). (3) Household and selected Sims stay refused by the park (forced go-far check, docs/1024).
(4) A later merge can again move the call into a frozen body: the selftest pin catches it.
