# 961: objects left "in use" after the Sim stopped using them (`inusesweep`)

2026-12-04. Static (ilspycmd decompile in `game-copy/decompiled`, local only) plus the existing run logs. Built, default off, **not yet run in game**. Branch `post/inuse-1204`, counters 6340-6379 (6340-6355 used), docs 961-963 assigned (only 961 used).

Symptoms this targets: a Sim never uses an object again, Sims wait for a seat or a bed side nobody is on, "object in use" fails (`ExitReason.ObjectInUse`) on a free object, and a Sim that gets reset because an object it left long ago is reset.

## 1. How EA holds objects [verified, decompiled]

Two kinds of hold, both one Sim on one object:

| Hold | Taken by | Released by | Who checks it |
|---|---|---|---|
| use list (`GameObject.mActorsUsingMe`, saved) | `AddToUseList(Sim)` (282 calls in 174 EA files), `StandardEntry()` for the Target | `RemoveFromUseList`, `ClearUseList`, the object's own reset | `InUse`, `IsActorUsingMe`, the `RouteTo*AndCheckInUse` helpers, autonomy (in-use score x0.2) |
| part (`PartData.mContainedSim`: seats, beds) | `SetContainedSim(Sim, ...)` (`SittingHelpers.ReserveSittable`, beds, pet beds) | `SetContainedSim(null, ...)` | `PartData.CanBeUsedBy`, `GetClosestEmptyPart`, `GetRoutingSlotsNotBeingUsed` |

What EA releases on its own:
- `InteractionInstance.Cleanup` releases **only its Target**, and only while `mInteractionState == StandardEntry`, plus the objects registered with `AddObjectToClearInUseList`.
- `Sim.DoReset` resets the current interaction's Target when the Sim is on its use list, and the posture containers; `InteractionQueue.OnReset` runs every queued interaction's Cleanup. Objects that are neither (a second object, a queued interaction's object) keep the hold.
- `GameObject.DoReset` clears its use list **and resets every Sim on it**, so a stale entry drags a Sim that walked away long ago into the next reset of that object.
- Gone (destroyed) Sims leave use lists through `deadrefsweep` phase 10 (docs/517, default on). Parts are not swept by anyone.

So a hold of a **live** Sim stays for good when:
1. `X.AddToUseList(Actor)` on an object that is not the Target (stove, serving container, surface, rabbit-hole proxy, subway, megaphone, ...) is released only on the interaction's normal path, and the interaction is cancelled, throws or is reset first;
2. the Target is added without `StandardEntry`, or the state moved on before the exit (then base Cleanup does not release it);
3. a part is reserved (`ReserveSittable` sets `ContainedSim` before the sit animation) and the interaction ends by an exception before `UnreserveSittable` (e.g. `Sit.Run` around `StateMachineEnterAndSit`): the seat stays refused to every other Sim;
4. a `Cleanup` override skips base (the known ones are fixed: `chestuselist`, `rubbleuselist`, `floorswitchuselist`, pet `WakeUpSim`).

## 2. Siblings (rule: `tools/static/inuse-siblings.semgrep.yml`)

Two rules, both checked on a toy file with positive and negative cases:
- `inuse-add-no-cleanup-release`: `$O.AddToUseList(...)` on an object other than Target/base/this, in a class whose `Cleanup` never calls `$O.RemoveFromUseList` and which never registers `$O` with `AddObjectToClearInUseList`.
- `inuse-part-no-cleanup-release`: `SetContainedSim(<Sim>, ...)` in a class whose `Cleanup` never clears a part (`SetContainedSim(null, ...)` / `UnreserveSittable`).

Results over the 220 decompiled EA files that take a hold, and over `mods/`: see §5. Every hit is the same shape: the release exists only on the normal path. All are covered by the one sweep below (it does not need to know the site), so none gets its own hook; the list is kept as leads for a targeted fix if a game run shows one site dominating the census.

## 3. Fix: `inusesweep` / `inusesweephh` / `inusesweeplog` (InUseSweep.cs, InUseSweepCore.cs)

Every `kInUseSweepMinutes` (30) sim-minutes a script task walks the world's objects in ~1 ms slices (yields between slices; stops at a save, CAS/Build, travel or world exit, keeping its marks). Per hold of a **live** Sim (gone Sims stay `deadrefsweep`'s):

- **busy** = the Sim still refers to the object: an interaction on it in the queue, the running stack or the transition (its Target, its `AddObjectToClearInUseList` objects, its linked interaction's Target; the object's parent or child counts), its posture chain's containers, slotted to it or carrying it. Any exception counts as busy. Busy holds are never touched and lose their mark.
- **mark**: the first pass that sees a hold orphaned stores the time and the use list version; a hold taken again (version changed) starts over.
- **release** at a later pass only when the hold is still orphaned, the mark is at least `kInUseSweepMinutes` old and the Sim has no interaction at all (queued, transition or running; any doubt counts as acting). Release goes through EA's own `RemoveFromUseList` (also the SimLine and the science component). Seat and bed holds (parts) are not released: a part stores only its Sim, so a retaken hold cannot be told from the marked one.
- **scope** (`HhSharedCore.Scope`): `inusesweep` covers Sims the player does not control, `inusesweephh` household and selected Sims; toddlers and babies are never touched (their carer's interaction holds them); a Sim of unknown scope counts as household (`IsPlayerSim`). Objects in an inventory and Sims as objects are skipped.
- Nothing is moved, created or destroyed; no order is redirected; no save format change (a released entry is simply not in the saved list).
- `inusesweeplog`: one line per released / would-release / exempt hold (`inusesweep: <verdict> use list|part of <type> 0x<id> held by <Sim> npc|household|selected, head <type|none>, orphaned N sim-min, at x,y,z`), capped at `kInUseSweepLogLines` (200). With the fix off it runs the pass count-only, which is the census missing from today's logs (§4).

Cost: one `GetObjects<GameObject>()` snapshot per pass and two field reads per object; the queue walk only for objects that are held. Not measured in game yet.

Counters: [6340] passes, [6341] passes stopped, [6342] holds checked, [6343] marked orphaned, [6344] use-list holds released, [6345] part holds released, [6346] would (off), [6347] exempt, [6348] errors, [6349] lines, [6350] marks high-water, [6351] mark overflows (cap 4096), [6352] objects in the last pass, [6353] longest slice (us), [6354] check errors, [6355] released holds of household Sims.

Checks: `Ts3Fixes.Fixes.InUseSweepCheck`: `run` (decision table with controls, read-only; off BROKEN / on FIXED), `force` (the selected Sim is put on the use list of a free object on its lot, marked as orphaned, stepped once, undone; off BROKEN / on+hh FIXED), `pass` (one whole pass now), `result`. Repro `inuse-sweep` in `tools/harness/repros.json`. Offline: `tools/selftest/inusesweep` (21 checks: decision table, head identity, scope, mark table pass/sweep/cap).

**Proof status:** built from code, not yet run in game. ts3fixes compiles (Roslyn, Linux); offline self-check 21/21.

## 4. Evidence in the existing run logs (~/dev/ts3-runs)

- No run carries a census of orphaned holds: the in-use counters of the earlier batch (docs/575, 2679-2698) are printed in only 18 summaries, all 0 except `handsetreset` 2679=11 (6 runs), `autonomyinuseblock` 2693=3 (12 lines) and `npcbusypartner` 2696=9 (6 lines). `deadrefsweep`'s gone-Sim count (2046) is not printed in any summary.
- The invariants probe's `in_use` rows (branch `post/invariants-1204`) have not run yet: 0 rows.
- `gohere end: ... exit TimedOut, ObjectInUse` lines: 50; `seat taken`: 8; `in use by another Sim` counts appear in the household pick summaries (107 lines). None of these name the holder, so they do not tell stale holds from live ones.
- Conclusion: the bug is confirmed from the code; how often it happens in play is unknown until a run with `inusesweeplog` on (fix off for the census).

## 5. Sibling scan results

Run 2026-12-04 over the 220 decompiled EA files that call `AddToUseList` or `SetContainedSim` (semgrep 1 run, ~7 min) and over `mods/`. Full list: `docs/data/inuse-sibling-hits.csv` (file and line in the local decompile, no EA code).

| Rule | Hits | Files | Gameplay / Objects / Store |
|---|---|---|---|
| `inuse-add-no-cleanup-release` | 186 | 128 | 77 / 88 / 21 |
| `inuse-part-no-cleanup-release` | 9 | 8 | 4 / 5 / 0 |

Files with the most hits: ScientificSample, IndustrialOven (5), Subway, MusicalInstrument, HighChairBase (4), SaunaClassic, RabbitHole, ElevatorInterior, Bathtub, BarAdvanced (3).

Confirmed by reading the hit (both covered by `inusesweep`, no own hook):
- `SitHereForEating.Run` (eating at a table): the chair (a second object) goes on the use list before `CarrySystem.PutDownInSlot` walks to the table; only the plain failure / cancel returns release it, with no try/finally (the edible right below has one). A reset or exception during that walk leaves the chair "in use" by a Sim who is elsewhere (the Sim's current Target is the table, which it is not on the use list of yet, so `Sim.DoReset` does not reset it). This is the "Sims wait for a seat nobody is on" shape.
- `Nap.Run` (sofa nap): the second seat part is given to the Sim (`SetContainedSim`) before the walk to the first; the `one.ContainedSim != Actor` return and a reset during the walk leave it set (no use-list entry, so no object reset clears it). `Nap.Cleanup` only clears the sleeping flag.

The other hits are the same shape and were not read one by one; they are leads for targeted fixes if the census (`inusesweeplog`) shows one site dominating.

Our `mods/`: 6 hits, all in `FridgeFf.cs` / `FridgeShare.cs`. They mirror EA's own `Fridge_Have` / `Fridge_EatLeftovers` steps: the created food is carried by the Sim (the sweep counts it busy) and the next step of the cooking chain releases it, and the leftovers container is released through EA's own `mbAddedToUseList` flag, which the hook sets as EA does. No new leak; no change.

## 6. Leads (out of scope here)

- `GoHereWithSituation+GoHereFailureHelper.Callback`: `CreateTeleportInteractionInstance` makes a ReservedTile (`CreateObjectOutOfWorld`, so `tileguard`'s capture does not see it) for a `TeleportMeHere` that `AddNext` may refuse; then nothing destroys the tile. Same shape as the guest teleport in §7.3; not guarded.
- `Terrarium.CreateAndPlaceJigForRelease`: flagged by the tile rule but it is a factory that hands the jig to an `mJig` field cleaned by its interaction; not a leak.
- Use lists of Sims (`o is Sim`) are skipped by the sweep.

## 7. Direct fixes (2026-12-04, second pass; InUseDirect.cs, InUseDirectCore.cs)

All default off, built from code, **not yet run in game**. Scope as `inusesweep`: the base switch covers Sims the player does not control, `hh` household and selected Sims; a Sim of unknown scope counts as household. Counters 6356-6374, `kCounterSlots` 6375. Check `InUseDirectCheck` (`run`: decision table with controls, off BROKEN / on FIXED; `result`), repro `inuse-direct`; offline cases in `tools/selftest/inusesweep` (now 28/28). Swaps are in `docs/data/swap-stack-audit.csv` (stubs; the yielding Run hooks wrap EA's body in try/finally, no exception is caught).

### 7.1 `siteatchair` / `siteatchairhh`: the chair of Sit Here For Eating

`SitHereForEating.Run` (internal, Sims3GameplayObjects) adds the chair to the use list before `CarrySystem.PutDownInSlot` walks to the table and releases it only on its own failure and cancel returns. Run is wrapped: when it ends by any path (also a reset's `ResetException`, which is not caught), each sittable within 5 m of the table that still lists the Sim is released through `RemoveFromUseList`, unless the Sim still refers to it (seated in it, another interaction on it: `IusBusy` with this interaction left out). On the normal path EA has already released it, so nothing changes there.

### 7.2 `napseat` / `napseathh`: the second sofa seat of Nap

`Nap.Run` gives the second seat to the Sim before the walk and clears it on every path but the `one.ContainedSim != Actor` return, the posture-check reset return, and an exception or reset in the walk or nap loop (`Nap.Cleanup` only clears the sleeping flag). Run is wrapped: when it ends, every seat of the Target's seating group that names the Sim, other than the seat it sits in (`SittingPosture.Part`), is cleared with EA's `SetContainedSim(null, Sittable)`.

### 7.3 `tileguard` / `tileguardhh`: ReservedTile jigs around a walk

Rule `tile-jig-local-no-finally` (added to `tools/static/inuse-siblings.semgrep.yml`) over the files that make a ReservedTile: 6 hits. Guarded here: `MedicalEmergencySituation+StartPanic+MedicalEmergencyPanic.Run`, `BuffWretchingRainbows+VomitRainbow.Run` (DoRoute, then Destroy), `BuffNauseous+ThrowUpOutside.Run` (the indoor branch's local tile; `mJig` is destroyed by its Cleanup and is left alone), `VisitSituation+GuestLeftAlone.AddInteractionToTeleportOutside` (the tile goes to a `TeleportMeHere` that `AddAfterCheckingForDuplicates` may refuse). Not guarded: the GoHere teleport and Terrarium (§6). Already safe: `Lot` and `Sim.FindRoutablePointInsideNearFrontDoor` callers (try/finally), EyeOfHorus / BodySculptor (field destroyed in Cleanup), `Terrain.TeleportMeHere` (Cleanup).
While a guarded method runs, `GlobalFunctions.CreateAtGoodLocation("ReservedTile", ...)` results made on the same script task are captured (EA's result is returned unchanged). When the method ends, a captured tile that is still alive and that no queued `TeleportMeHere` of its Sim holds is destroyed. A leaked tile is not saved (`ReservedTile.ExportContent` is false), so the harm lasts for the session: an invisible footprint at that spot.

### 7.4 `resetcleanuplog`: InteractionQueue.OnReset with an empty queue (probe, no behaviour change)

`InteractionQueue.OnReset` gathers the transition, baby/toddler-transition and running-stack interactions into a list, but runs their `Cleanup` only inside `while (mInteractionList.Count > 0 && num < 3)`. With an empty queue they get no Cleanup from OnReset. **Not fixed at the root:** every interaction on the running stack was pushed by `RunInteractionWithoutCleanup`, and `RunInteraction` runs `Cleanup` in its own finally when its task unwinds, so a Cleanup from OnReset would run twice for those (EA's own non-empty path already does that). The transition interaction is set only while a queued head transitions, so the queue is not empty then. The probe (riding on `resetinusefree`'s existing `OnReset` hook, InUseLogic.cs) counts resets whose empty queue strands interactions and logs their types (100 lines), so a game run can show whether a stranded case without its own finally exists. [6370] resets, [6371] stranded interactions, [6372] lines, [6373] errors.

## Fixes from the static check (2026-12-24)

- Use-list holds are released only if the list's `List<T>._version` is unchanged since the mark, with or without a head
  interaction; a change (the Sim let go and took the same object again) marks the hold anew. An unreadable version releases
  nothing. [verified, REA and IL of the game's mscorlib] `_version` is a private int32; Add, Clear and RemoveAt (which
  Remove calls) raise it. That reflection reads it on the game's Mono is not proven without a run.
- The head is compared by `GroupId`, so a continuation is the same interaction.
- **Household (the owner 2026-12-24):** `inusesweephh` stays on for household and unknown-scope Sims, as an EA bug fix.
  It edits a saved use list, but only to remove a hold that EA's own cleanup should have released (docs/1024).
- **Seat and bed holds (parts) are left to EA; this replaces the part release in §3.** [verified] `PartData` stores only
  `mContainedSim`: no taker, time or count. The container's use list does not help: Nap sets its second part
  on its own, and `ReserveSittable` may reserve for another Sim than the one it lists. Counter 6345 stays 0.
  `napseat` (§7.2) is unchanged.
- Open: the busy test looks one parent up only. Not checked in game.

### Review round (2026-12-24, replaces "head is a different one" above)

- [verified, decompiled] 48 `AddToUseList` / `ActorsUsingMe.Add` calls sit behind an already-listed check (DataDisc, stereo
  dance floor, instruments, surfaces on put-down, seats, pools, portals). A later live use of a stale hold then changes
  neither the list nor its version. So a hold is released only when the Sim has **no interaction at all** (nothing
  queued, in transition or running); the head `GroupId` comparison is gone. Guarded adds come from interactions, or from
  postures and build-mode exit, which the posture-chain busy test covers [inferred: each posture's `Container` is the held object].
- `BonehildaCoffin` is skipped: it lists Bonehilda on purpose while she works, with no interaction on the coffin.
- Cost: a stale hold of a Sim that is always doing something stays until a pass finds it idle. How often that is: not measured.

## 8. A Sim on another lot (2026-12-29)

- Seen in the Bridgeport test save: a `Plate` in the played house was in use by Lala Angelista, a played Sim who was at work, 730 m
  away. A scan of all objects found the same hold after the load, after 200 s and after 300 s at ultra speed: `inusesweep` never met
  that Sim idle. The same scan in Isla Paradiso and Sunset Valley (10,400 to 10,900 objects each) found no other hold across lots,
  apart from walking canes, which are out of the world and stay on their Sim's account on purpose.
- EA: `ServingContainer.CanCleanUpOrRecycleTest` is false for every Sim who is not on the list, so nobody else clears that plate.
- Two rules kept the hold. "No interaction at all": Lala always had one. "The list did not change since the mark": the list changed
  several times a day (its version went from 1 to 19 in a little more than one sim-day; who did it was not traced), and each change
  started the 30 minutes again. Both guard against a Sim who took the object again for real, which a Sim on another lot cannot do.
- So when the object stands on a lot and its Sim is on another lot, more than 20 m away (`IusAway`), both rules are skipped. The rest
  stays: marked at an earlier pass, at least `kInUseSweepMinutes` old, nothing of the Sim refers to the object.
- Not covered: a Sim on the same lot that is always busy. That hold still waits for an idle moment.
- Forced (`inuse-sweep`, step `away`, selected Sim busy, object on another lot, list changed after the mark): off `BROKEN`, on
  `FIXED`, 2026-12-29.
- Natural play, same save: in a hand-run session the plate stayed in use for more than one sim-day; with the Sim at work a pass
  released it (orphaned 216 sim-minutes). That build skipped only the first rule; the second was found in this session. Final build,
  300 s at ultra speed in Bridgeport and Sunset Valley: one release, a restaurant combo held for 949 sim-minutes by an idle Sim.
