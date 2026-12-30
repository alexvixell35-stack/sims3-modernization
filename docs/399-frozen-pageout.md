# 399. Frozen page-out: freeze a lot from census to last destroy, keep the drop sliced (2026-12-09, design; S1 built 12-09, not run)

Rodney 12-09: before a re-cloud page-out, freeze the lot so nothing on it changes between the census and the last destroy, and
keep the page-out sliced (docs/370 §114, `RecloudCore.kSliceBudgetUs` = 10 ms) so it causes no hitch. This doc designs that.

Inputs: docs/370 §114 (sliced drop), §54.3 (re-cloud catch-up), §42.3 (D10 de-sim), §107 / §53.1 (save writer and loader);
docs/384 §2 and §6 (page-in freeze, save / quit / CAS rules); docs/346 §3 (FarHold Hook A); docs/clouded-mutations-objtime.md §4
(alarm carry). Code read on branch `merge/clouded-cost-1208p` (the live clouded build line; master does not have `RcSlicing` yet).
Decompiled scripts: Steam 1.67 copies under `game-copy/decompiled` (local only). Tags: [verified] = read in our code, the
decompiled scripts or the disassembly; [inferred] = not proven. Ledger: docs/51 §753. Nothing is built or run.

## 0. Verdict

- Feasible with almost no new hooks. The freeze reuses FarHold Hook A on `AlarmManager.Simulate` (lot alarms), the existing
  `Lot.UpdateReactions` hook (broadcasters), `HpClouded` (spawn gate, NPC route-around) and `VnQueue.InsertHook` /
  `VnInst.RunHook` (no new interactions). It adds one new state, `RcFrozen(id)`.
- The freeze has a big side gain. Today the steps before the drop (census, facts, pageset, seed, native write) run in one sim step
  of ~1.1-1.8 s on big lots (§114 point 2, "not sliced yet") [verified, doc + log]. They cannot be sliced today because the lot can
  change between slices. A frozen lot cannot change, so census, facts, the object reset and the pageset can be sliced at 10 ms.
  What stays in one step is the native seed + `OutWrite` cycle (~0.9 s). It needs a native write in parts (§6.3).
- EA's per-object reset is usable, but it is not neutral (§3): it **resets every Sim** that uses or references the object, and
  for some kinds it changes saved state (CowPlant comes back alive). So reset only objects that hold a transient state, and never
  one with a household, selected or unknown-scope user.
- Clean lots skip capture, seed and page: their row points at the world file (§8). A clean base taken from the player's last save
  is **not** feasible as a lot-alone read: the native lot layer is per lot, but the script state lives in the save-wide script
  stream (§8.3).

## 1. Today's page-out, and where it is not frozen

`RcOut(id, sliced)` (`CloudedRecloud.cs:1051-1179` on `merge/clouded-cost-1208p`) [verified]:

1. Gates: switch, native live, no save, live mode, not clouded already, not in the preload ring.
2. `RcCensus` + `RcPose` + `RcRefs`. Then `RcFacts` -> `RecloudDecide` -> `HeldGate(CldHeld)`.
3. De-sim: `ClearArea(lot, "recloud")` (`UnloadDesim.cs:72`). Then "desim in flight (retry)" while a Sim instance is still on
   the lot. Then `RcRouteClear` (household routers refuse; NPC routes are cancelled or faded within the 2 s ceiling), then
   `RcObjectsRefusal` (`:594`): it refuses on `g.InUse`, on an object held by a Sim, or on one in a Sim's inventory.
4. `SgClear`, and the census again when spawns were cleared. Then `RcPageSet`, `RhRecloudGate`, `CiOutGate`.
5. Native: `OutBegin` -> `RcSeed` -> `OutWrite`, all in the same call.
6. `RcDetach`, `AcCapture` (`CloudedAlarmCarry.cs:177`), `MrpMark`, `FlCapture`. Then the drop: in one call, or `sRcSlice` and
   `RcSliceTick` slices from `RcStep`.

Gaps [verified unless marked]:

- G1. From step 2 to step 5 there are no slices: one long sim step. The lot cannot change, but the step is the hitch.
- G2. During the sliced drop (step 6) nothing holds the lot.
  - Its `AlarmManager` keeps running: `Lot.Simulate` (`Lot.cs:8309`) calls `mAlarmManager.Simulate()` on every pass, outside
    `ShouldSimulate`.
  - `UpdateReactions` (`Lot.cs:8424`) keeps running its broadcasters.
  - Threaded objects and object tasks keep ticking.
  - An NPC interaction on the lot today flushes the drop (`RcSliceFlushLot` in `VnQueue` / `VnInst`). It is not refused.
  - A game destroy of a lot object between slices is absorbed as "outside dead" (`RcSliceAbsorb`). It is not a FAIL.
- G3. `RcObjectsRefusal` refuses any in-use object. An off-lot NPC at a lot's fishing spot or telescope keeps the lot loaded
  until it stops by itself.
- G4. `AcCapture` runs after `OutWrite`, at the drop's start. The time left of each alarm is read from "now", so a slow pre-write
  step shifts nothing yet. Once the pre-write steps are sliced, alarms must be held from the census on, or their time left drifts
  (§4).

## 2. States

`Live -> Freezing(F: steps sliced) -> Writing(W: native cycle, one step) -> Dropping(D: §114 slices) -> Out`.
Cancel is possible in F (fully reversible, §7) and in W through `OutAbort`. After `OutWrite` (D) the op only ends one way: the
rest is flushed and the lot pages in again when needed (today's §114 rule).

One lot at a time, as today: `sRcSlice` / `sRcJob` are single.

### 2.1 What freezes (F and W and D)

| Tick source | Freeze | Reuse |
|---|---|---|
| Lot alarms (`Lot.Simulate` -> `AlarmManager.Simulate`, `AlarmManager.cs:543`) | Hook A skips the frozen lot's manager | `FhAlarmHook.SimHook` (`FarHold.cs:55-65`, patch at `:41`) [verified]. New owner tag `OwnerRC = 4` in `FarHoldCore`; `RcFrozen(id)` is read before the farhold switch gate, so it works with `farhold` off |
| Lot broadcasters (`Lot.UpdateReactions`) | skip for the frozen lot | the existing patch `FoLotHook.ReactHook` (`FarObj.cs:108`) or `WpLotHook` (`WakePark.cs:79`) [verified]: add `RcFrozen` to the one that wins the patch, never a third patch on the same method (open check O6) |
| Global alarms anchored on lot objects | removed with time left, restored on cancel | `AcScan(AlarmManager.Global, ...)` set of `kCloudedAlarmCarryAll`; urn pattern `HadAlarm` (`CloudedBornUrn.cs:158-159`) [verified] |
| New interactions on lot objects | NPC: insert refused (counter). Household, selected, unknown scope: vanilla insert, and the freeze is cancelled (F) or flushed (D) | `VnQueue.InsertHook`, `VnInst.RunHook` (`CloudedVenues.cs:212-226`), the same check docs/384 §2.3 adds for `CbLoading` |
| Spawns into the lot | spawn gate | `HpClouded` (`CloudedHousehold.cs:269`) gets `\|\| RcFrozen(id)` |
| NPC routes into the lot | route-around | `HpClouded` (NPC only; §6.4) |
| Threaded objects (`MarineLifeBase`, `MinorPet`, `BirdCage`: `ScriptExecuteType.Threaded`) and object tasks (`Simulator.AddObject` in 43 object files) | not held. The reset step (§3) restarts their state; the end check (§5) catches any change | [verified counts, scan of decompiled scripts] |
| Seasons, services, situations, story progression creating or moving objects on the lot | spawn gate + clouded-create detector `CdVector`; anything left shows in the end check | [inferred: the scan of world systems is not complete, O3] |
| Native effects, animation | visual only, no census change | [inferred] |

The lot is not hidden in F (docs/384 §2.2 hides half-created objects; here every object is whole, and a cancelled freeze must look
untouched). The imposter goes on at `OutBegin`, as today.

## 3. Object reset (F, after de-sim, before the census)

### 3.1 Which API [verified, decompiled Steam 1.67]

- `GameObject.SetObjectToReset()` (`GameObject.cs:3962`) -> `DoRootReset` (`:3972`). For a non-Sim object `IsSimulating` is
  false (`:2477`). The object goes into `ResetInformation`'s pending set and `DoReset` runs **synchronously** in the same call.
- `DoReset` (`:3991-4050`):
  1. Each component's `OnReset`.
  2. `mLotCurrent.AlarmManager.OnReset(this)` (`AlarmManager.cs:627`): clears the object's timers marked `DeletedOnReset`.
  3. `ResetParentingHierarchy(breakConnections: false)`: the slotted children and the parent are reset too.
  4. Every Sim in `mActorsUsingMe` is reset. Every Sim in `mReferenceList` gets `PurgeInteractions(this)` and is then reset.
     Every Sim in `mRoutingReferenceList` is reset.
  5. `SimLine.DoReset`, `StopAllAnimation`, `RemoveOneShotFunctionOnReset`, then the parent's `OnChildReset`.
- A Sim's reset is deferred: `ResetInformation.AddObjectToReset` (`:1658`) calls `Sim.SetObjectToReset(info)`
  (`Sim.cs:54620`) -> `ScriptProxy.SetObjectToReset` (`ScriptProxy.cs:286`) -> native `ScriptProxy_SetResetState(kResetRequested)`.
  It runs at the Sim's next tick.
- `ScriptProxy.SetObjectToReset` on an object (the native reset request) is the other path. It is deferred, and what native does
  with a threaded object's task is not read (O2). Use the managed `GameObject.SetObjectToReset()`: it is synchronous, so it fits
  one slice.

### 3.2 Off-lot users

**Yes, the reset kicks them: it resets the Sim** (step 4), wherever the Sim stands [verified]. So the reset is never the first
tool for users:

1. Before the reset, list the users of each lot object: `mActorsUsingMe`, `mReferenceList`, `mRoutingReferenceList`, plus a
   parent or child that has users. Use `UdPlayer` / `Fixes.HouseholdExempt` for the scope.
2. Any household, selected or unknown-scope Sim in that list: the lot waits (refusal `frozen: household user`, retry next pass).
   No reset and no cancel.
3. An NPC user off the lot: `InteractionQueue.CancelAllInteractions` (the `RcRouteClear` pattern), then wait. An unseen NPC gets at
   most 1 s. A seen NPC gets the 2 s ceiling, then `UdFade`.
4. If an NPC is still in a list after that, the reset resets it (EA's own failsafe). This is allowed only for an unseen NPC. For a
   seen NPC the pass refuses and tries again.

### 3.3 Which objects to reset

Reset only **transient** objects, never all of them. A transient object is one of these: `InUse`, a non-empty user or reference
list, a `SimLine`, a held reservation (parking space, slot), or a running object task. Reasons [verified, scan of 307
`DoReset` / `OnReset` overrides in the decompiled scripts]:

- 43 overrides destroy objects. Mostly contained props: `Stove.cs:795` destroys its contained objects, and so do the grill,
  microwave, glass, DJ table and others. `TrashPile.cs:1173` destroys itself when it is a potty bag.
- 0 overrides create objects (by regex: no `CreateObject` in a reset body).
- 5 re-arm alarms. `CowPlant.cs:674` re-arms its hunger alarms and sets `mAlive = true`, `mHasEaten = false`: a reset brings a
  dead cow plant back. That is a saved-state change, so resetting every object would break "dirty = exact".

Order: **reset first, then the census.** An object a reset destroys is then not in the census, so "destroyed set == census set"
still holds (§5). The reset may destroy one object per slice. Its children are reset by the hierarchy walk (step 3), not
destroyed. Exclusion list (`kRcResetNever`): `CowPlant`, `BabyDragon`, `MarineLifeBase`, `MinorPet` and every class whose reset
writes saved fields. The list is built offline from the override scan (tool step, §9). An excluded transient object refuses the
pass, as `RcObjectsRefusal`'s "in use" does today.

After the reset, the post-reset check asks for: no `InUse`, empty user lists, no new object on the lot (the `CdVector` count), and
the object count lower or equal. Any failure means a refusal that names the object.

## 4. Alarm hold (from the census until the last slice)

- Lot manager: Hook A skips the whole manager while `RcFrozen` (§2.1). Nothing is removed, so a cancel needs no re-add: the
  timers stay in `mTimers` with their absolute due time. The freeze also stops the clock for them, so a cancel shifts each
  timer of the manager by the frozen time `dt` (`UpdateAlarmTime`, the `CxCatchUp` reflection set). The lot then resumes with the
  same time left it had at the freeze [inferred: shift = exact time-left restore; O4 checks `AddAlarmDay` timers keep their
  hour-of-day phase, docs/370 §54.2].
- Global timers of lot objects: removed at the freeze with time left (the `HadAlarm` pattern), re-added on cancel with that time
  left, and handed to `AcCapture` on the way out.
- `AcCapture` gets a reference clock `tFreeze`: time left = due - `tFreeze`, not due - now. Without it, a long sliced freeze
  would shorten every carried alarm by the freeze time (G4). `RcLot.OutT` becomes `tFreeze` too, so `CxRecloud` replays from the
  freeze moment.
- The reset (§3) runs before the hold. `DeletedOnReset` timers are gone first, and timers a reset re-arms are held with the rest.

## 5. Census, sliced steps, end check

F steps, each one a `RecloudCore.SliceMore` loop of 10 ms run from `RcStep`. Each slice first re-checks the cancel conditions
(§7):

1. `freeze`: `RcFrozen` on, Hook A owner, Global timers out, `tFreeze`.
2. `desim`: `ClearArea` / "desim in flight" as today, spread over passes.
3. `users`: §3.2 cancels and waits.
4. `reset`: §3.3, transient objects only, per object.
5. `census`: `RcCensus` / `RcPose` / `RcRefs` walk the vector in slices. Safe because nothing on the lot can change.
6. `facts`: `RcFacts` -> `RecloudDecide` -> `HeldGate`, `RcObjectsRefusal`, `SgClear`, `RcPageSet`, `RhRecloudGate`,
   `CiOutGate`. Only `RcPageSet` is per object and needs slicing.
7. W (one step, unchanged): `OutBegin`, `RcSeed`, `OutWrite`, `RcHullsOut`, detach, `AcCapture(tFreeze)`, `MrpMark`,
   `FlCapture`.
8. D: today's `RcSliceTick` slices (budget, over-budget line, save flush and quit flush unchanged).

**End check (new, in `RcSliceEnd`):** census id set C (taken at step 5) against the drop's set
X = destroyed + gone-with-parent + native-dropped.

- `C == X`: `recloud: frozen-check lot=0x.. census=N dropped=N ok`.
- Otherwise `recloud: FAIL frozen-check lot=0x.. missing=[ids] extra=[ids]`, logged as its own line under the 480-character
  cap: ids are split over continuation lines `frozen-check+` so they are not cut, unlike the §114 point 1 line.
- A destroy-ring record of kind "Game" for a census id while `RcFrozen` is set is a FAIL too (`game-destroyed=[ids]`). Today such
  a record is absorbed.

## 6. NPCs, household, routes

### 6.1 NPCs on the lot

The far-Sim stub de-instantiates them before the page-out. This is today's D10 path (`ClearArea`; `rf.DesimClear`) [verified
`CloudedRecloud.cs:1083-1088`]. The NPC homes rule from the 12-07 memory: far-Sim de-instantiates first, then the page-out runs.

### 6.2 NPCs off the lot using lot objects

§3.2: cancel, wait, then reset only as the unseen fallback. This replaces G3's refusal for NPC users.

### 6.3 Native write in parts (W)

W is the last long step (~0.6 s seed + ~0.33 s `OutWrite`, §114 point 2) [verified, log numbers]. Splitting it needs the native
cycle to stay open across sim steps:

- A save while it is open: `OutAbort` + `CiReattach` + cancel (the RC1b contract) [verified, `CloudedRecloud.cs:1130-1139`].
- Quit: the same.

This is design only here and needs its own native RE: whether the native page writer can resume per object (O5).

### 6.4 Household

- Household, selected or unknown-scope Sim **on** the lot, **using** a lot object, or **routing** to it: in F, the freeze is
  cancelled (§7) and the lot stays live. No reset, no cancel of that Sim's interactions. In D, today's flush runs, and the page-in
  comes from the household's arrival (docs/384 §5).
- Household route-around: a lot in F is not clouded. `HpClouded` answers yes for the spawn gate and NPC rules. The household
  route rule must not treat an F lot as clouded. Open check O1: which readers of `HpClouded` serve household routing. Today
  §114 keys household route-around on the native row (`CbIndex >= 0`) [inferred, §114 point 2]. Recommended: add
  `HpCloudedNpc` for the F state and leave `HpClouded` unchanged for household readers.

## 7. Cancel path

| Event | In F (freezing) | In W | In D (dropping) |
|---|---|---|---|
| Household / selected / unknown-scope Sim arrives, routes to the lot, queues or runs on a lot object | cancel: shift the lot timers by dt, re-add the Global ones, Hook A owner off, `RcFrozen` off, then the vanilla insert | finish W in the same step (one step), then as D | flush (§114) -> page-in path (docs/384 §5 edge wait) |
| NPC interaction on a lot object | insert refused (counter); autonomy picks again | same | same (today: flush; new: refused) |
| Save | cancel before the save (alarms back with their time left, nothing of ours in the save); the freeze restarts after the save from step 1 | cannot happen (one step) | save flush (§114, unchanged) |
| Quit, travel, Edit Town | drop the freeze (the world ends, no shift needed) | as today | quit flush (§114) |
| CAS, Buy/Build on another lot | no slicing, the freeze stays (consistent) | - | no slicing |
| Buy/Build **on the frozen lot** | cancel, and the lot becomes dirty (§8) | - | flush, then page-in for the mode (docs/384 §6) |
| Player pause | no slicing; the freeze stays (the clock stops, dt does not grow) | - | no slicing |
| Freeze longer than the cap (`kRcFreezeMaxS`, recommended 30 s of sim-thread time) | cancel with `frozen: timeout step=<n>` | - | - |
| Exception in any F step | cancel; the lot is untouched except the transient objects already reset (EA's own reset: a valid world) | `OutAbort` (RC1b) | `sRcDamaged` (today) |

## 8. Dirty mark and clean path

### 8.1 Dirty mark (memory only, never saved)

A lot becomes dirty when any of these happens:

- A household or selected Sim enters it: the `Sim.InternalOnSetLotCurrent` hook (H8) exists [verified, `VnTeleCheck` uses it].
- A household or selected Sim runs an interaction on a lot object: `VnInst.RunHook` already reads actor and target lot.
- A Build/Buy session: **the active lot only** (EA lets the player build only on the active lot) [decided 12-10, S6]. An Edit Town change marks **every lot the player actually changes** (placed, moved or rotated, bulldozed, lot type changed), not nearby lots and not by Edit Town being open (S6, sec. 16).
- An object owned by the household is placed there.

Unknown means dirty. After a world load every lot starts dirty except lots that are born or re-clouded this session: their state
since then is ours to know. That rule is conservative and keeps the "no mod data in saves" rule.

**Clean = not dirty-marked AND `RecloudCore.Unchanged(before, born, kept)`** (the census equals the born baseline, nothing kept).
Both are needed: the census cannot see in-object state a household changed, and the mark cannot see NPC moves (the §75.10 moved
case).

### 8.2 Clean path

- No reset beyond §3.3, no alarm capture, no seed or page.
- `OutWrite(count, census, same = 1)` with the world file as the source.
- The page-in is the born page-in (world-file layer, born catch-up from the born clock).
- This also avoids the W step's cost.

Native ignores `same = 1` when the lot has no `.world` source [verified, comment `CloudedRecloud.cs:1150`]. Such lots take the
dirty path.

### 8.3 Clean base = the player's last save: verdict NO (for now)

- Native half, per lot: **yes** [verified, docs/370 §53.1 W2, §51.1 S2]. The save holds one resource per lot: type `0x4D1A5589`,
  instance = lot id, written by `0xC6F520` from `lot+0x14..+0x18` and read by `0xC70320` -> `ObjectService_CreateFromStream
  0x939B60`.
- Script half: **not lot-alone** [verified, §53.1 W4]. Each object's script component holds a save-wide script index into the
  save's OBJS stream (`0x06B981ED`, reader `0x950280` -> `0x94FCE0`). Index < 0 makes fresh logic (`OnStartup`) and loses saved
  state.
- Ids: reading the old chunk into the live world hits live-id records. `0x939B60` returns before reading the record, and the
  stream goes out of step (§51.1 N4) [verified].
- State: the save's lot state is from the save time, older than the live world. Its Sims, households and cross-references may have
  changed.
- Reopen only together with Atlas off-process far state (memory: ts3wrap store = Atlas work).

## 9. Tests

- Selftest `tools/selftest/frozenpageout` (new): the `RecloudCore` pure parts.
  - `FreezeStep` order and cancel table.
  - `EndCheck(C, X, gameDestroyed)` -> ok / FAIL lists, plus the continuation-line splitter under 480 characters.
  - `ResetPick` (transient + exclusion list).
  - `TimerShift(due, tFreeze, now)` and `CleanLot(mark, unchanged)`.
  - Mutants (at least 6): end check ignores extra ids, cancel skips the shift, reset picks a household-used object, clean without
    `Unchanged`, freeze survives a save, `AcCapture` uses now instead of `tFreeze`.
  - Wiring greps: Hook A reads `RcFrozen` before the farhold switch; `HpClouded` / `HpCloudedNpc`; `VnQueue` refuses NPCs on F;
    `RcSliceEnd` calls the end check.
- Offline tool: `tools/clouded-reset-scan.ts` lists the `DoReset` / `OnReset` overrides that write saved fields and emits
  `kRcResetNever` (regexes covered by `regexCases`).
- Repros (harness local steps):
  - `clouded-frozen-pageout-sv`: SV Central Park, as `clouded-recloud-sliced-ol`, plus an off-lot NPC fishing at the lot's edge.
    The NPC is cancelled and the reset is not needed.
  - `clouded-frozen-hharrive`: household routed to the lot mid-F. Expect a cancel, timers shifted, `RcFrozen` off, vanilla insert.
  - `clouded-frozen-save`: save during F. Expect a cancel before the save, a restart after it, and the save holding no held state.
  - `clouded-frozen-clean`: an untouched born lot re-clouded. Expect `path=clean` and no seed.
- Queue `clouded-frozen-pageout-1210` (not armed). Required lines (regexes, each with `regexCases`):
  - `^recloud: frozen-check lot=0x[0-9A-F]{16} census=(\d+) dropped=\1 ok$`
  - `^recloud: frozen (cancel|done) lot=0x[0-9A-F]{16} step=\w+ ms=\d+(\.\d)? max-slice-ms=\d+(\.\d)?$` with `max-slice-ms` under 16
  - forbid `FAIL frozen-check`
  - `^recloud: frozen path=(clean|dirty) lot=0x[0-9A-F]{16}$`
  - the household arm: `frozen cancel ... why=household` and zero `frozen: reset sim=` lines with scope household
- Counters: block of 12, **to reserve** (ts3-agent-merge reserve flow at build time): freezes started, cancelled (household /
  save / timeout / error), done, F slices, max F slice ms, NPC users cancelled, NPC resets (fallback), objects reset, resets
  refused (excluded / household), end-check FAIL, clean paths, Global timers held.

## 10. Effort (agent wall-clock), risks, open decisions

| Stage | Work | Effort |
|---|---|---|
| S1 | `RcFrozen` state, Hook A owner, reactions skip, `HpClouded(Npc)`, Vn refusals, cancel table + shift | ~3-4 h (1 Opus build agent) |
| S2 | Sliced F steps (desim / users / census / facts / pageset), `tFreeze` into `AcCapture` / `OutT` | ~3-5 h |
| S3 | Reset step + offline override scan + exclusion list | ~2-3 h |
| S4 | End check + continuation lines | ~1 h |
| S5 | Dirty mark + clean path | ~2-3 h |
| S6 | Selftest + mutants + repros + queue (done 12-10, sec. 16) | ~2 h (Sonnet) |
| S7 | Native write in parts (W): RE done 12-10 (sec. 18): no open-write split; F1 = sliced cycle-free seed prep | F1: RUN FIRST timing (~1 game run) + ~2-3 h build |
| Game runs | smoke + 4 repros, one chain | ~1 h of chain time, 1 queue |

Risks:

- The reset resets a seen NPC visibly. Mitigation: unseen only, seen NPCs refuse.
- A reset's destroy cascades into a kept object. Mitigation: the census runs after the reset; the kept set is re-read.
- Hook A frozen-skip of a lot whose household arrives in the same tick. Mitigation: the exemption is re-read on every Hook A call
  (`FarLotExempt`, as FarHold does).
- Timer shift for day-phase alarms (O4).
- Two existing `UpdateReactions` patches (FarObj, WakePark): only one can own the method body (O6).
- EA 1.69: every hook is managed (same assemblies) [inferred: the 1.69 script DLLs are not diffed here]. The native W split has
  no 1.69 mapping (`0xC6F520` / `0x939B60` are Steam 1.67 addresses). Gap until mapped.

Decided 12-09 22:40 PHT (Rodney approved the build; every recommended option taken, recommended option first below):

1. Reset scope: **transient objects only** (recommended) / every object / none (keep refusing in-use).
2. Seen NPC still using a lot object after 2 s: **refuse and retry** (recommended) / reset / fade.
3. Save in F: **cancel and restart after the save** (recommended) / finish the freeze behind the save modal (needs W to finish,
   up to ~1 s in the modal).
4. Freeze cap: **30 s** (recommended) / 10 s / none.
5. Dirty after a world load: **every lot dirty except born or re-clouded this session** (recommended) / derive from census only.
6. Clean base from the last save: **park** (recommended, §8.3) / RE the OBJS group load.
7. W split (native write in parts): **separate lane after S1-S6 measure** (recommended) / now.

All seven: DECIDED, the recommended option. Decision 5 (dirty after a world load) and 6 (clean base from the last save: parked) belong to S5.

OPEN (stopped 12-09 on token budget, no further RE; O1 / O3 / O4 / O6 answered 12-10 in sec. 10.1, fixes listed there): O1-O6 below, S7 native RE, EA 1.69 mapping. S1 touches O6 only by leaving `UpdateReactions` alone.

Open checks: O1 household readers of `HpClouded`; O2 native reset of a threaded object's task; O3 world systems that create
objects on a lot (seasons puddles / leaf piles / snow, services); O4 the `AddAlarmDay` phase under the shift; O5 native page
writer resumable (answered sec. 18: no split of the open write; fallback F1); O6 which `UpdateReactions` patch owns the body.

### 10.1 Open-check results O1 / O3 / O4 / O6 (2026-12-10, lane B3, static only, ledger §783)

Code read at dev `merge/clouded-cost-1208v` @ca568ed64 (S1-S6 folded); decompiled Steam 1.67 scripts; NRaas source (read and cited, not copied).
Nothing built or run. Line numbers are on that commit.

**O1 household readers of `HpClouded`: the reader itself is clean; three household-visible paths around it are not.**

- [verified] `HpClouded` (`CloudedHousehold.cs:269`) has no frozen term. The F term is only in `HpCloudedNpc` (`CloudedFrozenPageOut.cs:141-147`),
  whose only callers are the three spawn-gate sites (`CloudedSpawnGate.cs:246`, `:267`, `:317`). The other `HpClouded` readers are NPC-only
  (`CloudedHousehold.cs:242` NPC car drop, gated `!player`; `:260` NPC-generated cars) or harness lines (`:309`, `:356`, `:370`,
  `CloudedSpawnGateCheck.cs`). So a lot in F is not routed around and not "clouded" for any household reader. I-753-2 holds.
- O1-a [verified, order in `RcOutIter`] the freeze runs before the decide. `FpoBegin` checks only `FarLotExempt` (`FarHold.cs:90-104`: the home
  lot, the active lot, a household / selected / unknown-scope Sim standing on the lot). Then F step 3 holds the Global timers (`CloudedRecloud.cs:1122`)
  and step 6 runs the reset (`:1127`): NPC users' interactions are cancelled and transient objects get `SetObjectToReset`. Only after that do
  `RcFacts` / `RecloudDecide` / `HeldGate` run (`:1142-1145`). These are the steps that refuse a household property (`HouseholdProperty`,
  `CloudedCensus.cs:381`), a lot with household-owned objects (§167 `HeldGate`) and a lot near a household Sim (`HouseholdNear`). A lot the decide
  refuses has then already had its objects reset, its NPC users kicked, its lot alarms skipped and its object timers moved (O4). Also, while F runs
  before the decide, a household Sim near the lot but not on it misses the lot's broadcasters (O6 skip). `RcPick` filters with `RecloudDecide`
  (`CloudedRecloud.cs:2394`); the id callers do not all do so (`CloudedSecondMark.cs:178` checks property, `UnloadDesim.cs:295`,
  `CloudedTeleportGate.cs:269`, harness lists). Risk: medium (a household-owned business or venue, rare). **Fix:** in `RcOutIter`, when `stepped`,
  right after the step-2 census, run `RcFacts(lot, vector)` + `RecloudDecide` + `HeldGate`. Refuse there, before `FpoGlobalHold` and `FpoResetIter`
  (the refusal unfreezes as any F refusal does; dt is about one step). Keep the later decide, because facts can change while F waits.
- O1-b [verified, `CloudedFrozenPageOut.cs:275-282`] `FpoGate` refuses an NPC's queue insert or run on a frozen lot on `IsPlayerSim(actor)` alone.
  It does not check whether the interaction belongs to a household Sim's plan: a date, a meet-up or party invite, a group the household Sim leads,
  or a linked social. Example: a guest NPC whose visit targets the F / D lot drops the visit, so the household sees "the guest never came".
  Before S1 this flushed the drop and the visit went on. [inferred: which EA situations push a lot-target interaction for a household plan]
  Risk: medium. **Fix:** add a shared predicate `HhLinkedNpc(Sim npc, InteractionInstance ii)`, true when:
  - `ii.LinkedInteractionInstance`'s actor is household scope, or
  - the NPC is in a situation (`Sim.Autonomy.SituationComponent.Situations`) or group (`GroupingSituation`) with a household-scope Sim, or
  - the NPC is a follower of a household Sim.

  When it is true, `FpoGate` takes the household path (vanilla insert, F cancel or D flush), not the refusal. List the site in householdexempt `sites.json`.
- O1-c [verified, `CloudedSpawnGate.cs:246/267/317`, `HpCloudedNpc`] spawns into an F lot are skipped or destroyed. If F is then cancelled, the lot
  stays live and never pages in, so the page-in spawner catch-up (`kCloudedSpawnerCatchUp`) never replays them. Those spawns are lost on a lot the
  household may still visit. Low risk: a non-household lot, and the same rule as clouding. **Fix:** `FpoCancel` replays or forgets the lot's
  `sSgBlocked` entries recorded since `sFpoTicks` (the catch-up path, `sCdOwn` set), or the next EA spawner alarm spawns.

**O3 world systems that change a lot while it is frozen**

- [verified] Creates in F: the census guard after the last F yield (`CloudedRecloud.cs:1179`, `SameIds`) refuses the op with "census moved", the job
  retries and the lot unfreezes. This covers every create before the write, from any creator:
  - EA meteor showers: `MeteorShower` Global alarm, `LotManager.SelectRandomLot`. The loaded-only draw in `CloudedSpawnerSweep.cs:153` counts an F lot
    as loaded (`CbIndex < 0`).
  - Fires: `FireManager.AddFire` from object interactions and `Terrain.cs:2401`.
  - EA story progression.
  - NRaas: Overwatch cleanups (`CleanupJigs`, `CleanupVehicles`, `CleanupPlumbbobs`, ... destroy), StoryProgression `CleanupLotScenario` (destroys prey,
    magical-cleanup objects and `SeasonalLotMarker` on a lot), Traffic (food and ice-cream trucks: street, the world lot).
- [verified] Puddles are tile state, not objects: `PuddleManager.AddPuddle` returns a `LotLocation`, and its timers are lot alarms with no owner
  (`PuddleManager.cs:154`, `:491`). Their creators are object interactions, which are refused for NPCs or are household-scope. Leaf piles are made
  only by the rake interaction (`LeafPile.cs:169`), and leaves on the ground are `World.SetLeaves` tile state. So the S3 seasons note holds for
  puddles and leaves. Rain puddles and snow cover are native [inferred, not read].
- O3-a [verified, `CloudedBorn.cs:1839-1845`] **gap: lot changes that are not object changes.** `CbFirst` is the pre-hook for every "reader that
  needs the lot whole". It only pages in a clouded row (`CbIndex >= 0`; a D lot is flushed through `CbPageIn` -> `RcSliceFlush`) and does nothing
  for a lot in F. Its callers:
  - `Lot.MoveIn` (`:2489`): EA `StoryProgression.MoveInHousehold` / `CreateAndMoveIn` / `MoveToLarger|SmallerHouse`, NRaas StoryProgression
    `ManagerHousehold` / `SimFromBin`, and the player's own move;
  - `MoveOut` (`:2497`), real estate (`:2531`), NPC move-in pick (`:2524`), food truck, venue (`CloudedVenues.cs:51/77`);
  - lot type change (`CloudedSeasonMutations.cs:103`), desim (`UnloadDesim.cs:429`).

  These can change `lot.Household`, the lot type or the owner while the census stays the same. If that happens after the step-4 facts, the guard
  passes and the drop runs on stale facts. In the worst case the household's new home is written out. `FpoDropGate` would then flush (household),
  so the home pages in again: a round trip, not a loss [inferred]. Risk: medium. **Fix (one line):** at the top of `CbFirst`,
  `if (FpoInF(lot.LotId)) FpoFCancel(lot.LotId, "first " + why);`. A cancel asked during a step waits for that step (S2), and a D lot keeps
  today's flush.
- O3-b [inferred, from `CloudedCreate.cs:13-28` and the S4 end check] changes in D (after `OutWrite`):
  - A create: the detector (`kCloudedCreateDetect`, default true, `Instantiator.cs:613`) sees a born row, pages the lot in (flush), and the end check
    reports `extra`.
  - A destroy by another system (an NRaas cleanup) of a census id: `game-destroyed` FAIL. The written row still holds the object, so the next
    page-in brings it back (the cleanup is undone). Risk: low for data, but it fails a correctness run. **Fix:** a kill-after-page-in list for
    census ids the game destroyed in D (ring flag 0, not a Dispose cascade). The page-in destroys them again and logs it. That turns
    `game-destroyed` into a counted, exact path. Design only.
- [verified, `VenueFlowUtility.cs:17/115-119`, `Bartending.cs:906/924-944`] venue open / close / staggered exit / bartender / happy-hour alarms are
  Global and owned by `IAlarmOwner` helpers, not GameObjects. `FpoGlobalHold` keeps only GameObject owners, so these can fire during F or D.
  `OnSendBartender` and `OnOpen` push NPCs to the lot, and `FpoGate` refuses them (the census is not touched) [inferred: no create in `OnOpen`].
  Low risk.

**O4 the `AddAlarmDay` phase under the shift: [verified] the shift moves the phase for good; I-753-1 is refuted.**

- `AddAlarmDay(All)` is `AddAlarmRepeating(hoursToNext, 1 day)`, and a day mask gives one weekly repeating timer per day (`AlarmManager.cs:397-447`).
- `Simulate` re-arms a repeating timer from its own due time: `due + k * RepeatLength`, the first value past now (`:577`).
- `UpdateAlarmTime` adds the delta to the due time of every timer under the handle (`:512-526`).

So `FpoRelease`'s shift by dt (`CloudedFrozenPageOut.cs:197-214`) and the Global cancel or drop-end shift (`FpoGlobalEnd`, `:408-418`, net
+dt) move every daily or weekly timer from hour H to H + dt on every later day. Persisted lot alarms carry that into the save, and each re-clouding
of the same lot adds another dt. Day-phase users on lot managers: `GameObject.AddAlarmDay` goes to the lot manager when the object is on a lot
(`GameObject.cs:7533-7537`). There are about 30 classes, among them Stadium (11 sites), Theatre (6), School / Shopping rabbit holes,
`SeasonalLotMarker` (festivals), BowlingLane, EquestrianCenter, StereoCommunity and FishingSpot. Show and game start times can be seen by a household
that attends. With O1-a, a refused lot (a rabbit-hole lot the decide holds) is still shifted on the cancel. Risk: medium (dt per freeze, cumulative;
dt in sim time is not measured). **Fix:**
- In `FpoRelease` and `FpoGlobalShift`, skip the dt part for a handle whose timers are `Repeating` with a period of a whole number of sim days
  (`ConvertToTicks(RepeatLength, UnitOfTime) % ticksPerDay == 0`; the reflection is already in `FarObj.cs:91-92`, `sFpLen` / `sFpRepeating` /
  `sFpUnit`). Global held timers of that kind get only the +hold / -hold (net 0).
- A due time missed in F then fires at the next `Simulate`, at most dt late, and EA's re-arm loop puts it back on H.
- `AddAlarmDayNonRepeating` cannot be told apart from `AddAlarm`, so it stays shifted: one firing dt late, no drift.
- Minor [verified, `:204-212`]: the release shifts every live handle by the full dt, including timers added during F (S3 reset re-arms), which then
  fire late by (time added - freeze time). Fix: snapshot the handle set at `FpoBegin` (and after the reset step, with its tick); shift a new
  handle by now - its own start.
- Log dt in sim minutes in the `frozen done|cancel` line, so the first run measures it.

**O6 the owner of `Lot.UpdateReactions`: [verified] `FoLotHook` owns it, and the skip runs whenever FarObj's patch went in, whatever the switches.**

- `ApplyFarObj` is called from `ApplyEaFixes` at `Apply` time with no switch gate (`EaFixes.cs:125`, `FarObj.cs:87-110`). It patches `UpdateReactions`
  unless the `mReactions` / `mTimeSinceLastSimulate` / `mbNeedPrivacyUpdate` field check or `NotPatchable` fails. `kFarObj` / `kFarObjLight` only set
  `sFoHook` inside the hook body. S2's note "only when `kFarObj` + `kFarObjLight` patch it" is wrong.
- WakePark patches later in `ApplyTuned` (`Fixes.cs:603`, only with `kWakeHooks` / `kWakePark` / `kWakePoll`). `Patch` chains: the later hook's stub
  gets the earlier body (`Fixes.cs:3257-3262`). So the call goes `WpLotHook.ReactHook` -> `FoLotHook.ReactHook` (`FpoReactSkip` is the first line,
  `FarObj.cs:133`) -> EA. The skip is reached in both orders.
- No third patch exists (only these two `"UpdateReactions"` sites in `mods/ts3fixes/src`). WakePark then counts a skipped call at about 0 us
  (measurement only).
- Residual: if FarObj's field check fails, the frozen lot's reactions keep running (vanilla, the same as today, no exactness gap).
- EA 1.69: same assemblies [inferred, not diffed].

**Pre-mortem (frozen page-out shipped ON, then failed: the likely reasons, most likely first)**

1. A household-owned venue, business or rabbit-hole lot gets objects reset and NPC staff kicked before the decide refuses it (O1-a).
2. A household-planned NPC (guest, date, group follower) is refused at a frozen lot and never arrives (O1-b).
3. A move-in, real-estate buy or lot-type change lands in F. The drop runs on stale facts, and a fresh NPC or player home round-trips (O3-a).
4. Venue, stadium, theatre, festival and rabbit-hole day alarms drift by dt on every re-cloud and cancel, so show and opening times creep (O4).
5. An NRaas Overwatch or StoryProgression cleanup in D fails the end check, and the page-in brings the deleted object back (O3-b).
6. Timers re-armed by the reset step fire late by the F time before the reset (O4 minor).
7. Spawns blocked during a cancelled F are never replayed (O1-c).
8. Global venue or bar helper alarms (non-GameObject owners) fire into a frozen lot and push NPCs that `FpoGate` refuses (O3, low).
9. FarObj's field check fails on a modded install, the reactions of the frozen lot run, and the census holds (O6 residual, harmless).
10. dt is larger than assumed (30 s cap at speed 3, or Relativity-scaled clocks), which makes items 4 and 6 worse. Measure dt at the first run.
11. EA 1.69: the managed hooks are assumed to be the same, and the native S7 addresses are not mapped (sec. 10 risk).

Fixes needed before ON: O1-a, O1-b, O3-a, O4 (day-period exemption). Nice to have: O1-c, O3-b kill list, O4 minor, dt logging. Open: O2 native task
reset (S3: managed path verified, native not read).

**Status 2026-12-10: O1-a, O1-b, O1-c, O3-a, O4 (day period) and dt logging are built (sec. 10.2). Still open: O3-b kill list, O4 minor
(handle snapshot), O2 native side.**

### 10.2 Gap fixes built (2026-12-10, branch `bugfix/frozen-pageout-gaps-1210` off 1208v @9c37a9972, ledger §787, counters 6201-6205, NOT RUN)

All under the existing switch `kCloudedFrozenPageOut` (no new switch). Static and offline only; the game was not run.

- **O1-a, decide before the freeze acts.** `RcOutIter` (stepped F only) runs `RcPreDecide` right after the first census, before F step 3
  (`FpoGlobalHold`) and step 6 (`FpoResetIter`). It reads the household facts of `RcFacts`: world lot, household known, active, home,
  household property, houseboat (the unit op lifts it as the full decide does), household near, selected near, plus `CldHeld` (§167).
  The first fact that is not "no" refuses: "yes" names its reason and anything else is `unknown fact (unknown scope)`. A throw also
  refuses as unknown scope. The refusal line is `recloud refused lot=0x.. : <reason> (before the freeze acts)`; counters 6201 and the
  usual refused counter. The NPC facts (occupied, Sims on, refs, objects in use, open interactions, pending routes) are left to the full
  decide after the reset, because the reset and the desim clear them. The full decide and `HeldGate` still run later, since facts can
  change while F waits. Pure part: `FrozenPageOutCore.PreDecide`.
- **O1-b, household-linked NPC.** A new shared predicate `Fixes.HhLinkedNpc(Sim npc, InteractionInstance ii)` lives in `PlayerSims.cs`
  next to `HouseholdExempt`. It returns true when the interaction's `LinkedInteractionInstance` actor is household scope (`IsPlayerSim`),
  or when any situation in `npc.Autonomy.SituationComponent.Situations` holds a household-scope Sim other than the NPC. That covers
  visits, parties (host, other hosts, guests), dates and groups (leader, followers). The predicate reads every `Sim` field and every
  generic `Sim` collection of the situation type and its bases; the field lists are cached per type and a collection is read up to 64 entries.
  A throw counts as linked (unknown scope). `FpoGate` asks it only for a non-household actor on a frozen lot. When it is true, the actor
  takes the household path: no refusal, and `RcSliceFlushLot` cancels F or flushes D as for a household Sim. Counter 6202 and a
  `recloud: frozen linked lot=.. run|queue sim=..` line (first 16). It uses `IsPlayerSim`, not `HouseholdExempt`: a refusal is a cut, and
  HouseholdToo never lifts a cut. The site is listed in householdexempt `sites.json`. [verified, decompiled 1.67] `InteractionInstance.LinkedInteractionInstance`,
  `Autonomy.SituationComponent`, `SituationComponent.Situations`, `HostedSituation.Host/OtherHosts/Guests` and `GroupingSituation.mLeader` exist.
  [inferred] every EA plan situation keeps its household Sim in a Sim field or a generic Sim list (I-787-1).
- **O1-c, spawn replay on cancel.** `SgPreBlock` and `SgGate` (which now takes the spawner, so all 3 `SpkPlaceHook` exits pass it) call
  `FpoSpawnNote(lot, sp)`. That records the spawner only when the freeze alone blocked the spawn (`ReplayNote(frozen, !clouded)`), up to
  256 spawners. `FpoCancel` (an F cancel: the lot stays live) moves the list to a due list. `CbStep` then runs `FpoSpawnReplay` on the
  next live, unpaused tick: EA's `ObjectSpawner.ForceAnUnscheduledSpawnAttempt` (the same chance draw as the blocked alarm, random-equal),
  counter 6203. The alarm itself was re-armed by EA (`TriggerSpawn` runs `UpdateSpawnAlarm` after the blocked try). The drop end forgets
  the list, because a clouded lot's spawners are replayed by the page-in catch-up. One-shot class B creates (`SgStep`) have no spawner and
  are not replayed (same rule as clouding).
- **O3-a, CbFirst cancels F.** The first line of `CbFirst` is `FpoFirst(lot, why)`, placed before the `CbCount` gate because an F lot is not
  clouded. A lot in F is given back live through `FpoFCancel`; a cancel asked during a step waits for that step (S2). Why token:
  `first-<why>` with spaces turned into dashes (`FirstWhy`, so the end line keeps `why=[\w-]+`). Counter 6204. A D lot keeps today's flush
  (`CbPageIn`). Callers: move-in, move-out, real estate, NPC move-in pick, food truck, venue, lot type change and left, desim, arrive,
  catch-up, wildflower, proxy home.
- **O4, day-period timers keep their phase.** `FpoDayHandle` is true when every live timer of a handle repeats with a period that is a whole
  number of sim days (`DayPeriod`). `FpoRelease` (lot timers) skips such a handle. `FpoGlobalShift(ticks, dtPart)` gives it `ticks - dtPart`
  (`HandleShift`), so a held Global day timer gets only +hold and -hold (net 0), and other handles keep +dt. Counter 6205 counts the handles
  kept. Non-repeating `AddAlarmDayNonRepeating` timers stay shifted: one firing is up to dt late, with no drift.
- **dt logging:** `recloud: frozen dt lot=0x.. sim-min=<f> drop|cancel` at every release, so the first run measures dt.

Tests (offline): `tools/selftest/frozenpageout/run.ts --mutate --coverage` gives core 100% statement coverage (91/91 lines) and 255/255 mutants
caught: 17 new core mutants and 16 new wiring mutants, plus pins for every fix site and order. `householdexempt` passes (3 sites listed,
64/64 mutations killed).
Not built here: O3-b kill list, O4 minor (handle snapshot at `FpoBegin`), O2 native task reset (all three in sec. 10.3). The game run is
the frozen page-out queue (`clouded-frozen-pageout-rerun1-1210`), repinned to this build.

### 10.3 Gap fixes, part 2 (2026-12-10, same branch, ledger §791, counters 6219-6223, NOT RUN)

Same switch `kCloudedFrozenPageOut` (no new switch), same package `ts3fixes.package.fpo-gaps-1210`. Static and offline only. No Sim is
changed by any of them: the kill list never holds a Sim, and O2, O4 and the pre-pass touch objects and timers only, so the household
rules are unchanged (`householdexempt` passes, no new scope site).

- **O2, threaded objects refuse the reset.** `FpoThreaded(g)` is `g.GetScriptExecuteType() == ScriptExecuteType.Threaded`; a throw
  counts as threaded. `FpoResetScan` passes it to core `ResetExcluded(names, threaded)`. A threaded object (its own script task: Sim,
  Lot, MarineLifeBase, MinorPet, BirdCage, any mod class) never gets a managed reset, because `DoRootReset` resets synchronously only a
  non-simulating object. So it refuses the pass, as the named list does. Counter 6222. [verified, decompiled 1.67]
  `GameObject.GetScriptExecuteType` is public virtual, so a mod class that overrides it is read correctly.
- **O3-b, the game's destroys during the drop are applied again.** With a kill list, core `GameCensus(..., killD, found)` sends a game
  record at or after the drop start that is not a cascade to `killD` instead of `found`. A record before the drop start (the lot changed
  in F) still FAILs. `FpoEnd` stores `sFpoKill[lot]` and logs `recloud: frozen-check lot=0x.. kill-after-pagein=[ids]` (split under 480
  characters, no FAIL word), counter 6219. `RcFinish` calls `FpoKillAfterPageIn` after `FpRcIn` and before `AcApply`. It destroys each
  id again (EA's `Destroy`, counter 6220) and skips a Sim, then logs `recloud: frozen kill lot=.. destroyed= absent=`. The list lives in
  memory only (no mod data in saves) and is cleared at world reset.
  **Save choice: (a) flush.** `RcSavePageInOne` pages in a lot that has a pending kill list even when its row is a born row
  (`!SavePageIn(st) && !FpoKillPending(id)`), so `RcFinish` runs the kill before EA writes. Option (b), "cancel the freeze when a save
  starts", does not cover the gap. A save during F already cancels F, and a save during D already flushes the drop
  (`RcSliceFlushAny("save")`). The kill list exists only after the drop ends, when the freeze is already over.
- **O4 minor, handle snapshot.** `sFpoLotH` maps each lot timer handle to the tick it was first seen frozen. `FpoLotSnap` runs at
  `FpoBegin`, after each `FpoFDrive` drive and after each frozen `RcSliceTick`. `FpoRelease` shifts each handle by core
  `HandleDt(now, freeze, known, start)`. A handle that no snapshot saw is shifted by 0, because it was not frozen yet. Counter 6221 counts
  handles whose start is after the freeze.
- **EA Dispose cascade pre-pass, sliced.** Before its first destroy, a frozen drop notes the kids of every census object that is still
  alive (`FpoOwnNoteSlice`). Without this, an owner that a parent's destroy took with it is never reached by the per-destroy note
  (Twinbrook Community Gardens: SOIL takes PLANT, then `Plant.Dispose` destroys SOIL and SEED as the game). `sFpoOwn` keeps up to 4
  owner types per kid (core `OwnAdd`, `kOwnPerKid`), so a decoy owner noted first cannot hide the real one. `FpoDisposeOnStack` walks the
  stack once and checks every owner type (core `AnyOwner`).
  The pass is sliced like the other drop steps. `RcSlice.OwnNext` is a cursor into the vector. Core `NoteSlice` notes objects from the
  cursor, in order, until the slice budget (`kSliceBudgetUs`, counted from the slice start) is used, and always notes at least one.
  `NoteOnly` keeps the destroys back in a slice while the pass is unfinished or has used the budget. A flush has an endless budget, so it
  notes everything and then drops. An object the game destroyed between two pre-pass slices is skipped. Its own destroy is a game record
  after the drop start, so it goes to the O3-b kill list, together with any kid that was not yet noted. Its noted kids taken inside its
  Dispose are its cascade. After the page-in the kill reproduces the game's destroys and nothing FAILs (selftest
  `cascade sliced: SOIL dropped by the game mid-scan`). Note-only slices count in the drop's `max-slice-ms`, which the queues hold under
  16 ms. Log, once at the end of the pass: `recloud: frozen own-note lot=0x.. objects= kids= ms=<total> slices= max-slice-ms=`, counter
  6223. Both frozen page-out queues require it.

Tests (offline): `frozenpageout --mutate --coverage` gives 110/110 core lines and 297/297 mutants caught. The sliced pre-pass adds 5 core
mutants (budget ignored, restart at 0, budget checked before the first note, unfinished pass destroys, over-budget pass destroys) and 5
wiring mutants (pass not run, note-only slice destroys, cursor not kept, dead object noted, logged every slice). A cascade simulation
with one note per slice gives the same notes as a single slice. `householdexempt` 64/64. NOT RUN in game: queues
`clouded-frozen-pageout-1210` and `-rerun1-1210`.

## 11. S1 built (2026-12-09, branch `feature/clouded-frozen-pageout-s1-1209`, ledger §754, NOT RUN)

Switch `kCloudedFrozenPageOut` (Tunable, default off, needs `kCloudedRecloud`), files `CloudedFrozenPageOut.cs` (glue) and
`CloudedFrozenPageOutCore.cs` (pure, selftest `tools/selftest/frozenpageout`). Counters 6125-6136 (`fixes-6125`; renumbered from 6113-6124, which the 1208q fold gave to speaker-reload): started, done,
F cancels, flushes by household-scope reader / page-in, by save / quit / travel, by the cap, NPC queue refusals, NPC run refusals,
alarm managers skipped, timers shifted, end-check FAIL, end-check ok.

Built (differs from the table in sec. 10 where noted):
- `RcOut` is now a wrapper (`RcOutBody` is the old body): the freeze starts first, so the census is taken after the freeze.
  The freeze never starts for an exempt lot (`FarLotExempt`: household, selected, unknown scope, world lot) or without Hook A.
- Alarm hold: Hook A (`FhAlarmHook.SimHook`) skips the frozen lot's manager before the farhold switch gate; the exemption is
  re-read on every call. A cancel (refusal before the row is written) and the end of the drop move each timer of the manager by the frozen
  time (`UpdateAlarmTime`). `RcLot.OutT` and so the carried alarms count from the freeze tick (tFreeze, sec. 4).
- Interactions: `VnQueue.InsertHook` / `VnInst.RunHook` refuse an NPC on the frozen lot (before the flush). A household,
  selected or unknown-scope Sim (`IsPlayerSim`: a refusal is a cut, so HouseholdToo never lifts it) keeps today's vanilla insert and
  flushes the drop: the lot waits.
- Drop: `RcSliceStep` flushes the rest at the cap (30 s) or when the lot became household scope.
- End check in `RcSliceEnd`: the census id set (vector + native-only) must be gone from the lot and nothing else may remain
  (`frozen-check lot=0x.. census=N dropped=N ok`, else `FAIL frozen-check` + `frozen-check+` continuation lines with the ids, under 480
  characters; a FAIL makes the op answer FAIL like `left != 0`).
- Lines: `recloud: frozen path=dirty lot=`, `recloud: frozen done|cancel lot= step=drop|pre-write ms= max-slice-ms= [why=]`,
  `recloud: frozen refuse lot= queue|run` (first 16).

Not in S1 (the doc's S1 row lists the first two, the brief moved the end check and the census order up): F is still one sim step
(S2 slices it, so nothing can tick inside it yet), Global timers of lot objects are not held (S2: nothing ticks inside one step),
`Lot.UpdateReactions` is not skipped (O6: FarObj and WakePark already patch it; S2 picks the owner), `HpCloudedNpc` and the F-state
route rule are not needed while F is atomic (S2), no reset step (S3), no dirty / clean path (S5, every lot logs path=dirty),
no native write split (S7). A game destroy of a census object mid-drop is still absorbed as "gone" (the ring only sees outside objects).
Queue `clouded-frozen-pageout-s1-1209` (SV Central Park and Bridgeport, one re-cloud each) is the S1 correctness run.
S2 needs: the F steps sliced (RcStep state machine over desim / users / census / facts / pageset), `HpCloudedNpc`, Global timer hold,
the reactions owner, and the household-arrival cancel inside F (Hook A re-read already cancels the skip only).

## 12. S2 built (2026-12-09, branch `feature/clouded-frozen-pageout-s2-1209` off S1 @4c0a3d736, ledger §758, NOT RUN)

Counters renumbered: S1's 6113-6124 clashed with speaker-reload (1208q fold), now **6125-6136** (S1) and **6137-6144** (S2), block
`fixes-6125` (registry, code, selftest pins). Same switch `kCloudedFrozenPageOut` (default off, needs `kCloudedRecloud`).

- **F steps sliced.** `RcOutBody` is now the iterator `RcOutIter` (one body): `RcOutBody` drives it to its end (the one-call op,
  unchanged result), a frozen sliced op (`RcOut` wrapper, `FpoFDrive`) drives it from `RcStep`, `FrozenPageOutCore.Drive`, 10 ms per
  sim step (`kFBudgetUs`; the first step always runs, a step is never cut). F steps (one `yield return` each): 1 gates, 2 census,
  3 pose + refs + Global hold, 4 facts / desim / route answer, 5 spawn-gate clear + page set. Everything after the last yield is one
  step: census guard, repo / ids gates, native begin, seed, write, detach, `AcCapture` (the native write split is S7).
- **Same result as one call** [verified by construction + unit cases]: both ways run the same iterator; the unit cases drive a fake F
  body in one call and in slices at 5 budgets and compare steps, order, answer, step count and the "budget plus one step" bound.
- **Census guard.** After the last yield the lot's native object list must equal the census (`SameIds`, ids and order); a change while
  F waited (a game create / destroy that bypassed the freeze) refuses the op with `... (census moved, retry in flight)`, which the
  job's existing " in flight" retry reruns (counter 6139, line `recloud: frozen lot= census moved N -> M`).
- **Cancel in F (vanilla path, the lot waits).** Before every F step `FpoFCancelWhy` re-reads: household / selected / unknown scope on
  the lot (`FarLotExempt`), save, switch off, cap 30 s, lot gone. A household / selected / unknown-scope Sim's insert or run on a lot
  object cancels through `RcSliceFlushLot` (NPCs are refused before that by `FpoGate`); save / quit / travel through
  `RcSliceFlushAny`. A cancel asked while a step runs waits for that step; if the step already wrote the row the drop flushes (today's
  path). Cancel = `FpoCancel`: Hook A owner off, lot timers shifted by the frozen time, Global timers given back (hold + frozen time),
  answer `REFUSED frozen lot cancelled (<why>)`, line `frozen cancel step=pre-write why=<why>`.
- **Global timers of lot objects (F).** At step 3 the uncleared Global timers whose owner is a census object (not a Sim) are pushed out
  by one sim day (`kGlobalHoldTicks`; `AlarmManager.UpdateAlarmTime` adds the delta to the due [verified, AlarmManager.cs]); owner-less
  timers stay. After the census guard the hold is lifted (-1 day) before `AcCapture`, which counts time left from the freeze clock; a
  cancel adds hold + frozen time. The hold covers F only: during the drop the objects die with their timers (S1 limit, recorded).
- **HpCloudedNpc** = `HpClouded || frozen` (F and D) for the spawn gate (3 sites, `CloudedSpawnGate.cs`); household readers keep
  `HpClouded` (the native row), so a lot in F is not clouded for them (open check O1 not needed: no household reader changed).
  The NPC car drop and car cleanup keep `HpClouded` on purpose (cars are census objects).
- **O6, `Lot.UpdateReactions` owner** [verified in source: `Patch` chains hooks on one method (`sHooksOn`; only the same hook twice is
  refused), `NotPatchable` tests only "compiled"; FarObj's `FoLotHook.ReactHook` is the functional hook, WakePark's `WpLotHook` is a
  measurement probe with no skips]: owner = `FoLotHook` (first line `FpoReactSkip`, never for an exempt lot, counter 6142). It exists
  only when `kFarObj` + `kFarObjLight` patch it (corrected 12-10, sec. 10.1 O6: the patch goes in at Apply whatever the switches); without them reactions of the frozen lot keep running (vanilla, no gap in
  exactness). [inferred: the chain order of the two hooks when both patch is not read at runtime.]
- Limits: no reset step (S3), no dirty / clean path (S5, every lot `path=dirty`), no native write split (S7), Global hold in F only,
  arrival guards (CloudedArrive / TeleportGate) do not yet treat an F lot as "being clouded" (they see only the slice / clear-lot state;
  a household arrival cancels through the per-step re-read). S3 needs: the reset step between census and facts (its yield point),
  the O2 / O3 checks, reset of transient objects through the same iterator.

## 13. S3 built (2026-12-10, branch `feature/clouded-frozen-pageout-s3-1209` off S2 @298d27a33, ledger §759, NOT RUN)

Counters 6145-6152 (`fixes-6145`, registry): 6145 objects reset, 6146 NPC user interactions cancelled, 6147 resets refused (household user,
excluded class, still busy, lot grew), 6148 unseen NPC users kicked by a reset, 6149 Global timers held again after `AcCapture`, 6150 arrivals
at a lot in F, 6151 F cancelled by a household-scope arrival or teleport, 6152 reset steps run. Same switch `kCloudedFrozenPageOut` (default off).

- **Reset step (F step 6, own yield point).** In `RcOutIter`, after the census / pose / refs / Global-hold yield and before the facts, gated on
  `stepped` (the one-call path is unchanged: same op order, same lines, no extra call). `FpoResetIter` = scan, then one yield, then one yield per
  reset object. Scan (`FpoResetScan`): per census object (never a Sim) that is transient (`FrozenPageOutCore.Transient`: `InUse` or a non-empty
  user / reference / routing-reference list). Pass 1: a household, selected or unknown-scope user (`IsPlayerSim`) refuses the whole pass
  (`frozen: household user on <class>`) before anything is cancelled. Pass 2 per NPC user (`UserStep`): `InteractionQueue.CancelAllInteractions`
  first, then wait (unseen 1 s, seen up to the 2 s ceiling, then `UdFade`; refusal `frozen: N user Sims in flight (retry)`, the job's " in flight"
  retry), only an unseen NPC still using the object after its wait is reset with it (seen never). Then the exclusion list
  (`kResetNever`: CowPlant, BabyDragon, MarineLifeBase, MinorPet, class or base) refuses an excluded transient object. Reset =
  `GameObject.SetObjectToReset()` (synchronous), once per object in the list. After: no object busy (else `frozen: reset left <class> in use`),
  lot object count not higher (else `frozen: reset grew the lot a -> b`). If anything was reset the census / pose / refs are read again and the
  Global hold is added for new timers (`FpoGlobalHold` is additive now). A refusal ends the op like a facts refusal: the lot is unfrozen, the job retries.
- **Global hold to the drop end.** After `AcCapture` (which still counts from the freeze clock, hold lifted before it) `FpoGlobalRehold` pushes the
  same timers out by one sim day again; the drop destroys the objects with their timers, a survivor (kept object) gets hold plus the frozen time back
  at the drop end (`GlobalRelease(dt, hold, false)`), so it resumes with the time left it had at the freeze. A cancel in F is unchanged (state 1 or 2).
- **Arrive / teleport.** `CaState` and `TgState` count `FpoFrozen(id)` as Unloading (F and D), so an NPC placement waits (`TgHold`) and an NPC arrival
  flushes as for a lot being clouded. A household, selected or unknown-scope Sim never waits for F: `TgHold` calls `FpoArriveCancel` (F ends, the lot
  stays live, `why=household`); `CaArrive` already flushes through `RcSliceFlushLot`, which cancels F.
- **O2 (native reset of a threaded object's task)** [verified for the managed path, inferred for native]: `GameObject.SetObjectToReset()` for a non-Sim
  object never calls `ScriptProxy_SetResetState` (that extern is reached only through `ScriptProxy.SetObjectToReset`, a Sim's deferred reset): `DoRootReset`
  runs `DoReset` in the same call and touches only component `OnReset`, the lot alarm manager's `DeletedOnReset` timers, the parenting hierarchy, the user lists,
  `SimLine`, animations and one-shot functions tied to the object id. A task the object owns on a native thread is not touched by that path. [inferred: what
  native does with the `kResetRequested` flag of an object's own task is not read; S3 never sets it for an object, only for its Sims through the managed list walk.]
- **O3 (world systems that create objects on a lot)** [verified: scan of `CreateObject` callers in the decompiled scripts; inferred: the verdict]: the creators
  are (a) object alarms (fire spread / burst, leaf piles, meteor timers): lot alarms are held by Hook A, Global timers of lot objects by the hold, (b) Sim
  interactions: refused for NPCs by `FpoGate` and cancelled by the reset step, (c) world events with no lot owner (meteor showers, emergency fires from the
  fire manager, resort daily alarms, story progression): not held. A create in (c) moves the native list: the census guard refuses the op (`census moved`,
  retry), and the end check names an extra id. Seasons weather (puddles, snow) is native / terrain, not script objects [inferred, not read].
- Limits: no dirty / clean path (S5), no native write split (S7), the 30 s cap still ends F; a reset Sim is reset at its next tick, so a Sim that was kicked
  is handled by the facts step's "desim in flight" retry. No arrive / teleport-during-F repro exists yet (F is ~10 ms slices; it needs a harness op that
  starts a frozen op and then places a Sim): S4 / S6.
- Selftest `tools/selftest/frozenpageout`: 133 mutants caught, core statement coverage 56/56; householdexempt sites listed (2 new). Queue
  `clouded-frozen-pageout-s3-1209` (S2 jobs + forbids of the S3 failure lines). S4 needs: the end check lines for resets (census minus reset-destroyed ids
  are already out of the census because the census is read again), continuation lines, and an arrive-during-F harness op.

## 14. S4 built (2026-12-10, branch `feature/clouded-frozen-pageout-s4-1210` off S3 @8526321d5, ledger §760, NOT RUN)

Counters 6153-6156 (`fixes-6153`): 6153 census ids the game destroyed since the freeze (end-check FAIL), 6154 destroy ring overran (game destroys not checked),
6155 harness arrival fired in F, 6156 fired in D. Same switch `kCloudedFrozenPageOut` (default off); the off path is untouched (FpoGameDestroyed / FpoArriveRun
run only for a frozen lot, the op only when called).

- **End check, game-destroyed (sec. 5).** `FpoBegin` takes the destroy-ring head (`sFpoRing0`). At the drop end `FpoGameDestroyed` reads the records
  `[head at freeze, head now)` (`FrozenPageOutCore.GameCensus`: flag 0 = the game's destroy, 1 = our drop's; ids of the final census only, once each). A census id with a
  game record is a FAIL of its own: `recloud: FAIL frozen-check lot=0x.. census=N dropped=N game-destroyed=[ids]`. Ids destroyed by the S3 reset are not in the census
  (it is read again after the reset), so they are not counted. Ring off (older ts3native) = not checked; records gone (overran) = one line
  `frozen-check lot=0x.. ring overran from=.. head=.. (game destroys not checked)`, counter 6154, not a FAIL (the queue forbids that line: a correctness run needs the check).
- **Continuation lines.** `EndCheck` (4-argument form) splits missing / extra / game-destroyed over `frozen-check` + `frozen-check+` lines (`name+=[..]`), each under 480 characters,
  ids never cut; the first line is never a continuation (S1-S3 had this for missing / extra; S4 adds game-destroyed and fixes the first-line choice for any combination).
- **Harness op `recloud-farrive:<npc|household>[:<lot>|*]`** (`CloudedBornCheck`, test only, needs the switch): starts `recloud:<lot>` and queues the arrival; `FpoFCancelWhy`
  (read before every F step) fires it once F has run one step, so it lands between two F steps even when the whole F fits in one 10 ms `RcStep` call (phase=F). If F ended
  in one step the arrival goes before the first drop slice (phase=D, fallback in `RcSliceStep`). The arrival = the Sim of that kind (`Sim.ActiveActor` or `TgPickNpc`) is
  asked to visit the lot (queue insert) and `TgHold` is asked directly (the gate a trip start / teleport reaches: a household-scope Sim ends F, an NPC is held as Unloading). Line:
  `recloud: farrive who=<npc|household> phase=<F|D> lot=0x.. queued=<0|1> gate=<state>`. An op that ends before firing says `farrive lot=0x.. not fired`.
  Household exemption: the op picks a Sim by the kind the test names, changes no Sim and exempts none (2 sites in householdexempt sites.json, class harness).
- Repro `clouded-frozen-pageout-arrive` (Bridgeport; arm 1 NPC, drop, page-in, round trip; arm 2 household: `frozen cancel step=pre-write why=household`), queue
  `clouded-frozen-pageout-s4-1210` = S3 jobs + forbids (game-destroyed, ring overran, farrive REFUSED / not fired) + the arrive job. NOT RUN.
- [inferred] flag 0 in the ring = the game's destroy, also for destroys between our slices; our own Destroy calls run in the drop window (flag 1). A cascade the game makes
  inside our window would count as ours (not a FAIL here; the extra / missing checks still see it).
- Selftest `frozenpageout`: core statement coverage and mutants in the same run; tpgate pin updated for the S3 `FpoFrozen` term.
- S5 needs: dirty mark + clean path (`path=clean`, `OutWrite same=1`), then the game run of this queue.

### 14.4 Addendum (2026-12-10, branch `bugfix/fpo-dispose-cascade-1210` off dev `merge/clouded-cost-1208t` @6093e0c40, ledger §781, NOT RUN): Dispose cascade is not a game destroy

EA 1208t TB sweep, lot 0x6C11002FE2D1BAD0 (Community Gardens, 96 plants): the drop was clean (`dropped=577 left=0 unexplained=0`) but `game-destroyed` listed 186 ids (90 soils, 96 seeds). Cause [verified, Steam 1.67 decompile, `Plant.Dispose`]: `Plant.Dispose()` calls `GetSoil().Destroy()` and `Seed.Destroy()`. The engine runs Dispose of an object our drop destroyed later, at the ScriptTick drain after the drop window, so the destroy ring (flag 0) holds those destroys as the game's.

Rule (exact, not "read only up to Seq0"): a game record at or after the drop start (`s.Seq0`, RcRingStart) of a census id is forgiven only when that id is a Dispose-cascade kid: (1) noted as a kid of an object our drop destroys (reflection over the owner's instance fields: GameObject values and GameObject elements of collections / dictionary values, 64 per collection, plus its Parent; noted right before our `g.Destroy()`, frozen drop only) AND (2) the game destroyed it with a `Dispose` frame of the owner's type on the stack (hook in `DrPlDestroyHook.DestroyHook`, the one GameObject.Destroy hook; base `GameObject` / `ScriptObject` frames do not count). Everything else stays: a game record before `Seq0` always counts (the old rule), a game destroy after `Seq0` of a non-kid or without the owner's Dispose on the stack still FAILs (`game-destroyed`), ring off (`!RingOn`) forgives nothing. Core: `FrozenPageOutCore.GameCensus(from, seq0, head, ..., cascade, found)`, `CascadeKid(linked, disposeOnStack)`. Counters 6174 kids noted, 6175 game destroys forgiven (registry `fixes-6174`). Notes are cleared at the freeze start, the release and the world reset.

Other EA `Dispose()` overrides that destroy objects [verified: scan of the decompile for `override void Dispose()` bodies calling `.Destroy(`, 67 classes; all hold the kid in a field, a collection or the parent]: the same mechanism covers them without a per-class list. Examples: `Plant` (soil, seed), `ServingContainer` (food prop), `BarProfessional` (2 extenders), `CarvedPumpkin` (jig, lid), `FishBowlBase`, `Sprinkler` (footprint), `ChemistryLab` (potions), `GnubbField` (knights), `DrillHole`, `CityHall` (award jig), the Register family and `Urnstone` / `FruitVeggieStand` (items in a list), `MountedFish`, `BeachTowel` (umbrella, stereo), `ChickenCoopClassic`, `TreasureSpawnPoint`, `Bartending`, `GhostHunter`, the Car / CopCar situations. Not covered, by design: `Simulator.DestroyObject(id)` calls in Dispose (tasks / UI helpers, not lot objects), effects owned by objects (FX are native-only census ids, `OrphanFx`; their teardown is our own `RcFxDispose`, not a game destroy record), slotted children (the native engine destroys them with the parent; not seen as managed Destroy hooks, they stay as today: `went with its parent`, [inferred]), and inventory items (destroyed by `GameObject.Destroy` itself, inside our window, flag 1). A kid held only through a deeper object graph or a collection past 64 entries is not noted: the record stays a FAIL (conservative).
- Selftest `frozenpageout`: new core cases (ours then game cascade after Seq0 = pass; seed only as the game's after Seq0 as a cascade kid = pass; non-cascade game destroy after Seq0 = FAIL; game record before Seq0 = FAIL even for a noted id; a cascade kid does not hide another id; no predicate / ring off = plain S4), 6 core and 9 wiring mutants, all caught (223/223).
- Check at the next run: the queue's `frozen-check` lines on the Community Gardens lot read `ok`; counter 6174 > 0 and 6175 > 0 there; a FAIL `game-destroyed` with ids that are not soil / seed is a real game destroy. Cost [inferred]: one reflection pass per dropped object (per-type field table cached); no measurement.

## 15. S5 built (2026-12-10, branch `feature/clouded-frozen-pageout-s5-1210` off S4 @ea6817801, ledger §762, NOT RUN)

Counters 6157-6161 (`fixes-6157`): 6157 lots marked dirty by a household-scope Sim arrival, 6158 by an interaction run, 6159 by Build/Buy / Edit Town (active lot),
6160 frozen lots on the clean path (OutWrite same=1), 6161 frozen lots whose census equalled the born baseline but a household touch forced the exact path.
Same switch `kCloudedFrozenPageOut` (the marks and the path only run for it; off = today's `same`).

- **Dirty mark (sec. 8.1), memory only.** `sFpoDirty` (lot ids, `Dictionary`, no `HashSet`: System.Core is not in the game runtime), sticky until a world load / quit clears it
  with `sRcBorn`. Marked by: `Sim.InternalOnSetLotCurrent` (`VnSim.SetLotHook`) for a household / selected / unknown-scope Sim (`IsPlayerSim`), an interaction run
  (`VnInst.RunHook`, same predicate, target lot), and every tick (`CbStep`) while Build/Buy or Edit Town is open (the active lot: the whole lot, conservative). An NPC never marks.
  After a world load nothing is marked but only a lot with a born baseline this session (`sRcBorn`) can be clean, so every other lot is exact (decision 5).
- **Clean path.** The write stage takes `same` from `FpoSame(id, Unchanged(before, born, kept))`: not frozen = today's value; frozen = census equals the born baseline AND not
  marked (`FrozenPageOutCore.SameFlag`). `same` goes to `OutWrite(.., same)`, so a clean lot is paged back from the world file; the log says
  `recloud: frozen path=clean|dirty lot=0x..` (written here, with the final answer; S1-S4 logged `dirty` at the freeze). The `recloud out` line carries `same=1|0`.
  Native still ignores `same=1` for a lot without a `.world` source (the row then says `same=0`).
- **Not skipped on the clean path** (checked, not assumed): the F steps, the sec. 3.3 reset, the census guard and `AcCapture` still run. `AcCapture` also removes the paged objects'
  alarms from the live managers, so skipping it would leave alarms on destroyed objects; only the OutWrite source and the dirty rule change. [inferred] a clean lot's alarms are
  restored from the capture exactly as for an exact lot; the world-file page-in is the born page-in.
- **Harness op `recloud-dirty:<lot|*>`** (`CloudedBornCheck`, test only, needs the switch): marks one lot / every born lot dirty (the dirty arm of the repro). Changes no Sim.
- Household exemption: 2 `IsPlayerSim` sites listed in householdexempt sites.json (class exempt: they only make a lot exact). A household lot is never frozen (FarLotExempt, S1).
- Repro `clouded-frozen-pageout-clean` (Bridgeport): arm 1 untouched born lot -> `path=clean` + `same=1`, arm 2 after `recloud-dirty:*` -> `path=dirty` + `same=0`; page-in equal, round trip differs 0.
  Queue `clouded-frozen-pageout-s5-1210` = S4's three jobs (path regex `(clean|dirty)`) + the clean job. NOT RUN.
- Selftest `frozenpageout`: S5 unit cases (SameFlag truth table, DirtyBase, MarksDirty, BuildMarks, PathWord/PathLine), wiring pins, mutants, core statement coverage.
- S6 needs: the game run of this queue (and S1-S4); then selftest-wide defaults decision (switch ON is 1208r).

## 16. S6 built (2026-12-10, branch `feature/clouded-frozen-pageout-s6-1210` off S5 @0f0ff33af, ledger §763, NOT RUN)

Closing stage before the 1208s fold. No new counter (Edit Town marks use counter 6159 with Build/Buy). Same switch `kCloudedFrozenPageOut` (default off).

- **Dirty marking, decided (as recommended).** Build/Buy marks the active lot only (the per-tick `FpoDirtyPoll` keeps `IsBuildBuyLikeState`; `IsEditTownState` is gone from it: Edit Town open
  marks nothing). Edit Town marks every lot the player changed, through four hooks (the types are internal, found by name in the assembly that holds `Lot`):
  `EditTownModel.EndPlaceLotContents` (place: `mPlacementLot`), `EndMoveRotateLotContents` (move / rotate: `mPlacementLot` and the source lot of `mPlacementInfo.LotId`),
  `EditTownModel.ChangeLotType(ulong, bool, LotType, CommercialLotSubType, ResidentialLotSubType)` (marked only when it returned true), and the static
  `BinCommon.BulldozeLot(Lot, bool, bool)` (bulldoze, the clear of a move source, a cancelled placement; over-marking only makes a lot exact). The commit hooks mark BEFORE the original
  (it nulls the placement fields) and always call it; a mark never changes a Sim or the call.
- **Verified / inferred.** [verified, decompiled Steam 1.67] the four methods exist with these signatures; `BulldozeLot(ulong)` -> `KickSimsOffLotAndBulldoze` -> `BinCommon.BulldozeLot`;
  `EndMoveRotateLotContents` clears the old lot with `BinCommon.BulldozeLot(lot2, false, true)`; `ChangeLotType(ulong ..)` sets `Lot.LotType` after `ChangeLotTypeHelper`. [verified] `refs-resolve-check`:
  0 unresolved (build/Ts3Fixes.dll against game-copy/assemblies). [inferred] the Mono method swap takes on these four (no run; `AppliedLog` says `EditTownModel.<m>: ok` or the reason; a refusal
  leaves the lot unmarked there, so a lot changed in Edit Town on a build where the swap failed could take the clean path: check the log line at the first run). Not hooked: the static
  `EditTownModel.ChangeLotType(Lot, ..)` overload (no Edit Town caller found) and household placement (`PlaceFromGameBin` / `PlaceFromExportBin`: the household lot is never frozen, and its Sims mark by arrival).
- **Selftest `frozenpageout`** (`node tools/selftest/frozenpageout/run.ts --mutate --coverage`): new `EditTownMarks` truth table (8 cases), BuildMarks = Build/Buy only, 9 wiring pins for the hooks (patch lines, mark-before-original, result of `ChangeLotType` returned, source lot of a move,
  `ApplyFrozenEditTown` in Fixes.cs), new core and wiring mutants for each. Result: 208/208 mutants caught, core statement coverage 76/76 (100%).
- **Consolidated queue `clouded-frozen-pageout-1210`**: every S1-S5 job (SV Central Park and Bridgeport: sliced freeze, F steps, reset step, census, drop slices, end check incl. game-destroyed; arrive-during-F NPC + household; clean + dirty arms)
  on `ts3fixes.package.clouded-frozen-s6-1210` (tuning = S5 key by key), each regex with `regexCases`, dry-run exit 0, 0 job FAIL. REPIN NOTE (the fold's job): repin to the 1208r main package (all clouding ON) after the merge and dry-run again.
  No Edit Town game arm (no harness op drives Edit Town): its marks are covered by unit cases, wiring pins and mutants.
- **Repro audit** (`clouded-frozen-pageout-sv / -bp / -arrive / -clean`): player new-game path (Play on the first family), clean sequence (game 1 marks, quit, game 2 born), every step has a `mustMatch` or a bounded `until` (maxS 180 / 300 / 1200),
  no soft step except the seeded spawn check, household untouched. Gaps fixed: the arrive repro ended on the household arm (no proof the lot was intact after a cancel): now a round-trip check follows (`differs 0 pending 0`); sv / bp `expect` said `path=dirty`
  (S5 makes an untouched born lot `path=clean`): now `(clean|dirty)`.
- Next: the game run of `clouded-frozen-pageout-1210` (chain), then the 1208s fold; switch ON is 1208r.

- **selftest-all (12-10, a game chain was running):** 503 PASS, 2 FAIL, 0 TIMEOUT. FAIL: `tools/selftest/farobj/run.ts`, `tools/swap-stack-audit.ts` (NOT investigated: stopped at the context limit; the new Edit Town swaps may touch the swap-stack audit, check first). `vanilla.ts` passed. frozenpageout and householdexempt PASS.

## 17. Edit Town lot type game arm (2026-12-10, branch `feature/harness-edittown-op-1210` off `merge/clouded-cost-1208s` @8c8a90297, NOT RUN)

Harness only: no new switch, no behaviour change (the op needs `kCloudedFrozenPageOut` + `kCloudedRecloud` and is test code).

- **Op** `edittown-lottype:<hex|venue>:<CommercialLotSubType>` and `edittown-lottype-back` (`CloudedBornCheck`, `Fixes.FpoEtOp` in `CloudedFrozenPageOut.cs`). It calls `Responder.Instance.EditTownModel.ChangeLotType(lotId, false, Commercial, sub, undefined)`: the `IEditTownModel` entry the Edit Town UI calls, which is the method `FpoEtHook.TypeHook` swaps, so `dirty=1` in the answer proves the hook marked the lot. [verified, decompiled Steam 1.67] `Responder.EditTownModel` builds the model on first use (works in live mode; entering Edit Town would page every lot in, `CloudedBorn.cs` "edit town"); `EditTownModel.ChangeLotType(ulong ..)` is the public interface method. [inferred] the Mono swap took (`AppliedLog`, first run: `dirty=0` means the swap failed).
- **Scope guard (refuses, answer `edittown: REFUSED ...`):** household of the lot set, no active household (unknown scope), the active lot, a world lot, not a commercial community lot (the type stays Commercial, `deleteInvalidObjects=false`: no object is removed), a clouded lot, a household-scope Sim (`IsPlayerSim`) on the lot. `venue` = `RcPickKind("venue")` = the same pick as `recloud-kind:venue`.
- **Arm 3** of repro `clouded-frozen-pageout-clean` (before arm 2: a dirty mark lasts until the world resets): clean venue lot -> `edittown-lottype:venue:kMisc_NoVisitors` (`dirty=1`) -> `recloud-kind:venue` -> page-in -> round trip equal -> `edittown-lottype-back`. Queue job `frozen-pageout-clean-1210` now needs `path=dirty` and `same=0` at least twice (arm 2 + arm 3), the `edittown:` line twice, forbids refusals. Needs the pick to be the lot the type change used: a refusal-only candidate would make `recloud-kind:venue` pick another lot (then `dirty=1` still proves the hook, the path line count proves the dirty path ran).
- **Not done:** `edittown-bulldoze` (`EditTownModel.BulldozeLot` shows a progress dialog and needs a yielding context; it destroys the lot's objects, no restore in the same game). Place / move stay unit-pinned.
- Build `ts3fixes.package.edittown-op-1210` (source defaults = the 1208s main package + the op); queue job repinned to it.
- **selftest-all (12-10, no game job running):** 506 PASS, 0 FAIL, 0 TIMEOUT (first run: householdexempt listed the two new scope sites as unlisted; added to `tools/selftest/householdexempt/sites.json`). Dry-run of `clouded-frozen-pageout-1210`: rc 0, 0 job FAIL (preflight only: `rewind-spike.exe` missing in the worktree, old regex-format WARNs). No native change, native selftest not rerun.
## 18. S7 native write in parts: RE verdict NO for a split of the open write; fallback F1 (2026-12-10, branch `feature/clouded-frozen-pageout-s7-1210` off 1208s @8c8a90297, ledger §770, design only, nothing built or run)

Question (O5, §6.3): can the W step (`OutBegin` -> `RcSeed` -> `OutWrite`, ~0.6 s seed + ~0.33 s write on big lots, §114 point 2) run in
10 ms slices across sim steps while the lot stays frozen, with the written page equal to the unsliced one? Read on Steam 1.67
(`game-copy/bin/TS3W.exe`, Capstone direct-call scan + disassembly) and the decompiled `ScriptCore.LoadSaveManager` (local only).

### 18.1 What W does [verified]

| Part | Where | Cost | State it needs |
|---|---|---|---|
| `OutBegin` | `ClOutBeginImpl`: package, stream context, io set, script save begin `0x94ED90`, resource table | small | opens EA's script save cycle: `ctx+0x41 = 1`, managed `LoadSaveManager.BeginSaveObjects` sets the **statics** `mObjectGroupWriter`, `sTaskStates`, `sNativeWriter` |
| `RcSeed` | managed: walk every world `GameObject` (token or page), households + descriptions, `RcBuildStatics` (reflection over static fields), `writer.AddObject(token)` per outside object into `mVisited` | ~0.6 s (one stage line; no sub-split logged) | the open cycle for `AddObject` only; the walk, the kinds and the statics read need none |
| `OutWrite` | lot vtable `+0x28` = `Lot_SaveObjectGroup 0xC6F520`, table save `0x7D6710`, script save end `0x94F3D0`, then read-back, CRC, rename, header | ~0.33 s | the open cycle (per object `0x939220` -> script component `0x94F280` -> managed `SaveObject` -> `mObjectGroupWriter.AddObject(target)`) |

### 18.2 Why the open write cannot be split safely

1. **`0xC6F520` is one pass with back-patched placeholders** [verified, docs/370 §53.1 W1/W3 + §107 save note]: version, key tables, transform,
   placeholders, side-table begin, preamble, the lot's script group index, then per object u64 id + `0x939220` (a false return seeks the
   stream back to the record start), then the shared sections (`0x937450`: per type mask + back-patched length), then the side table with
   back-patched offset / size. There is no resume point: a split means re-implementing EA's lot writer (header, the shared-section
   accumulation, both back-patches) outside the game's own code. Not built (unsafe; exactness would rest on our copy of an EA writer).
2. **EA's script save begin has no re-entry guard** [verified, disassembly]: `0x94ED90` resolves the domain, then unconditionally invokes the
   managed method cached at `ctx+0x3C` (`BeginSaveObjects`) and sets `ctx+0x41 = 1`; it never reads `+0x41` first. Its only direct callers are
   two methods of the script save context, `0x94F140` (begin with flag `+0x42`) and `0x94F180` (begin when `+0x42` is clear and the argument is
   the world manager's `+0xB0`) [verified, direct-call scan: 2 sites]; they are reached through vtables from every EA save path.
3. **The cycle state is managed statics** [verified, decompiled]: `BeginSaveObjects` replaces `mObjectGroupWriter` and `sTaskStates`;
   `EndSaveObjects` adds `sTaskStates`, writes, then nulls both. `BeginLoadObjects` (every object-group load: our page-in, a sliced page-in,
   EA lot / household loads) **replaces `sTaskStates`** with the read collection, and `EndLoadObjects` disposes it and sets it to null.
4. So with our cycle open across sim steps, any EA save begin (game save, travel, lot / household export to the library) or any object-group
   load between two slices either replaces our writer (our seed tokens are lost, the records are then written into theirs) or nulls
   `sTaskStates` (our `EndSaveObjects` adds null or another load's stacks). `0x939220` drops a record on a component write failure with no
   log (docs/370 §107): **a silent, inexact page**. Today's net covers only the game save (`ClSavePre` aborts an open page-out) and quit.
   Within one call (today) nothing can interleave: Mono runs on the sim thread [verified, docs/25 sec. 4: object groups call into Mono, sim thread only].

Verdict: **no split of the open write** (neither the per-object records nor the seed with the cycle held open). Nothing built.

### 18.3 Fallback F1 (recommended next lane): slice the cycle-free seed work, keep the open cycle to one step

The parts of `RcSeed` that need no open cycle move before `OutBegin` into the frozen sliced steps (10 ms per step, after F step 5):

- **W0 (sliced, cycle closed):** snapshot `GetObjects<GameObject>()` once, then per slice classify each entry (`kinds` lookup,
  `RecloudCore.Token`, the token kind and id) into an ordered list; households + descriptions the same; `RcBuildStatics` field reads per slice
  (the field list is already memoised in `sRcScan`). No writes to `sRcTok*` maps here (a cancel leaves them as today).
- **W1 (one step):** gate, `OutBegin`, replay the list in order: skip an entry now `HasBeenDestroyed` (the unsliced walk skips it too), apply
  today's map side effects, `add(o, VisitedIndex(writer.AddObject(token)))`; then `OutWrite`.
- **Exactness gate:** the replay equals an unsliced seed at W1 only when no world object was created and no static field changed between the
  snapshot and W1. Created: compare the native object index generation (`CloudedIc` N1 `Gen`, IC 8) taken at the snapshot; moved -> run
  today's unsliced `RcSeed` in W1 (today's cost, never a different page). Statics: read the static values again in W1 only if the W0 statics
  cost is small; else re-read by reference compare per field (open: measure).
- **Cancel / rollback:** W0 holds no EA state: a cancel (any §7 row) drops the list. W1 keeps today's RC1b contract (`OutAbort` on a seed
  throw, `CiReattach`, no row). Household / selected / unknown-scope lots never reach W0 (existing exemptions, unchanged).
- **Expected:** W1 = `OutBegin` + one `AddObject` per token + `OutWrite` (~0.33 s). The gain is the share of the 0.6 s seed that is walk,
  classification and statics. **RUN FIRST:** that share is not measured. Next lane: one DiagLine in `RcSeed` with walk / add / households /
  statics ms (diag only, no switch), pinned into a copy of `clouded-frozen-pageout-sv` (`recloud seed-split` line required, `regexCases`), one
  game run; build F1 only if walk + statics is a clear share (recommend > ~0.2 s).

**Measure step built (2026-12-10, `ts3fixes.package.fpo-s7-timing-1210`, S6 sources + one line, no switch):** every re-cloud seed now logs
`recloud-seed: lot=0x<id> ms=<f> sliceable=<f> open=<f> write=<f> objs=<n>` (always on, one Stopwatch-style timer pair per `AddObject`, no
per-object logging). `ms` = whole `RcSeed`; `open` = the `AddObject` replay inside it (needs the open cycle); `sliceable` = `ms - open` = statics
build, world walk, classification and token build (what W0 could do before `OutBegin`); `write` = `OutWrite` alone (needs the open cycle).
Required (min 1) in job `frozen-pageout-sv-1210` of `clouded-frozen-pageout-1210` (that job repinned to the new package; the other jobs keep
their pins and print the line only after the fold's repin). **Decision rule** (read over all lots of a run, p50 and max): F1 is worth building
when `sliceable` is above ~150 ms p50 on busy lots (Central Park, Bridgeport residential lots); then the W1 step shrinks to about `open + write`.
If `sliceable` is under ~150 ms p50, the 0.6 s seed is mostly `AddObject` + `OutWrite`: F1 gains little, keep the one-step seed and look at
S7b or at native cost instead. [inferred until the run] The `open` share also says whether a per-slice `AddObject` into a not-yet-open writer
could ever work (it cannot: needs the cycle open), so `open` is the floor of any F1.

### 18.4 Option S7b (not recommended now): hold the cycle open, guarded

Seed slices with the cycle open need an abort-first guard on **every** foreign cycle start: a Mono method swap (or native detour) on
`LoadSaveManager.BeginSaveObjects` and `BeginLoadObjects` that calls `OutAbort` before the original when our sliced out-cycle is open, and the
managed op restarts W. Open RE: whether a Mono swap catches a method native calls through its cached handle (`ctx+0x3C`) [inferred: no proof];
the native load begin entry. Even then `0xC6F520` (~0.33 s) stays one step (18.2 point 1). Gain over F1 = the `AddObject` share only.

### 18.5 Other fallback

The travel window (memory: sliced page-in in the travel window) fits page-ins, not page-outs: a page-out runs where no household goes, so
no travel window hides W. Not proposed.

### 14.5 Addendum (2026-12-10, triage lane `bugfix/clouded-1208t-triage-1210`): allon-compare SV game-destroyed, class-name diag

Queue `clouded-allon-compare-1210`, job `allon-compare-sv-1210` (set 1208u): the one frozen drop of the run, lot 0x6C11001C82372890 (Ocean Vista Cottage, NPC home), read `FAIL frozen-check ... census=179 dropped=179 game-destroyed=[6 ids, 3 pairs]`, while the sliced end read `destroy-ring ... ours=0 game=0 unexplained=0` and the drop itself `left 0`. The lot holds 3 plants (`clouded-catchup ... plants=3`, `EvaluatePlantGrowth:3`) and is the only frozen lot. [inferred] the 6 ids are the 3 plants' soils and seeds, destroyed by `Plant.Dispose` after our drop (sec. 14.4, the same shape as the EA TB Community Gardens case), so the Dispose-cascade fix (`bugfix/fpo-dispose-cascade-1210`, in the 1208v inputs) covers it. Not proven: the log has no class for those ids.

Diag added (no behaviour change): while a lot is frozen, the managed `GameObject.Destroy` hook (`DrPlDestroyHook`) notes id -> class (cap 4096, cleared at FpoBegin); a failing end check adds `recloud: frozen-check lot=... game-destroyed classes=[id=Class,...]` (`?` = no managed Destroy seen, i.e. a native destroy). Check at the rerun: with 1208v the line should read `frozen-check ... ok`; if it still FAILs, the classes line names the cause.

Other SV extras of the same job [inferred, EA transients, not ours]: `+CarServiceSedan@L0` on rabbit-hole lot 0x0908001FD5991D50 (runtime id, `src=script`, `outside=1/0`, service car of an arriving Sim); `+SocialJigOnePerson@L2` at 28 Hour Wellness Gym 0x6C11001D27D24720 (`via=save`, 220 live / 219 saved: the census already read 220 objects with "a Sim is on the lot" before the save; a runtime social jig is not saved).

## 19. AW21: does every page-in pass the F gate? Two-thread page-in test (2026-12-14, branch `duet/pagein-threads` off `test/clouded-save-fix-steam-1214` @8974e549c, NOT RUN in game)

Rodney: races and deadlocks are proven offline and detected passively; no game repro forces them. Read in 8974e549c.

### 19.1 Proof chain [verified in code unless marked]

- P1. F starts only after `RcOutIter`'s gates, which refuse a lot that has a row (`CloudedRecloud.cs:1420`, "is clouded already"), a lot whose page-in check is queued (`:1424`) and a lot in the sliced pipeline (`:1425`, `SpiRecloudRefusal`).
- P2. The row is written inside the last F step, and `FpoFDrive` clears F in that same call (`CloudedFrozenPageOut.cs:550-555`). So outside an F step, `FpoInF(id)` implies `CbIndex(id) < 0`. Inside an F step, a reader sets the cancel for later (`sFpoRunning`, `FpoFCancel`).
- P3. `CbPageIn` answers "already whole" for a lot with no row: it does not load and it does not cancel F (`CloudedBorn.cs:1689`). So a direct caller that meets an F lot can never load the lot a second time. The only harm is the O3-a stale facts: the caller changes the lot and the drop then runs on the census taken at the freeze. Only callers that change the lot carry that harm, and those are the `CbFirst` readers, which are gated (`CloudedBorn.cs:2486-2492`).
- P4. `RcIsOut(id)` (`sRcLots`) is set at the drop end (`CloudedRecloud.cs:1906`, `:1963`) and cleared in `RcFinish` (`:2093`). RcOut refuses a lot while its check is queued (P1). So `RcIsOut` implies the lot is not in F. [inferred: a check that never reaches `RcFinish` leaves a stale entry. That lot is still refused by `:1424`]
- P5. `SpiWantLot` refuses a lot with no row (`CloudedSliced.cs:151`), and RcOut refuses a lot in the pipeline (P1). So no sliced start (`SpiRequest`, `SpiStart`, `SpiFloorStart` from fill or preload) meets an F lot.
- P6. Every save path ends F before EA writes: `CloudedSaveBarrier.cs:264` (`RcSliceFlushAny`), and the F step check answers "save" (`CloudedFrozenPageOut.cs:566`).
- All page-in callers run on the sim thread. No page-in loop below yields between building its list and calling `CbPageIn`, so no lot can enter F in between.

### 19.2 Direct `CbPageIn` callers (no `CbFirst` / `FpoFirst` in front)

Filter = what gives the caller its lot id. "Row" means it comes from a `CloudedIc` row walk, `CbIndex >= 0`, or a native row flag. A row-filtered caller cannot meet an F lot (P2).

| file:line | passes the gate? | can it meet an F lot? |
|---|---|---|
| CloudedBorn.cs:2355 CbPageAll | no | no: `CbIndex < 0` skipped (proven) |
| CloudedBorn.cs:2492 CbFirst | it is the gate (FpoFirst first, before the CbCount gate) | handles it (proven) |
| CloudedBorn.cs:2649 must-load | no | no: `CbIndex < 0` skipped (proven) |
| CloudedBorn.cs:2682 fill | no | no: row walk, `RcIsOut` / `RcSlicing` skipped (proven) |
| CloudedBorn.cs:2703 after-flush | no | no: `AfterFlush.Next` keeps rows only (proven) |
| CloudedBorn.cs:2880 harness pageinsave | no | no: row walk (proven) |
| CatchupTimed.cs:58 | no | no: `PageLot` needs `CbIndex >= 0` (proven) |
| CloudedCarry.cs:225 / :298 (harness) | no | no: rows with `CslDeferred` (row flag) (proven; that `Expect` answers 0 for a lot with no row is [inferred]) |
| CloudedCreate.cs:249 | no | no: `CdClouded` row cache keyed by count + native `Gen` (proven if `Gen` changes on every row change [inferred]) |
| CloudedHbSailLive.cs:182 | no | no: `RcIsOut(port)` (P4) |
| CloudedHolderCheck.cs:32 | no | no: row walk (proven) |
| CloudedHouseboats.cs:388 HbPageUnit | no | no: unit members from rows, plus the asked id, which has a row (`HbUnitBorn > 0`) (proven) |
| CloudedHouseboatsLive.cs:95 | no | no: `RcIsOut(port)` (P4) |
| CloudedMapTag.cs:327 MtNeed | no | inferred no: `sMt` keeps tags of clouded lots. `MtSweep` drops a tag once its lot is in, and runs every step after a `Gen` change. An F lot needs a page-in, a finished check and a later RcOut first |
| CloudedPageInSeam.cs:50 PsStep (preload) | no | no: queue purged of `CbIndex < 0` in the same call (proven) |
| CloudedRabbitHoleLive.cs:116 | no | no: row walk (proven) |
| CloudedRecloud.cs:2582 save | no | no: `sRcLots` (P4); F was ended by the save (P6) |
| CloudedRecloud.cs:2665 / :2837 recloud-in | no | no: `CbIndex < 0` skipped (proven) |
| CloudedRecloudUnit.cs:162 / :175 | no | no: `hbId` is out (`RcIsOut`), and unit ops use the one-call RcOut, never F steps (proven) |
| CloudedRhQuery.cs:177 RhqPageOne | no | no: `RhqOut` keeps rows only (proven) |
| CloudedSaveAll.cs:65 | no | no: `CbIndex >= 0` (proven) |
| CloudedSaveGuard.cs:524 / :550 | no | no: `SgOut` row walk and `CslDeferred` (proven) |
| CloudedSaveLoad.cs:543 / :754 | no | no: rows with `CslDeferred` (proven) |
| CloudedSliced.cs:59 SpiFloorStart | no | no: the id comes from fill or preload (rows) (P5) |
| CloudedSliced.cs:269 / :387 / :388 / :408 (SpiStart, slice end) | no | no: queued only with a row (P5) |
| SpiRequest (CloudedSliced.cs:437) | no (queues only) | no: `SpiWantLot` (P5) |
| Not in the handoff list: CloudedShell.cs:54, CloudedSpecial.cs:463, CloudedSpawnerSweep.cs:138 / :221, CloudedTimeStatue.cs:127 / :292, CloudedWeatherStone.cs:73 / :244, CloudedWorldTypes.cs:357 / :398 / :420, CloudedVenues.cs:429 (harness), DesimReturn.cs:157, GraveLookup.cs:62 | no | no: each filters on a row (row walk or `CbIndex >= 0`; DesimReturn through `RetDecide(homeClouded)`, GraveLookup through `Decide(lotOut)`) (proven) |

Verdict: no direct page-in passes the gate, and none needs to. No direct caller can be handed an F lot. MapTag is the one link that is inferred rather than proven. Even if a caller did meet an F lot, P3 means it would load nothing. The O3-a harm needs a caller that then writes to the lot, and every such caller goes through `CbFirst`. No code change is proposed.

### 19.3 Two-real-threads test `native/ts3native/pagein-threads-test.h`

Same style as `devlist-test.h`: two real threads and mutant markers in the file. It is a model of the managed steps, because the product code is C#. Each step names the C# it stands for. Lock order: the lot (lot+0xD0) first, then Sims by rising id.

- Phase 1: the sim thread (bring-in, F steps, a `CbFirst` reader that changes the lot, a direct `CbPageIn` that meets the F lot, the drop) runs against a route worker. The worker reads the lot under its lock, then attaches to the actor and target Sims by rising id. 1 in 8 of its jobs route household Sim 0 into the lot.
- Phase 2: the same sim thread runs against the save helper (lot, then every Sim by rising id).
- Checks: C1 whole lot (live + paged == made; never live objects beside a written row) for every observer; C2 no NPC route into an out lot; C3 no drop while a household Sim routes into the lot; C4 rank check at every acquire (passive lock-order detector); C5 timed acquires (1 s, deadlock); C6 end state.
- Result here (Linux, g++ 13, 4 cores): baseline passes 50 of 50 runs, about 0.15 s each. Mutants: 12 of 12 killed in each of 3 runs of `run-mutants.ts`: gate removed, gate behind the row check, cancel leaves F running, page-in of a lot with no row loads, page-in without the lot lock, drop without the lot lock, route not cancelled at the drop, household exemption removed, worker takes Sims before the lot, Sims taken by falling id, save helper without the lot lock, re-cloud takes a clouded lot.
- Not done: not built with cl and not included in `selftest.cpp` (std threads beside `windows.h`, so it was left standalone). Run it with the g++ or cl line in its header.
