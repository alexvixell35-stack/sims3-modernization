# 893: unseen NPC lot trips end after one failed plan (`unseenskipwalk`); NPC clip grace 1 s (`npcclipgrace`)

2026-12-11, branch `fix/unseenskip-1211`. Both switches default off, NPCs only, **built from code, not yet run in game**.
Two rule changes the player approved on 2026-12-11: an NPC nobody can see may arrive on an unseen lot without the
walk, also after a single failed plan; and the shared clip grace is about 1 s for NPCs (household stays at 2-3 s).
Household and selected Sims are in neither.

## 1. Evidence (offline, logs of 1,303 runs, 2026-11-15..12-11)

- NPC lot travel is rows 3 and 4 of the 12-11 trouble ranking: `GoHome` 40,580 failed route jobs (NoPath 32,752),
  `VisitCommunityLot` / `GoToLot` / `VisitLot` / `FollowerMeetUpAtPoint` 67,255. About 108,000 together, about 80,000
  of them for Sims the scope line calls unseen. 60% of the GoHome Sims also fail other routes (a stranded start).
- About 1,800 s of those plans are ones our own unseen deadline cut at ~250 ms: the search ran to the deadline, was
  thrown away, and EA's Run planned the next step of its cascade.
- EA's cascades [verified, decompiled]: `GoHome.Run` plans up to 5 times (`TryPlanToPostBox`, `Lot.PlanRouteIntoLot`
  twice, `Lot.PlanToLot` twice, the last with water planning and the route-fail animation); `VisitCommunityLot.Run`
  plans `RouteToFrontDoor`, then `PlanToLotEx`, then one route per shell; `VisitLot.Run` `RouteToMailbox`, then
  `PlanToLotEx`; `GoToLot.Run` `RouteToFrontDoorOrMailbox`, then `PlanToLotEx`; `GoToCommunityLot.Run` `PlanToLotEx`.
  A run that fails leaves the Sim where it stood, and autonomy picks the trip again.

## 2. `unseenskipwalk`

### What exists (reused, not duplicated)

| Piece | What it does | What it leaves |
|---|---|---|
| Trip shortcuts `gohome`, `visit`, `visitlot`, `gotolot`, `gotocommunity` (Fixes.cs, on) | place an unseen townie on the lot **before** EA's Run plans | trips their gates turn down (near the lot, loop guard, no spot at that moment, shortcut switch off, mod subclass Runs) run EA's full cascade |
| `unseenfbteleport` (UnseenFallback.cs `UfTeleport`, on) | after a **cut** own-task plan: place at the plan's goal, plan again | only cut plans; refuses when the goal is not point-routable or closed (a door, a mailbox spot in use) |
| `backoff` (RouteBackoff.cs, on) | the same Sim and goal cell fail at once for 30 sim-min after a NoPath | the next step of the cascade has another goal cell and is planned in full |
| `SafeSpot`, `PlaceSim`, `UfWhy`, `TownieUnseen`, `UfLotSeen`, `FarFromViewers`, `UfGoalUnseen`, `UfOutdoorGround`, `BelowGroundOutdoors`, `HouseboatOk` | spot search, move, the unseen tests | - |

`strandrefail`, `nopathmemo`, `replanasyncnpc` / `boattripasync` and `houseboatlegcut` are on fork branches that are not
on upstream/main (post/townierefail-1210, post/replanasync-1210, fix/hblegcut-1211); this branch calls none of them and
touches none of their lines. `strandrefail` handles a start no goal can be reached from; this fix does not need to know
why the plan failed.

### The fix

At the end of `RouteBackoffHook.PlanHook` (the existing hook of `ScriptCore.Route.Plan`; no new swap), when the tuning
`kUnseenSkipWalk` was True at load (`ApplyUnseenSkipWalk`, called from `ApplyTuned`; default off arms nothing) and the
plan failed (any failure type, a cut one too):

1. `UswPlace`: the follower is a Sim, **not** a household or selected Sim (`IsPlayerSim` first; unknown scope counts as
   household), the switch is on, the plan runs in the Sim's own task, the Sim's running interaction is `GoHome`,
   `VisitLot`, `VisitCommunityLot`, `GoToLot` or `GoToCommunityLot` (subclasses too) with a lot as target.
   `UnseenSkipWalkCore.Decide` then needs all of:
   - `UfWhy(sim) == 0` (the ufplan "unseen" code; 3 household, 4 active lot, 5/6 on screen or near viewers, 7 held, 8-10
     and -1 all keep EA's failed plan) and `TownieUnseen` (standing, on foot, not in a tomb or hidden room);
   - a human child or older carrying nobody, no followers (`SimFollowers` / `Followers`, `mFollowers` by reflection;
     unreadable = refused), and for GoHome no pets in the household (EA adds the horse after the plan);
   - an ordinary lot: not the world lot, the active household's lot, a moving houseboat, a lot with apartment shells, a
     resort or a diving lot; the Sim not already on it; the failed plan's goal on it or within 64 m of its position;
   - the lot unseen: not the camera's lot (`UfLotSeen`), its position `FarFromViewers`;
   - no placement of this Sim by this fix in the last 10 sim-minutes (the trip shortcuts' loop rule).
2. The spot: `SafeSpot(sim, lot, lot.EntryPoint(), ...)`, the trip shortcuts' search: EA's `FindGoodLocation` for the
   Sim's footprint (so not on a Sim or an object), on the lot, passing EA's `Sim.IsPointInLotSafelyRoutable`. Then
   `UnseenSkipWalkCore.Spot`: the case is asked again in full (the search may yield), and the spot must be outdoor ground
   (`UfOutdoorGround`: room 0 at terrain height, so never a room: no locked room, no crib's room, no deck or roof), not
   in a pool or under the ground, not a tomb or hidden room, with no other Sim within 0.75 m, and itself out of view
   (`UfGoalUnseen`).
3. `PlaceSim` (the shortcuts' move: `DisableDynamicFootprint`, `SetPosition`, `SetForward`, the `moved` record).
4. `UswReplan`: the same `Route` is planned once more from the new position, as `UfTeleport` does (`PlanBackoff` with
   the unseen mark; backoff's entry for this Sim and goal is dropped first, it was learned from the old start). The
   route-fail log and the watchdog's plan memo get this result too.

EA's Run then goes on **through its own code** with that answer:

| Interaction | Plan from the lot succeeds | Plan from the lot fails |
|---|---|---|
| `GoHome` | EA walks the few metres, `NumSuccess++`, commodity updates | `DoRouteWithFollowers` false, then EA's own `|| Actor.LotCurrent == Target` takes the success branch |
| `VisitCommunityLot` | EA's success tail (venue autonomy, grouping) | EA's next step `PlanToLotEx` starts on the lot |
| `VisitLot` | EA goes on to host check, doorbell, greeting | EA's `PlanToLotEx` on the lot; else EA's `FailedToStart` |
| `GoToLot`, `GoToCommunityLot` | `RemoveGoHomeInteractions`, true | EA's `PlanToLotEx` on the lot / EA's false, with `LotCurrent == Target` handled by EA |

No interaction state is written by the fix: no `NumSuccess`, no exit reasons, no situation calls. The lead-in of each
Run (carpool wait, `VisitSituation.OnSimLeavingLot`, group removal, outfits) has already run when the first plan fails.

Not built: an arrival "out of the world" (`GoToVirtualHome` already fades unseen homeless townies before any plan,
`virtualhome`, on), and a placement when no spot is found (EA's failed plan stands, counter 6975).

### Where the result differs from EA, and why that is acceptable

- EA: the plan fails, the Run fails or tries its next plan, the Sim stays where it was. Here the Sim stands on the lot
  it wanted to reach. The player approved exactly this for Sims and lots nobody can see; a walk that cannot be planned
  cannot be shown either.
- No travel time: the Sim arrives when its first plan fails, not after a walk or drive (as with the trip shortcuts).
- The Sim arrives at a spot near the lot's entry point, not at EA's mailbox / door goal; when the plan from there
  succeeds EA walks it to its own goal.
- A stranded Sim (boxed in, on a lane end) leaves its spot without EA's stuck check. That check would reset it and send
  it home later; nothing else of its state is touched.
- Seen Sims, seen lots, household and selected Sims: byte-for-byte EA (the pass returns before any counter).

### Pre-mortem

| # | What could go wrong | Guard |
|---|---|---|
| 1 | A household or selected Sim is moved | `IsPlayerSim` is the first test (true on null, destroyed, selectable, selected, active household, any exception); asked again after the spot search; mutant "household goes" |
| 2 | The player sees a Sim vanish or appear | `UfWhy == 0`, `TownieUnseen`, `UfLotSeen`, `FarFromViewers(lot)`, `UfGoalUnseen(spot)`; all asked right before the move |
| 3 | Lands on a Sim, in a pool, a crib, a locked room | `FindGoodLocation` footprint test; outdoor ground only; pool / below ground test (not behind the `safespotpool` switch); 0.75 m Sim test |
| 4 | Lands where it cannot walk on | `SafeSpot` keeps only spots passing EA's `IsPointInLotSafelyRoutable` |
| 5 | A plan that is not the trip is taken (carpool, outfit, a route after arrival) | own task, the Sim off the lot, the goal on the lot or within 64 m; routes after arrival run on the lot |
| 6 | Followers left behind | any follower = EA; GoHome pet households = EA |
| 7 | Placement loop (autonomy re-picks, EA sends the Sim away again) | 10 sim-min per Sim |
| 8 | The second plan is answered from a memo of the old start | `PlanBackoff` directly (below `iafailmemo`, `reachcache`, the no-retry window), backoff entry removed |
| 9 | Mono's 63-frame limit under the plan (issue #92) | the plan from the spot is called from `UswReplan`: the same depth as a normal plan (`PlanHook > UfPlan > PlanBackoff`) |
| 10 | A reset during our plan | no catch around the plan; `ResetException` rethrown in `UswPlace` |
| 11 | An exception in the decision | caught, counted (6977), logged, EA's failed plan returned |
| 12 | Cost on every failed plan | one static bool when off; when armed: `IsPlayerSim`, a switch read and three type tests before anything else |
| 13 | A clouded (paged-out) lot as destination | same as the trip shortcuts today; the fork's teleport gate (c8ec798cf) is not on upstream/main. Lead: route `PlaceSim` through it when it lands |
| 14 | A/B arm cannot turn it off | the switch is read per failed plan; `earlyfix unseenskipwalk:false` on a package built `--on kUnseenSkipWalk` |

### Static review

- `GoHome.Run`, `VisitCommunityLot.Run`, `VisitLot.Run`, `GoToLot.Run`, `GoToCommunityLot.Run` read with ilspycmd
  output: the branches in the table above are EA's lines; the lead-ins run before the first plan.
- `Lot.PlanToLot(Ex)`, `PlanRouteIntoLot`, `RouteToFrontDoor`, `RouteToMailbox` plan through `Route.Plan` (kind 0):
  the pass sees them; `Replan` / `PlanFromPoint` (kinds 1-3) are not touched.
- A second `Plan` on the same `Route` after `PlaceSim` is what `UfTeleport` has done since docs/202; the native route
  reads the follower's position at plan time.
- `tools/tuned-gate-check`: the install is called from `ApplyTuned`. No swap, so no swap-stack row and no hook site.
- Not yet shown by a run: how many of the 80,000 the gates let through (pets, followers, shells and seen lots stay
  EA's), and the cost of `SafeSpot` at the failure point (its verdicts are cached per lot).

## 3. `npcclipgrace`

The shared grace lives in `HhShared.cs` (`HhGraceMin` / `HhGraceMs`, tunable `kClipGraceMinutes` 2.5 sim-min) with its
rule in `HhSharedCore`. One branch was added there: `HhGraceMin(Sim who)` / `HhGraceMs(Sim who)` answer
`HhSharedCore.GraceFor`: with `npcclipgrace` on and `who` an NPC (`!IsPlayerSim`), `kNpcClipGraceMinutes` (1 sim-min,
about 1 s at normal speed); for a household, selected, unknown-scope or null Sim, and for everyone with the switch off,
the shared grace. The NPC value can only shorten the wait (a larger, negative or NaN value answers the shared grace).

Every waiter on upstream/main now passes its Sim: clipwait (2 sites), petrelax (5), simpass / sharelanes (2),
seatclash (2), fridgeshare (the head that gives its turn), fireclip's reach wait (FireReach), reachassist. The plain
`HhGraceMin()` stays for self-checks and log lines (the selftest counts them per file).

Fork branches not on upstream/main that read the shared grace (tendclip, choreclip, reachuse, standwaitlaneclip) still
call the plain form and so keep 2.5 for everyone; at their merge, pass the waiting Sim (one word per call site; the
selftest's per-file count will name any that is missed).

Difference from EA: none of its own. It only moves the moment our clip fixes act for an NPC from 2.5 to 1 sim-min of
EA's wait; what they do, where (never through objects, portals at once), and the household's 2-3 s are unchanged.
Pre-mortem: an NPC walks through a household Sim 1.5 s sooner than before (approved: the grace is the waiter's);
`IsPlayerSim` true on any doubt keeps unknown Sims at 2.5; switch off = the old value at every site (mutants).

## 4. Counters (6966-6981, `fixes-6966`)

| Slot | Meaning |
|---|---|
| 6966 | failed lot trip plans of NPCs judged (own task, travel interaction) |
| 6967 | placed on the lot |
| 6968 / 6969 | plan from the spot succeeded / failed |
| 6970 | kept: Sim seen (why != 0), not standing, or seen after the spot search |
| 6971 | kept: lot or spot in view |
| 6972 | kept: lot kind, Sim on the lot, goal elsewhere |
| 6973 | kept: followers, pet, toddler, child carried, GoHome pet household |
| 6974 | kept: loop guard |
| 6975 / 6976 | no spot / spot refused (room, pool, hidden, a Sim there, off the lot) |
| 6977 | errors |
| 6978 | npcclipgrace: NPC answers with the shorter grace |
| 6979-6981 | spare |

Log: `unseenskipwalk: <Sim> npc, <interaction> -> <lot>, plan <result>, placed at x,z from <lot or street>` (200 a
load). Agent `patches` reports `unseenskipwalk_*` and `npcclipgrace_npc`; check `Ts3Fixes.Fixes.UnseenSkipWalkCheck`.

## 5. Tests

- `node tools/selftest/unseenskipwalk/run.ts`: 64 rule checks, wiring by source text (default off, ApplyTuned, order of
  the tests in `UswPlace`, no swap, no catch round the plan, every waiter passes its Sim, the shipped tuning XML), 34 hand
  mutants of the two core files and 5 of the tuning XML killed.
- Held A/B, Isla Paradiso 38-min natural soak, one package built `--on kUnseenSkipWalk,kNpcClipGrace`, arms by
  earlyfix: `unseenskip1211off` / `unseenskip1211on`. Compare: NPC `routefail job:` lines for the five trips (total,
  per Sim-trip, unseen share), ms of cut plans (`cut (` jobs and `ufplan` lines with `cut`), sim-cpu hitches
  (hitch_watch top 40, >= 300 ms with a Route_Plan stack), stuck townies (sim_health, `npcstallend`, `standwait` /
  `lanewait` end timeout, watchdog resets), counters 6966-6978 (on: 6967 >= 1, 6977 = 0; off: all 0 but 6966).
  No forced repro: both fixes need a Sim and a lot out of view (fix-repro-check EXEMPT).

## 6. Proof status

| Fix | Status |
|---|---|
| `unseenskipwalk` | built from code, offline selftest + 34 mutants; not yet run in game; held A/B queued in spool-hold |
| `npcclipgrace` | built from code, offline selftest rows + mutants; not yet run in game; same A/B |
| `uswcascade` | built from code (§7), offline selftest + 9 mutants; not yet run in game; same A/B with the switch on |

## 7. `uswcascade`: the decision at the end of `Lot.PlanRouteIntoLot` (2026-12-11, fix/leadsC-1211)

- The case (review 12-11 r7 F2, [verified, decompiled] `Lot.PlanRouteIntoLot`, ScriptCore/SimIFace `Route`): EA plans up to
  four times in one call on the same Route from the same start: the cached entry spot (`PlanToPointRadialRange` when
  `BestRouteIntoLotLocationValidated`), the door spot it finds when not validated (`PlanToPointRadius`), the mailbox
  (`PlanToMailbox`), then `PlanToLotEx` when `planToLotAsFallback`. Every step ends in `Route.Plan` (kind 0), so the §2
  pass in `RouteBackoffHook.PlanHook` saw the first failed step and placed the Sim: a stale cached spot or a door locked
  to this Sim is a normal first failure, and the mailbox step may then walk. [6966]/[6967] overstate stranded Sims.
- Fix, switch `uswcascade` (Instantiator `kUswCascade`, default off; armed at load only when `kUnseenSkipWalk` is on too
  and the `Lot.PlanRouteIntoLot` hook of EaBugs500.cs is in; no swap of its own): `E500LotEntryHook.PlanHook` marks the
  NPC's own task on entry (never a household or selected Sim, never another task, never inside our own replan; table
  bounded at 64, full = the §2 behaviour). Inside the call a failed step:
  - start side (`RoutePlanResultType` 4-8: no start, start object missing or without slots): every later step plans
    from the same start and fails the same way, so the pass decides **at once** and the later plans are spared;
  - anything else (no path, no destination, portal locked, blocked by a Sim, cut): left to EA's next step (counted).
  When the call returns with a deferred step: EA's last step walked = no placement (counted: the cases the first-step
  decision got wrong); it failed too = the §2 decision on that last plan (same `UswPlaceFor`, all its gates), and when
  placed the same Route is planned once more from the lot through its own `Route.Plan` under the nested mark, the
  backoff entry of the old start dropped. A reset unwinds past it (no catch round the plan); the entry mark is taken
  out in a `finally`. lotentrypet's tail still runs after it.
- Tidy in the same change (review r7 F8): after `PlaceSim` the placed counter comes first and the log lines are in their
  own try, so a log throw no longer returns "not placed" with the Sim moved.
- Movement rules: unchanged scope (unseen NPCs, unseen lot and spot, outdoor ground, never on a Sim, never a room or a
  crib); the switch only moves the moment of the decision. Household never: the cascade mark refuses `IsPlayerSim`.
- Counters 9540-9547 (`fixes-9540`): steps left to EA / start-side failures decided at once / deferred cascades that
  walked / ended failed / placed / plan from the lot succeeded / failed / errors.
- Tests: `node tools/selftest/unseenskipwalk/run.ts` now 76 rule checks (12 new), wiring checks of the hook order
  (begin, take in the finally, end before lotentrypet's early return; defer before the decision; begin refuses
  household, other tasks and the replan), 9 new hand mutants of the cascade rules (43 in all) and one of the tuning XML.
- No forced repro (fix-repro-check EXEMPT, as unseenskipwalk: an unseen NPC and an unseen lot). Proof: the held
  unseenskip A/B with a package built `--on kUnseenSkipWalk,kUswCascade` adds 9542 (walked after a deferred step) and
  9543/9544 next to 6966/6967; on: 9542 >= 1 shows placements the §2 pass would have made wrongly.
- Status: built from code, not yet run in game.
