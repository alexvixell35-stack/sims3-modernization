# docs/892: NPC lot travel route failures, and Lot.PlanRouteIntoLot's per-lot entry cache (intolotcache)

2026-12-11. Offline: no game run. Built from code and run logs, **not yet run in game**. Switches `intolotcache` /
`intolotcachehh`, both off. Counters 6948-6957.

## 1. Breakdown of the trouble-rank #3 and #4 failures

Input: the 1,303 deduplicated `ts3native-full.log` of the phase and spool runs (2026-11-15 to 12-11) and one player log.
Lines: `routefail job:` of `GoHome`, `VisitCommunityLot`, `GoToLot`, `VisitLot` and `FollowerMeetUpAtPoint`: 107,658
(the rank note's 67,255 + 40,580). Unseen lines are capped at 30 a minute by ts3native (`RfLineOk`), so unseen counts are
lower bounds; seen-NPC lines are complete. [measured]

- By result: NoPath (16) 66,356, NoDestinationSpecified (10) 24,236, PortalLocked (18) 16,733, other 333.
- By scope: unseen 80,809, seen NPC 26,849.
- Wall time: 2,871 s in all; 1,778 s of it in plans our own UnseenFallback cut at its deadline (each ~250 ms), 1,093 s
  uncut (NoPath plans 5-30 ms each, NoDestinationSpecified 0 ms).
- Per Sim and target (one run): median 1, p90 4-7; 11,925 lines come from Sim-runs with 20 or more failures.
- Destination kind: NPC job lines carry no goal. The kind follows from the fixed order of EA's calls (§2) and the per-route
  job sequence: a seen NPC's `GoHome` route that fails once and then stops (7,105 routes, 3,018 Sims) failed its first plan,
  the lot's cached entry point, and the next plan (mailbox ring) succeeded. The player log's Kelvin Burnette shows the
  whole ten-plan cascade per try: entry point 16, mailbox 10, lot entry points 16, lot core 16, the same four again with
  `RouteMetaType.GoHome`, then `PlanToLot` 16 and `PlanToLot` with water 16.

Top sub-causes (lines / Sim-runs):

| # | Sub-cause | Lines | Sim-runs | Owner / status |
|---|---|---|---|---|
| 1 | `GoHome`: first plan of `Lot.PlanRouteIntoLot` (the lot's cached entry point) NoPath, a later plan succeeds; under 5 per Sim-run | 16,426 | 10,492 | **this doc** (the cache, §2); the plan itself is EA's |
| 2 | `GoHome` to an unreachable home, repeated (5+ per Sim-run, 10 plans per try) | 13,722 | 1,379 | strand family; nopathmemo mode 2; autonomyfailcooldown (shipped) |
| 3 | `VisitCommunityLot`: front-door ring (`Lot.RouteToDoor`, 0-1.5 m, 110° cone) NoPath, then `PlanToLotEx` | 11,589 | 7,417 | EA's cascade; no code bug found (geometry) |
| 4 | `VisitLot`: mailbox route with no plan run anyway (result 10) | 8,137 | 6,717 | mailroute (post/rworld-1204, built) |
| 5 | `GoToLot` PortalLocked, repeated | 7,299 | 700 | lockvisit (post/rworld-1204, built); npcspawnprobe (apartments) |

Also: NoDestinationSpecified of the mailbox ring and of `AddLotEntryPointDestinations` inside the cascades (~10,000 lines,
0 ms, the next plan answers); UnseenFallback cuts (`16c`, ~6,000 lines, 62% of the wall time, ours).

## 2. The EA bug: one entry point per lot, decided by one Sim [verified decompiled Lot.cs]

`Lot.PlanRouteIntoLot(Route, bool planToLotAsFallback, Sim actor)` is the first call of `GoHome.Run` (twice per try),
`VisitLot.Run` (apartment home), `Lot.RouteToFrontDoorOrMailbox` (apartment visitors) and others. It keeps one point per
lot: `mBestRouteIntoLotLocation` with `BestRouteIntoLotLocationValidated`.

- Cached path: when validated with a point, plan to 1-3 m of it (room of the point), return on success.
- First call (not validated): set the flag, then pick the point: apartment lots (`HasVirtualResidentialSlots`) a portal
  between a public and a private room that **this actor** may pass (`IsAllowedThrough(.., actor)`), else an elevator door;
  houses the inside routing slot of `FindFrontDoor()`. Plan to it; **on this Sim's failure the point is reset to Invalid
  and the flag stays set**.
- Then the mailbox ring (`PlanToMailbox`), then `PlanToLotEx` (lot entry points, then the lot core).

EA clears the flag only at build/buy exit (`LotManager`, together with `FrontDoorCalculatedValidated` and
`FrontDoorOverrideValidated`) and at lot import. Two defects follow:

- **A, stale after a front-door change.** `Lot.SetFrontDoor` (the live "Set as Front Door" interactions in `Door.cs`,
  `ElectronicGate.UpdateGateState`, `GetFrontDoor`'s recalculation) changes the lot's door and clears the front-door flags,
  not the entry cache. Every Sim keeps going to the old door's inside slot until the next build/buy.
- **B, erased by one Sim.** The first Sim to plan into a lot decides for every Sim. A stranded start, a door locked to that
  Sim, a plan cut by our own deadlines (UnseenFallback cuts report NoPath; `16c` is 2,645 GoHome tries) leave the lot
  "decided, no entry": every later Sim goes to the mailbox ring first and ends outside, until build/buy (the flag is saved,
  docs/500). `lotentrypet` (docs/500) re-opens the cache only when the deciding Sim was a pet or horse.

Our run lines cannot say which lots are in which state (the cache is not logged); the counters below count it in play.

## 3. Fix (IntoLotCache.cs, IntoLotCacheCore.cs)

- **A**: a hook on `Lot.SetFrontDoor` (installed only when `kIntoLotCache` is True at load, from `ApplyTuned`) reads the
  stored calculated and override door ids before and after EA's body; when one changed and the cache is validated, it
  clears `BestRouteIntoLotLocationValidated`, as EA's build/buy exit does. A `SetFrontDoor` that runs inside the same lot's
  `PlanRouteIntoLot` (its own `FindFrontDoor` storing the door it is about to use) is left alone.
- **B**: in lotentrypet's existing `PlanRouteIntoLot` hook (`E500LotEntryHook`, no new swap of that method): a human's call
  that validated the cache and left no point is recorded (lot, sim-minute). A later call, at least
  `IntoLotCacheCore.kRetryMinutes` (60, ours) after, clears the flag before EA runs, so that Sim decides again with EA's own
  selection, permissions and plans. A stranded Sim calling `GoHome` again and again costs at most one extra plan per lot
  per sim-hour.
- Household: the player's household lot needs `intolotcachehh`, which acts only with `intolotcache`.
- Rules: no route, goal, lock or order is changed by our code; EA's own code runs the same calls. No teleport, no clipping.

Counters: [6948] stale entries cleared after a front-door change, [6949] erased entries recorded, [6950] re-opened after
the wait, [6951] of those decided with a point by the re-opening call, [6952] household lots without the hh switch,
[6953] errors, [6954] lines logged (200 cap), [6955] would act (base switch off at runtime); 6956-6957 spare. Log lines
`intolotcache: <lot>: ...`.

## 4. Pre-mortem

- *Re-opening costs plans on a lot whose entry no Sim can reach.* Bounded: one validation plan per lot per 60 sim-min,
  against EA's one plan per call on a lot whose point is cached; selftest scenario "bounded" (60 calls in 10 h: at most
  11 plans).
- *A Sim lands inside instead of at the mailbox.* That is EA's intended destination (the first branch of its method); the
  route is EA's, door permissions are EA's.
- *SetFrontDoor churn.* `GetFrontDoor` stores the door it recalculates; the hook clears only when the stored id changed,
  so recalculating the same door keeps the cache (selftest "samedoor").
- *Re-entry.* `FindFrontDoor` inside `PlanRouteIntoLot` may call `SetFrontDoor`: skipped by the plan-lot mark (selftest
  "ownplan"); the mark is cleared in a `finally`.
- *Swap stacking.* `PlanRouteIntoLot` already has two swaps (petarrivepoint, lotentrypet/horselotentry); B adds no swap.
  `SetFrontDoor` had none. Neither path yields.
- *World change.* The recorded lots are cleared at world quit; a sim clock that went back (load) re-opens at once.
- *Household.* Without `intolotcachehh` the household lot keeps EA's state (selftest).

## 5. Static review

- Lot.cs ~9006-9205 read for both paths (apartment portal / elevator, house front door); flag set at the top of the
  first-call branch, point reset after a failed plan at ~9159 (apartment) and ~9180 (house), flag reset only at ~8733
  (import) and LotManager ~1501 (build/buy exit). `SetFrontDoor` ~6743 and its callers (Door.cs 469/510/1743/1781/1820,
  ElectronicGate.cs 237/239, `GetFrontDoor` ~6956).
- Fields: `BestRouteIntoLotLocationValidated` public; `mBestRouteIntoLotLocation` private, read by reflection
  (`sE5LotSpot`, already used by lotentrypet / horselotentry). `World.GetLotFrontDoor` returns the stored ids.
- Siblings: `tools/static/shared-cache-actor-erase.astgrep.yml` over all decompiled code and mods/: 2 hits, both in
  `Lot.PlanRouteIntoLot` (the two paths above, both covered). `Lot.GetFrontDoor`'s uncached "no door" is frontdoornull's
  (docs/698).
- Offline: `node tools/selftest/intolotcache/run.ts` (core rules + a model of the cache: EA shows both defects, the fix
  passes, four hand mutants fail: clear-at-once, never-retry, clear-on-any-SetFrontDoor, ignore-own-plan).

## 6. Proof status and test

Built from code and run logs, not yet run in game. Held soak job `ilc1211on` (spool-hold): Sunset Valley natural play
with a package built `--on kIntoLotCache`; expect counters 6949/6950 in natural play and 6948 only after a front-door
change. An off/on forced repro (set another front door on a townie lot in live mode, then send its resident home; or a
stranded first GoHome) is listed in `tools/harness/fix-repro-check.ts` as a later step.
