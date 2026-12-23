# 721: Shared reach memo: EA scans that re-plan unreachable targets (`reachmemofire`, `windowreachmemo` siblings)

2026-12-09. Sibling search for docs/714 (`windowreachmemo`): EA code that runs **sync** route-plan tests against many
targets from an alarm, a repeating loop or a per-object scan, and keeps **no memory** of the targets it could not reach,
so every pass plans them again. Static search over the decompiled gameplay code (ast-grep rules + a one-level caller walk);
player and test logs only as support. Built from code, offline self-check; **not yet run in game**.

## 1. Search

- ast-grep rule: a `foreach` / `for` / `while` whose body calls a planner (`Route.Plan`, `PlanToSlot`, `PlanToPoint*`,
  `RouteToObjectRadius`, `CanRoute*`, `PlanRoute*`, ...): 57 loops in Sims3GameplaySystems / Objects / StoreObjects.
  Most sit in an interaction's own `Run` (one Sim, one walk) and are not the shape.
- One level up: every method that plans, then every `AddAlarm*`, `OneShotFunction`, `GetClosestObject` / `GetObjects`
  predicate and `InteractionDefinition.Test` that reaches one of them.
- Logs (`routefail:` lines of the phase-* test runs, 4,903 files): the lines name the Sim's interaction, not the caller of
  a probe plan, so they cannot rank probe sites. Extinguish / ServingContainer_CleanUp sync failures are rare in those
  runs (no house fires in them); the big same-goal repeats there are mid-walk `Replan` loops of one Sim (not a scan).

## 2. Ranked (cost = scan rate x targets x chance a target is unreachable; ~1.3 ms per failed plan, docs/714)

| # | Site | Trigger | Memory of failures | Estimate | Done |
|---|------|---------|--------------------|----------|------|
| 1 | `Windows.SpreadWindowFire` -> `TestCanBeSetOnFire` -> `PlanRouteToExtinguish` | 5-min alarm per burning window | none | measured 2,794 plans, 3.6 s in one fire (docs/714) | `windowreachmemo(hh)`, now on the shared memo |
| 2 | `ExtinguishBase.RemoveFire` -> `Fire.PlanRouteToExtinguish` | every pass of every extinguish run (household, firefighter, pushed again by the situation) | none: `Fire.StartExtinguishAlarm` is empty | 2-3 plans per unreachable fire per pass; 5-30 fires in a house fire: tens to hundreds of plans, ~0.1-0.5 s per fire event | `reachmemofire(hh)` |
| 3 | `ServingContainer_CleanUp.GetBestObjectToWashDishes` -> `CheckInUseAndRoutable` -> `Sink.CanRouteToSink` / `Dishwasher.CanRouteToDishwasher` | every dish clean-up (room, then whole lot) | none | 2-6 slot plans per clean-up; a geometry-blocked sink is rare, locked rooms are `reachcache`'s (docs/688) | `reachmemodish(hh)` (§6) |
| 4 | `SocialTest.TestHorseWooHoo` -> `GetClosestAvailableBoxStallForWooHoo` | social / autonomy test of a horse pair | none | one radial plan per free box stall per test, but the social is not autonomous (§5): pie menu only | not the shape (§5) |
| 5 | `GhostHunter.VerifyConsistency` -> `IsObjectInValidLocation` | 10-min alarm during the job | self-heals (moves the spirit) | a few plans per 10 min | no |
| - | `Lot.GetRoutableIndoorPositions` (party guests, firefighter small fires) | once per party / emergency | none, but one-shot | a closed room plans every object x fire position | `indoorcap` (CandidateLoops.cs #5) already caps it |
| - | `LotManager.RunStuckCheck`, `CarNpcWithNoDriver`, `PrivateEye` snoop | alarm / loop | random points | not memo-able (no fixed target) | no |

Lead noted on the way (not fixed): `NpcParty.TryGetPositionForSim` with `indoorOnly: true` never ends when no indoor spot
plans (the 10-try budget only resets for `!indoorOnly`); its one EA caller passes `false`, so it is not reachable today.

## 3. Shared memo (`ReachMemo.cs`, `ReachMemoCore.cs`)

One table for every site: key (site, target, router, side), value (the failure EA's plan gave, sim-minute, target
position, stamp). Fresh while: within the site's sim-minutes (30), the target has not moved, the clock did not go back
(another save), and the stamp is the same. The stamp is the lot's portal-cache version
(`Lot.GetObjectCacheVersion<IPortalConnectionObject>()`: EA bumps it in `LotManager.ExitBuildBuyMode`, when a portal
object is placed or moved, and in `Lot.RefreshObjectCacheUsers` on a door lock or room-restriction change), so any build
or buy change on the lot drops the lot's answers, plus the site's own part. A hit hands back a route whose plan result is
the remembered failure; the caller runs EA's failure branch. No teleport, no route change, nothing redirected. Each site
keeps only its listed result types (planner aborts, Sim-blocked spots and the generic failure are never kept).

- `windowreachmemo` / `windowreachmemohh` (docs/714): unchanged rule (only "no destination"), now on the shared table and
  also dropped on a build / buy change.
- `reachmemofire` (NPCs) / `reachmemofirehh` (household and selected Sims), tunings `kReachMemoFire`, `kReachMemoFireHh`,
  `kReachMemoMinutes` (30): `Fire.PlanRouteToExtinguish(Sim)`, key (fire, router, router's level and start room group: `RmGroup`), keeps no
  destination, all points obstructed, no path and a locked portal. Stamp part: the set of fires on the lot (a fire is an
  obstacle for its neighbour's ring), so a fire put out or a new one drops the fire answers. Installed after `reachuse`'s
  hook on the same method (chained), so a hit also skips reachuse's extra plan.
- Counters 8230-8237: [8230] fire plans skipped NPC, [8231] household, [8232] would skip (switch off), [8233] answers
  remembered, [8234] errors, [8235] EA calls, [8236] EA ms, [8237] stale entries dropped (all sites). 8238-8249 spare.
- Self-check: `node tools/selftest/reachmemo/run.ts` (replaces tools/selftest/windowreachmemo).
- Start room group (2026-12-10, after the s2794 puddle soak): the fire key held the router's own room, so a Sim that
  moved between picks (fire reactions run it through the house) made a new key each time, as the puddle key did. Now
  `RmGroup` (ReachMemo.cs, shared with the dish and puddle keys): the smallest room id of the rooms linked to the router's
  room by `World.GetConnectedRooms` on its own lot (`ReachMemoCore.RoomGroup` / `StartGroup`), cached per lot and
  portal-cache version; the room alone off a lot or while any door of the lot is locked. Rooms of one group reach the same
  goals (Fire scripts set no footprint, so a fire splits no group). Self-check cases added. Not yet run in game.

## 4. Proof status

- Built (Roslyn on Linux, against the game DLLs), offline self-check 74/74, fix-repro-check, swap-stack-audit,
  check-live-map, tuned-gate-check clean.
- Case check (decompiled): `Fire.Extinguish`'s Test never checks reach; `ExtinguishBase.Run` plans its target, then
  `RemoveFire` plans every fire of the lot closest first; `Fire.PlanRouteToExtinguish` plans only inside the fire's room,
  so a room with no door fails every time; `Fire.StartExtinguishAlarm` does nothing. Household Sims retry through
  autonomy (the Test passes) and pushes; an NPC firefighter retries up to `kNumAttemptsBeforeFirefighterLeaves` (6) rounds
  of Extinguish + RouteCloseToFire, then leaves. reachuse adds a plan per failed fire, so the repro turns reachuse,
  fireclip, reachdoor and reachprop off in every phase.
- Forced repro `reachmemo-fire` (tools/harness/repros.json; package built `--on kReachMemoFireHh`): a closed 2x2 room
  with no door (build_layout, every wall edge checked) and a stereo, set on fire with start_room_fire; an outdoor fire;
  three Extinguish pushes per phase; phases off, on, on, off in one firing.
  - s2600 VOID: make_household needs 2-8 humans.
  - s2601 (Sunset Valley, CI asi ci-47492466162): walls built (build_layout passed) and the room's 4 tiles burned in every
    phase, but the household stood on another lot, and ReachMemoCheck read the Sim's current lot, so the gate said NO CASE
    and the on phases saw no room fire (EA calls 15 / 10, nothing kept, outdoor fire put out, errors 0). **Off case
    shown, by accident:** in the last off phase the outdoor fire spread into a house on the lot where the Sims stood
    (3 fires inside). The household then re-planned those fires 228 times in about 30 s: 23,835 ms of planning, 217
    of the calls a memo hit would have answered, every routefail line `Extinguish ... FailedBecauseNoDestinationSpecified`
    (435 lines). Errors 0 in every phase.
  - s2602 VOID at the hard gate (`ReachMemoCheck gatex`): `Lot.GetObjects<Fire>()` gave no fire 3 s after lighting; the
    gate now counts the world's fires on the lot and waits 20 s.
  - s2603 VOID at the hard gate: the room fires were seen, but no household Sim stood on the home lot.
    start_room_fire's `outside: true` stands them 1.5 m in front of the mailbox, which is off the lot; that also explains
    s2601.
  - s2604 VOID at the gate: no fire left anywhere 23 s after the relight. The Sims had been placed on the lot after the
    relight; now they are placed before it, and a `start_room_fire status` step logs the fires right before the gate.
  - s2605 (PASS as a report, all gates CASE: 4 room fires, probe `FailedBecauseNoDestinationSpecified`, phases
    off, on, on, off). Per phase (EA calls / planner ms / memo hits):

    | phase | EA calls | ms | memo hits | would | stale | outdoor fire put out | errors |
    |---|---|---|---|---|---|---|---|
    | off | 50 | 4,490 | 0 | 38 | 1 | yes | 0 |
    | on | 18 | 2,738 | 224 | 0 | 2 | yes | 0 |
    | on | 28 | 2,642 | 58 | 0 | 7 | yes | 0 |
    | off | 16 | 1,100 | 0 | 6 | 0 | yes | 0 |

    Off total 66 calls / 5,590 ms; on total 46 calls / 5,380 ms. The memo answered 282 calls and the reachable fire
    was put out every time, with 0 errors. But calls and ms are not clearly down: the two off phases differ threefold
    (50 vs 16 calls), and the on phases still planned after each fire-set change. Fires burn out (4 -> 1-3), and each
    change makes the lot's fire answers stale (9 dropped). On the first on phase the Sims also retried about five
    times as often (242 attempts against 50), because a memo answer comes back at once.
  - Stamp change after s2605: a place answer (no destination, all points obstructed: the ring inside the fire's own
    room) is dropped only when a fire of that same room starts or ends. A path answer (no path, locked portal) is still
    dropped when any fire of the lot changes, because a fire elsewhere may stand in a corridor. Both are dropped on the
    portal-cache version (build / buy, locks, room restrictions) and when the fire moves or is gone.
  - s2606 (one load, same setup, phases off/on x3, gate CASE in every phase, probe `FailedBecauseNoDestinationSpecified`):

    | cycle | off calls / ms | on calls / ms | on memo hits | outdoor fire put out | errors |
    |---|---|---|---|---|---|
    | 1 | 16 / 1,689 | 17 / 1,487 | 3 | yes / yes | 0 |
    | 2 | 109 / 9,331 | 13 / 1,440 | 12 | yes / yes | 0 |
    | 3 | 80 / 5,971 | 39 / 2,547 | 136 | yes / yes | 0 |
    | **median** | **80 / 5,971** | **17 / 1,487** | | | |

    Medians: EA plan calls -79 %, planner ms -75 %. Every reachable fire was put out, and errors were 0 in every phase.
  - **reachmemofirehh: PROVEN in game** (s2606). reachmemofire (NPCs) runs the same hook behind the other switch and was not
    exercised by this repro (household Sims only).

## 5. Leads 3 and 4 checked (2026-12-09, decompiled)

- **Lead 3, dish clean-up sink pick: the shape holds.** `ServingContainer_CleanUp.Run` ends every dish trip with
  `GetBestObjectToWashDishes`: `GlobalFunctions.GetClosestObject` over `Lot.GetObjects<Sink>()`, then `<Dishwasher>`,
  then `<FutureFoodSynthesizer>`, first for the Sim's room, then (nothing found) for the whole lot. Its validity test
  `CheckInUseAndRoutable` runs for every candidate before the distance compare, and calls `Sink.CanRouteToSink` (one
  `PlanToSlot` to `RoutingSlot_0`, `RoutingSlot_1` for children; `SinkCounter` overrides it with the counter's surface slot
  plan) and `Dishwasher.CanRouteToDishwasher` (one `PlanToSlot`). Plans per pass: every sink and dishwasher in the Sim's
  room, plus every one on the lot when none in the room is reachable (room ones twice). The clean-up's Test only counts
  sinks / dishwashers on the lot (`CheckSink`: not broken, not charred), never reach, so with no reachable one the Sim
  plays the route failure, puts the dishes down dirty (`Food.PutHeldObjectDownOnCounterTableOrFloor`), and the next
  clean-up (autonomy, the player, the next meal) plans them all again. sinkfree (`SinkFree.cs`, on by default) calls
  `CanRouteToSink` once more per kitchen sink in its own pick. `BarTray.CleanUp`'s sink pick has no route test.
- **Lead 4, horse box stall scan: not the shape, skipped.** The only stall scan that plans is
  `SocialTest.GetClosestAvailableBoxStallForWooHoo` (one `PlanToPointRadialRange` per free stall, routed by the target
  horse). It is the ProcTest of the `HorseWooHoo` social ("Try for Foal"), whose social data says `auto="False"
  udo="True"`: not autonomous, so it runs only when the player opens a horse's pie menu (and once in `OnHorseWooHoo`),
  not every autonomy pass. The horse sleep pick (`Sim.AutonomousPutHorseIntoBoxStall.GetBoxStallForHorse`) and `AddHorse` scan stalls
  with no plan; `BoxStall`'s own route loops plan one stall (a 5-try loop with push-aside, a 3-try wander), not a scan.

## 6. `reachmemodish` / `reachmemodishhh` (`ReachMemoDish.cs`)

- Tunings `kReachMemoDish`, `kReachMemoDishHh` (default off), `kReachMemoMinutes` (30, shared). `reachmemodish` covers
  NPCs; `reachmemodishhh` household and selected Sims and works only with `reachmemodish` on
  (`ReachMemoCore.DecideGated`). Hooks installed only when `reachmemodish` is on at load: `Sink.CanRouteToSink`,
  `SinkCounter.CanRouteToSink`, `Dishwasher.CanRouteToDishwasher` (all three probes, so EA's pick and sinkfree's both use it).
- Key (probe kind, sink or dishwasher, Sim, Sim's level and start room group: `RmGroup`, §3; the first version held the
  Sim's room, the miss the s2794 puddle soak showed: a clean-up starts wherever the meal was eaten). Kept: no destination, no path, locked portal
  (`kMaskDish`). Not kept: all points obstructed (a dish, toy or laundry dropped in live mode in front of the sink moves no
  portal-cache version, so that answer could outlive its blocker), Sim-blocked spots, aborts, the generic failure.
- Dropped: lot portal-cache version change (build / buy exit, a door placed or moved, a door lock or room restriction
  changed), the object moved or gone (a new one has a new id), another room group or level of the Sim (another key), 30 sim-min.
- A hit returns false (EA's own answer when the probe's plan fails) without planning; the trip itself
  (`Sink.WashDishes`, `UseDishwasher` routes) is untouched; nothing is moved or redirected. A player's order runs as EA's:
  the probe answer is the one EA's plan gave within the last 30 sim-min with nothing on the lot changed.
- The result type comes from the plan funnel: the probe registers its Sim, and `RouteBackoffHook.PlanHook` reports the
  final result of that Sim's plan (`RmdNote`); an answer is kept only when the probe made exactly one plan (a plan can
  yield, so probes are per Sim).
- Counters 8240-8247: skipped NPC, skipped household, would skip (switch off), remembered, errors, EA probes planned, EA
  ms, failed probes not kept; stale entries in 8237 with the other sites.
- Known effect to watch (as s2605 for fires): a failure that comes back at once can make the Sim retry sooner; the dish
  is put down dirty as before.
- Forced repro `reachmemo-dish` (package `--on kReachMemoDish`): a closed doorless 2x2 room with one pedestal sink, a
  group meal outdoors, hard gate `ReachMemoDishCheck gatex` (one sink, no dishwasher, Sim outdoors, EA-equal `PlanToSlot`
  fails), phases off, on, off, on with 5 pushed clean-ups each; plans per pass = EA probes / 5 (expected off 1 per pass,
  on 1 for the whole phase). sinkfree off in every phase.
- Proof status: built (Roslyn on Linux against the game DLLs), offline self-check `tools/selftest/reachmemo` 109/109;
  **not yet run in game**.

## 7. `reachmemopuddle` / `reachmemopuddlehh` (`ReachMemoPuddle.cs`, 2026-12-10, `post/memosiblings-1209`)

**Not imported (v0.3.5 import, 2026-12-12):** `ReachMemoPuddle.cs` and its repro `reachmemo-puddle*` are left out of this repo until the puddle memo is proven in game (the PR marks it NOT PROVEN). Only the dish part (§5-6) of #1025 is imported; the shared memo (`ReachMemo.cs`, with `reachmemofire`, default off) is its dependency.

- Log lead (IP soaks s2781-s2784, Collins): `routefail: ... AutonomousSplashInPuddle target Sim, Plan async FailedBecauseNoDestinationSpecified`
  82+ times per run (Cristobel 24, Rosemarie 21, Omar 17, Christopher 12, Martina 8); every goal 928.1-929.1,61.0,1208.8-1209.8,
  level 2 room 12; the strand line says only room 9 connects (s2783 L2554).
- EA [verified, decompiled `Sim+AutonomousSplashInPuddle`]: Test asks only `World.HasAnyValidRainPuddlesOnLot`; Run sorts the lot's
  valid outdoor puddles by distance and plans a sync `PlanToPoint` to the nearest three until one works, else returns false. No
  memory: every autonomous pick plans the same unreachable puddles again.
- Fix: Run registers its Sim; `RouteBackoffHook.PlanHook` reports each plan's goal and final result (`RmpNote`). Both plan
  paths reach it: the "Plan async" lines are native jobs started from the same `PlanHook`, which returns their result. After Run,
  each plan's goal is matched to the lot's puddle within 1 m, and each puddle whose plan failed with no destination, no path or a
  locked portal (`kMaskPuddle`) is kept per (lot, puddle point rounded to 0.5 m, Sim, level, start room group) for
  `kReachMemoMinutes`. The room group is the smallest room id of the rooms linked to the Sim's room by `World.GetConnectedRooms`
  (`RmGroup`, shared with the fire and dish keys, §3); off a lot or while any door of the lot is locked it is the room alone.
  The autonomy test answers false (EA's own "nothing to splash in") when each puddle Run could plan is remembered for that Sim:
  the three valid puddles nearest the Sim, ties kept (`ReachMemoCore.PicksRemembered`). One not yet planned keeps EA's answer.
  Dropped as the shared memo's entries (portal-cache version, another level or room group = another key, age). Only the
  autonomous pick changes; the splash interaction is untouched. Not kept: all points obstructed.
- s2794 soak (on): 18 answers stored, 0 tests refused. Two causes in the first version: the key held the Sim's room, and the
  Collins Sims tried the same three roof puddles from rooms 3, 4, 7 and 11 (a new key each pick); and the test asked for every
  valid puddle of the lot, while Run only ever plans the nearest three. Both fixed above.
- `reachmemopuddle`: NPCs; `reachmemopuddlehh`: household and selected Sims, only with `reachmemopuddle` on (`DecideGated`). The
  logged case is a household (needs both). Hooks (`Run` stub `RunOrig`, `Definition.Test` stub `TestOrig`) installed only when
  `reachmemopuddle` is on at load. Counters 8756-8760: refused NPC, refused household, would (off), remembered, errors.
- Check: `ReachMemoPuddleCheck result|lot`; self-check `tools/selftest/reachmemo` (mask, PicksRemembered, RoomGroup). Repro `reachmemo-puddle`
  (natural, Collins IP soak; a forced one needs rain). Open: why a rain puddle forms in room 12 (level 2, `outdoorsOnly` passes:
  a roofless deck or balcony?), and MopPuddle on the stairs side (`DestinationPortalLocked`, the portal-lock lead) is not this site.
- Proof status: built from code (Roslyn on Linux against the game DLLs), offline self-check; **not yet run in game**.
- Forced repro (2026-12-21): `reachmemo-puddle-force`, queue `tools/harness/queues/force-pr1025-1221.json` (package `--on kReachMemoPuddle`).
  A boxed townie: off (would 8758), on (refused NPC 8756). Then his household is made the active one (`switch_household @of`), so
  the same Sim is a household Sim: hh off (would), hh on (refused household 8757). `ReachMemoPuddleCheck result` now logs one
  `reachmemopuddle result (switch on|off): ...` line; errors 8760. Built from code, not yet run in game.
