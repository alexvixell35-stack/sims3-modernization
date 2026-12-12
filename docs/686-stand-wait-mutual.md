# 686: household Sims standing at a stair top or doorway: EA's obstacle stand-and-wait never pushes or yields once its replan fails

2026-11-21, branch `fix/stand-wait-1121`. Storm logs s141-s291 (Isla Paradiso, Collins household, 2-minute route storms) +
decompiled C#. Built, default off, **NOT RUN**. Switches `standwaitfix`, `standwaitfixhh`, `standwaitlog`; counters
4300-4319; `StandWait.cs`, `StandWaitCore.cs`; repro `standwait-check`.
§7 (waits at a privacy-locked room, `standwaitlocked`), §10 and §12-§13 stay on the contributor's combo branch for now; §8, §9 and §11 are
§7 (waits at a privacy-locked room, `standwaitlocked`) and the other sections stay on the contributor's combo branch for now; §8 and §14 are
§7 (waits at a privacy-locked room, `standwaitlocked`) and the other sections stay on the contributor's combo branch for now; §8, §14 and §15 are
§7 (waits at a privacy-locked room, `standwaitlocked`) and the other sections stay on the contributor's combo branch for now; §8, §14 and §19 are
in this file. **Correction to §1-§2:** the wait in the tuning XML is 20 sim-minutes, not 50; "50" below is the default
in the code.

## 1. What the logs show

50 loops (one Sim, one route, 4 or more `Replan ... FailedBecause...` routefail lines) in 32 of the runs s141-s291; 44 of
them are the five Collins Sims on their home lot, most at the second-floor stair top and landing (927-929, 58, 1203-1208).
The loops are in runs without any of our route fixes too.

| Plan result of the loop | Loops | Of them 11 or more replans |
|---|---|---|
| NoPathToDestination, blocker a Sim | 11 | 6 |
| NoPathToDestination, blocker a social jig | 4 | 2 |
| NoPathToDestination, blocker another object (sink, stairs, region footprint) | 7 | 6 |
| NoDestinationSpecified, no blocker named | 15 | 5 |
| DestinationPortalLocked | 12 | 9 |
| NoPathToDestination, no blocker | 1 | 1 |

- **Length [verified, counts; time inferred].** Replan counts peak at 13-14 (21 of 50 loops; 29 have 11 or more). The storms
  run at about 7.5 sim-minutes per real second (hour stamps of the `actdelay` lines against their ms stamps), and the
  bounded loops last 3-7 real seconds = 25-50 sim-minutes. 13-14 cycles of about 3.7 sim-minutes is EA's 50-minute
  wait: these loops did not end because the way cleared, they ran out. At normal speed that is a Sim standing for
  about 50 seconds; the short loops (4-8 replans) are 15-30 seconds.
- **Who blocks whom [verified, blocker ids against the Sims' follower ids].** Every named Sim blocker is another
  household Sim. Three groups loop at the same time, one replan each per cycle, in step:
  - s219: Rosemarie (Bed_ReadToSleep) and Cristobel, 0.1 m apart at the stair exit 927.4,58,1202.7, each the other's
    blocker, both 13 replans;
  - s233: Christopher (14), Cristobel (13) and Rosemarie (16) within 0.3 m at the same exit, blockers each other;
  - s248: Christopher (Fridge_EatLeftovers, about to go down) stands 0.36 m from the centre of a social jig placed at
    the stair top; Rosemarie's route into that jig fails because he stands in it, his own replan fails because the jig
    covers the stair's entry; both 13 replans.
  - s291: Christopher's way down is blocked by Martina (toddler), whose own BePushed route failed on Rosemarie.
- **DestinationPortalLocked [verified goal, cause inferred].** Ten of the twelve have goals 930-934,58,1201-1202 (the
  bathroom, the goal of `UseToilet` in two other loops): a door locked while the Sim was on its way. No Sim to push.

## 2. Why the loop lasts [verified, decompiled `Sims3.Gameplay.Routing`]

- `ObstacleEncounteredRouteInterruptAction.PerformAction` (inserted by `SimSteeringAdaptor.HandleEventEncounteredObstacles`)
  turns the Sim's own footprint on, sets "blocked by people" on the interrupted route and runs a
  `StandAndWaitController` for `kDefaultStandAndWaitDuration` = 50 sim-minutes. One cycle = one `wait_ping` / `wait_pong`
  state of the StandAndWait machine, then the cycle handler.
- The handler, `StandAndWaitCycleHandler`: when the route's plan has failed it replans, and **when that replan fails it
  returns "keep waiting"**. Everything after that return is skipped for the cycle: the test for
  `CancelExternal | MidRoutePushRequested`, `ShouldIgnoreAllObstacles`, `CollectObstacles` and the `PushSims` of the
  pushable Sims in the way. The check frequency is 1, so this repeats every cycle.
- A waiting Sim counts as a pushable obstacle for others (`CollectObstacles`), and a push of a routing Sim is only a
  request (`RequestMidRoutePush`: a flag and the `MidRoutePushRequested` exit reason) that the pushed Sim's own route
  code must notice.
- So: two Sims within each other's footprint (`IsSimAvoidable` is false under 0.3 m while the other waits) both enter
  the wait; with "blocked by people" each one's replan fails on the other; from then on neither pushes, neither sees a
  push, and a player's cancel is not seen either. Nothing can end the wait but the 50 minutes. Then the action ends
  with `Terminate` (route failed), unless EA's crowd rule applies (3 or more lot obstacles and 4 or more Sims within
  1 m: `StartIgnoringObstacles` and walk on).
- The sibling `DestinationObstructedRouteInterruptAction` tests the exit reasons first and pushes the Sims at the
  destination (radius 0.6 m) every cycle, before its replan. The order in the obstacle action is the bug.
- What each cycle waits for: nothing it can get. Each cycle is one more failed replan (the `Replan` routefail line).

Not checked in native code **[inferred]**: that a plan with "blocked by people" ignores the planning Sim's own footprint
(the managed side treats its own id as "no obstruction" in `DestinationObstructed`). The `standwait:` lines of an off
run answer it: a wait with blocked cycles, no Sim named and a goal under 0.3 m away would be a self-block.

## 3. Fix (`StandWait.cs`, rules in `StandWaitCore.cs`)

Hooks: `StandAndWaitCycleHandler` (runs EA's body first) and `PerformAction` (begin / end of a wait). A cycle counts as
**blocked** when the plan had failed before EA's body, EA answered "keep waiting" and the plan is still failed: EA left
through the early return. Only then, in this order:

1. **Yield.** The Sim has `MidRoutePushRequested` or `CancelExternal`: EA's own exit (cancel without push = `Terminate`,
   `CancelledByScript`, elected to exit). A pushed Sim then steps aside in EA's `MidRouteBePushed` and replans; a
   cancelled route ends.
2. **Pass.** From blocked cycle `kStandWaitPassCycle` (2; one cycle later, once, when a push of ours was accepted the
   cycle before) and then every `kStandWaitPassEvery` (3) cycles: one replan without "blocked by people". If it
   succeeds, only people were in the way: `StartIgnoringObstacles(kStandWaitPassMinutes = 5)` and
   `ContinueAndFollowPath`, EA's crowd exit without the 50 minutes. If it fails (locked door, object, jig) the option
   is set back and EA's wait goes on. Never when a Sim other than the waiter's own interaction partner stands within
   0.6 m of the destination point (the Sim would end inside it).
3. **Push.** EA's `PushSims(list, false)` for: the plan's blocker when it is a Sim, Sims within 0.6 m of the route's
   destination point (EA's radius in `DestinationObstructed`) and within 0.5 m of the waiter (EA's end-of-route
   radius). Not pushed: the waiter's partner (target or linked actor, either way round), Sims EA calls not pushable,
   Sims out of scope. **Mutual wait** (the blocker is itself in a blocked run and named the waiter last cycle): only the
   higher-ranked Sim pushes (interaction priority, then the selected Sim, then the lower object id); the other
   withholds its push and yields at rule 1 on its next cycle.

No teleport, no skipped check, no shorter EA timer: every action is one EA takes itself in the same handler or its
sibling. A wait whose plan fails without people keeps EA's 50 minutes (the door and object rows of §1), except that a
player's cancel now ends it.

**Scope.** `standwaitfix`: Sims the player does not control. `standwaitfixhh` in addition: household and selected Sims,
as waiter and as pushed Sim (`Fixes.HouseholdExempt`; `[Experimental] HouseholdToo=1` lifts it as well). The result for
a household Sim differs from EA's (it moves after one or two cycles instead of standing 50 minutes), so it has its own
switch.

**Compare mode.** The hooks are always in. With the switches off nothing changes and the counters record blocked
cycles, waits that ran to the timeout and what the rules would have done (`would yield` / `push` / `pass`).
`standwaitlog` writes one line per wait that had blocked cycles:

`standwait: <Sim> <selected|household|npc>, <interaction>: blocked N of C cycles, M sim-min, at x,y,z, plan <result>
blocker <type>[, mutual with <names>], end <yield|pass|replan ok after push|timeout|other>, fix <on|off|exempt>: ...,
timeout cycles left L`

`timeout cycles left` = the cycles the wait had left to EA's timeout at its own pace; summed for resolved waits in
counter 4316 it is the upper bound of the cycles saved (the blocker might have left earlier on its own).

Counters: `docs/registry.md` 4300-4319.

## 4. Checks (2026-11-21, no game)

- `node tools/selftest/standwait/run.ts`: the decision table (yield, cancel, partner, scope, destination, mutual order,
  strict order of `Outranks` on 2000 random pairs), the pass schedule, the end kinds, and a model of 2-4 Sims in one
  spot run cycle by cycle in random task order: EA's rules = 13 cycles, with the rules everyone is through within
  Sims + 2 cycles (500 runs each).
- `StandWaitCheck run` (repro `standwait-check`): off `BROKEN`, on `FIXED`, with controls.
- ts3fixes builds (`build-fixes.ts`), `refs-resolve-check` 0 unresolved; `selftest-all.ts --ci` pass.

## 5. Not covered, open

- Door locked on the way (12 loops, 9 long): EA's wait stays. Ending it with EA's door route-fail after a few cycles
  would shorten EA's own timer; not built.
- Object or jig in the way with no Sim to push (7 + part of 4): EA's wait stays.
- `NoDestinationSpecified` with no blocker named (15): covered only when a Sim stands at the destination or in the
  waiter; the off-arm `standwait:` lines will show how many.
- The cycle length (one wait animation, about 3.7 sim-minutes) is EA's; the fix acts on the first blocked cycle, so a
  pushed Sim moves one cycle after the jam forms, the pusher one cycle after that.
- The stand-and-wait inside a push route (`MidRouteBePushed`; repro `upstairs-landing-jam` arm c: push routes
  replanned 15-18 times) is the same action and gets the same rules, but such a Sim cannot be pushed again
  (`IsInvolvedInPush`), so there it is rule 2 that ends it.

## 6. Run plan

Package `ts3fixes` of this branch (no native change). Storms as s266 (`s266-run.sh` keys, `STORM_SEED=152`,
`STORM_MIN=2`), `standwaitlog` on in both arms:

- off arm: `MF_EXTRA="... standwaitlog"`; on arm: `MF_EXTRA="... standwaitlog standwaitfix standwaitfixhh"`;
  interleaved off / on, 8 or more each.
- repro `standwait-landing-crowd` (four arms in one load), twice; `standwait-check` once.
- Read: household loops per run and their lengths (`loops.py`), `standwait:` lines (end kinds; off arm: `would ...`),
  `StandWaitCheck result`.
- Pass: on arms have fewer loops of 4 or more replans and none of 11 or more with a Sim or `mutual with` named; every
  on-arm `standwait:` line with a Sim named ends `yield`, `pass` or `replan ok after push` within 4 blocked cycles;
  errors 0; no new routefail kinds, stuck Sims, crashes or `route false` beyond the off arms; no teleport (none is in
  the code; the `gohere end` lines stay `route ok`).


## 7. Waits at a privacy-locked room (`standwaitlocked`, 2026-11-21, `fix/privwait-1121`, built, default off, NOT RUN)

### 7.1 What the logs show (`standwait:` lines of s294-s365, household and selected Sims)

| Interaction on the line | Blocked cycles | Sim-minutes | End |
|---|---|---|---|
| `SocialInteractionA` / `B` target Sim (s294, s341 Rosemarie) | 10-13 | 21-22 | `timeout` |
| `none` (s298 Cristobel, s295 / s336 Omar), standing at 927.5,58.0,1203.3 | 8-13 | 15-27 | `timeout` (s295: the lock ended in cycle 8) |
| `PillowFight` / `PlayTag` target Sim | fewer | shorter | |

All have plan `FailedBecauseDestinationPortalLocked`, blocker `None`.

- **The wait is 20 sim-minutes [verified, game data].** `kDefaultStandAndWaitDuration` is 50 in the code and
  `value="20"` in the game's tuning XML (`SimRoutingComponent`, `GameplayData.package`). `StandAndWaitController.Run`
  tests the time after each cycle, so a wait of 13-14 cycles of about 1.6 sim-minutes ends at 20.8-22.4: the `timeout`
  lines. Nothing else cuts it. §1's "13-14 cycles of 3.7 minutes = 50" was a wrong time estimate; the cycle counts stand.
- **What the `none` route is [verified for s295 / s336, inferred for s298].** A posture transition:
  `InteractionQueue` runs the transition interaction of the queue's head before the head counts as running, so
  `Sim.CurrentInteraction` is null and the routefail / standwait lines say `none`. In s295 and s336 the next `actdelay`
  line of the same Sim is `Bed_BeReadToSleep` (autonomous), "transitions 1-2 (6.7-7.0 s, 21-24 plans, last
  EnterRelaxing)": the child called to bed for a bedtime story walks to its bed, the adult reading stands at
  927.7,58.0,1202.7. Not the stuck check, not a follow-up of a social. A privacy lock needs an interaction to apply
  (below), which a Sim with neither a running nor a transition interaction does not have. The `standwait:` line now
  names the transition: `none (transition <X> for <head interaction>)`.
- **Rooms [verified, positions and room ids of routefail lines].** On the second floor (y 58) room 9 is the hall the
  waiters stand in, room 3 the stair area west of it (927-929, 1201-1202), room 15 the bathroom (toilet goal
  931.4,58.0,1201.5), rooms 6 / 4 / 7 / 10 the others; the third floor (y 61) is room 11. The goal 930.4,58.0,1201.5
  lies between the samples of room 3 and room 15; which of the two it belongs to is not known from the logs. The new
  line part `lock privacy (<situation type> of <Sim>[, begun in room N])` names the situation and its Sim.

### 7.2 What EA does [verified, decompiled, unless marked]

- **The lock.** `PrivacySituation.OnPortalPathPlan` (subscribed to `Lot.PortalPathPlan`, asked by the planner for each
  portal) locks a portal when its `RoomTo` is the room the situation's Sim (`SyncTarget`) is in **now**, for a planning
  Sim whose running, else transition, interaction is autonomous with priority up to `Privacy`, or not autonomous with
  priority below `UserDirected`, unless `OtherSimCanIgnorePrivacy` (toddlers and below, romantic partners, imaginary
  friends: `Sim.CanIgnoreNormalPrivacySituationsWith`). So a **player's own order is never privacy-locked**, and neither
  is a Sim without an interaction. Situations: toilet, urinal, shower, bath, sponge bath, woohoo (bed, shower, hot tub,
  sauna). A toilet's is created after the Sim reached the toilet and exits at the end of `Run` and in `Cleanup`;
  shower and bath alike.
- **A route planned to that room fails at once**: plan result `FailedBecauseDestinationPortalLocked`, `DoRoute`
  false, `DoRouteFailureBehavior`, the interaction ends. Autonomy does not pick targets in the room at all
  (`Autonomy.CheckAvailabilityOnLot`: `IsAllowedInRoom`, fed by the situation's room callback; for a social it tests
  the other Sim's room).
- **A forced replan at the start of the obstacle wait fails at once too**: `PerformAction` with
  `mbForceInitialReplan` returns `Terminate` when that replan fails, without waiting.
- **Only the wait's own cycle is different.** A Sim already on its way when the room goes private, which then meets an
  obstacle without the forced replan (a Sim it may wait for, or a portal action before it), enters the wait; each
  cycle's replan fails on the lock; the handler's early return (§2) answers "keep waiting" until the 20 minutes are
  over; then `Terminate`: the route fails exactly as it would have at once. The wait is built for people who move
  away; a privacy lock does not move.
- **After the timeout** [verified]: `mbElectedToExit` false, so `mReturnValue = Terminate`; EA's crowd rule and
  route-fail animation as in §2; a posture transition is retried by `InteractionQueue` (up to 10 tries, each a new plan
  that fails at once while the lock holds), then `PostureTransitionFailed`.
- EA has a ready test, `Lot.RoomLockedByPrivacy(Sim, room)`, that nothing in the game's script assemblies calls.

### 7.3 Fix (`StandWaitLocked.cs`, rules in `StandWaitLockedCore.cs`)

In a blocked cycle (§3) whose plan failed with `FailedBecauseDestinationPortalLocked`, the lock is classified:

- **privacy**: a privacy situation of the destination's room (`GetApproximateOriginalDestination`), or of the room the
  interaction's target Sim is in, whose Sim is in that room now and which holds for the waiter by EA's own rule above
  (same expression, same `OtherSimCanIgnorePrivacy`), and the waiter is not in that room itself;
- **door**: no such situation and the Sim's own door rule refused a door in the plan (`LockedDoorsDuringPlan`: the
  player's door locks, hidden rooms, pets);
- **privacy situation that does not lock this Sim**, **other**: the rest.

Only **privacy** acts: after `kStandWaitLockedCycles` (2) such cycles in a row, about 3 sim-minutes, the hook answers
"stop" without electing an exit. That is the timeout's own exit: `Terminate`, EA's crowd rule, EA's route-fail, the
interaction or transition ends as EA ends it and autonomy picks something else (not in that room: `IsAllowedInRoom`).
A lock that ends within those cycles lets the Sim walk on as before. No teleport, no lock opened, no new search.

Kept as EA has it: a player's own order (never locked, so never here); toddlers and partners (never locked); door locks
and every other lock (the 20-minute wait); a Sim inside the room; with `standwaitfix` on, a pending push or cancel is
answered first by its yield (§3 rule 1). A room that is privacy-locked and also behind a player-locked door counts as
privacy: every portal into it is locked for the Sim whatever the door says.

Why EA would plausibly do the same: it is EA's own answer for the same Sim, lock and route in the two neighbouring
cases (plan from a standstill; forced replan at the start of the wait); the long wait only happens through the early
return that §2 already shows to be an ordering slip; and the wait cannot succeed before the situation ends (how often
it ends within the 20 minutes is not known yet: off-arm counter 4350 against 4349 measures it).

**Scope.** `standwaitlocked`: Sims the player does not control. `standwaitlockedhh` in addition: household and selected
Sims (`Fixes.HouseholdExempt`; `[Experimental] HouseholdToo=1` lifts it as well). The household result differs from EA's
(the Sim gives up after 3 minutes instead of 20), hence the own switch. The harness's ungreeted visitors
(`GoHere target Terrain`, plan `DestinationPortalLocked` at the front door) are not privacy locks and keep EA's wait.

**Compare mode / log.** Hooks are §3's. Off: counters and the line say what would happen. The `standwait:` line gets
a new end kind `gave up (privacy lock)` and, for a wait with locked cycles, a tail:

`, lock <privacy (<SituationType> of <Sim>[, begun in room N]) | door | privacy situation that does not lock this Sim |
other>: L locked cycles, P privacy, fix <on|off|exempt>: <gave up cycle N | would give up cycle N | exempt (household) |
kept (...)>[, lock ended in cycle C]`

Counters 4340-4351 (`docs/registry.md`): locked cycles / waits, privacy cycles / waits, gave up, would give up, exempt
waits, waits at another lock, timeout cycles left of the ended waits, privacy waits that ran to the timeout, privacy
waits whose lock ended while the Sim waited, errors. `StandWaitLockedCheck run | result | lot` (`lot`: the privacy
situations on the selected Sim's lot and whether they lock it now; read-only).

### 7.4 Third-floor strands (s321, s365): not this rule [static answer; the s366+ strand lines decide]

Asked: can a privacy lock on the toilet's room close the stair from room 11, and can the situation outlive the toilet
use? By the code: a situation locks only portals **into the room its Sim stands in at that moment**; it is created at
the toilet and exits in `Run`'s end and in `Cleanup`, and no path that leaves it registered was found. The toilet goal
931.4,58.0,1201.5 is in room 15, not in the hall (room 9). So a toilet situation closes the stair down from room 11
only if that stair's lower end is in room 15, or if a situation's Sim stands in the room the stair lands in (the lock
follows the Sim: a situation still alive while its Sim stands at the stair top in room 3 would lock every way into room
3, stairs included, and plans through it would fail with `NoPathToDestination`, plans into it with
`DestinationPortalLocked`). Whether that happened is in the `routefail strand privacy:` lines (`StrandLog.cs`) and in
this section's `lock privacy (... begun in room N)` tail. A strand is a plan that fails at the start, not a wait:
`standwaitlocked` does not change it, and would only make Sims at such a lock give up sooner.

### 7.5 Checks (2026-11-21, no game) and run plan

- `node tools/selftest/standwaitlocked/run.ts`: EA's gate for every flag / priority pair, lock kinds, the decision
  table, and a wait model (off 20-22 minutes, on 2 cycles, a lock that ends in time is walked through, the fix never
  lengthens a wait; 500 random waits). `standwait` selftest extended for the new end kind.
- `StandWaitLockedCheck run` (repro `standwaitlocked-check`): off `BROKEN`, on `FIXED`, with controls. No forced repro:
  it needs a room going private while a Sim is on its way there and an obstacle on that way; several of the storms
  s294-s365 have one.
- Storms as §6 with `standwaitlog`: off arm `MF_EXTRA="... standwaitlog"`, on arm
  `... standwaitlog standwaitlocked standwaitlockedhh`.
- Read, off arm: `standwait:` lines with `lock privacy (...)`: `would give up cycle 2`, their end (`timeout` or
  `lock ended in cycle C`), the situation type and Sim, the transition named after `none`. On arm: the same waits end
  `gave up (privacy lock)` with 2 blocked cycles and 3-4 sim-minutes; lines with `lock door` / `other` unchanged
  (the ungreeted visitors); counter 4351 = 0; the `actdelay` line of the interaction ends (`ended without acting`) or
  goes on to another target; no new stuck Sims, strands, `route false` or routefail kinds beyond the off arms; no Sim
  repeating the same wait every few minutes (same Sim, same goal, 3 or more `gave up` lines in a run would be a retry
  loop to look at).

## 7a. Privacy locks on the way (`standwaitlockway` / `standwaitlockwayhh`, 2026-12-09, `post/portallocked-1209`, default off)

**Log lead (12-07 Isla Paradiso soaks, Collins household).** Household Sims upstairs stood out the whole 20 sim-minute stand-and-wait on `FailedBecauseDestinationPortalLocked` (0633: 145 lines; standwait `end timeout ... lock other: 13 locked cycles, 0 privacy`), while routecause said `locked doors 0`.

**Which portal and why [verified in game, s2690/s2691, same save and steps].** `routecauselog` now also writes a `routecause portal:` line at each locked answer of `LotManager.PortalLockedCallback` (hook already in place: `DoorShareCbHook`), naming the portal and re-running each lot handler alone (`RouteCausePortal.cs`). On the Collins lot every household lock was a `DoorSingleCountry` with lock `Anybody`, door rule `None`, `Sim.OnPortalPathPlan=open`, and a `PrivacySituation.OnPortalPathPlan` (toilet, shower, bath) of a Sim inside that room `=LOCKED`: rooms 15 and 6 upstairs, 13 downstairs (bathrooms). So the lock is EA's privacy rule for an occupied bathroom, as designed. Not ours: ts3native DoorShare / DoorMemo rows only ever carry "unlocked", and all these asks were live. "locked doors 0" is because `LockedDoorsDuringPlan` is filled only by `Sim.OnPortalPathPlan` for a Door it refuses (and cleared by `AboutToPlanCallback` after an async job, docs/185 §5). The engine reports the whole plan as `DestinationPortalLocked` when the only way runs through such a room.

**Gap in §7.** `standwaitlocked` (ON by default) ends a privacy-locked wait after 2 cycles, but only when a privacy situation sits in the destination room or the target Sim's room. Here the private room is on the way (a pass-through bathroom, e.g. 9>15, 4>6, 10>6), so the wait is classed `other` and runs to EA's timeout, while the same route planned from a standstill fails at once.

**Fix.** At each locked answer the handlers' classification is kept per Sim (one plan = answers closer than 500 ms). When a blocked cycle's replan failed `DestinationPortalLocked`, §7's rule found nothing, and the record of that replan (at most 1 s old) holds privacy locks only (no door rule, no engine initial lock, no other handler, no unknown source), `standwaitlockway` treats the cycle as privacy-locked, and §7's own give-up applies (the game's end of a wait that ran out; no teleport, no lock opened). A player-set door lock in the same plan keeps EA's wait; a player's own order is never privacy-locked by EA's rule. Household and selected Sims need `standwaitlockwayhh` as well (with `standwaitlockedhh`). Off: the standwait line says `..., standwaitlockway off` when the rule would have applied (needs `routecauselog` on to keep records).

**Checks.** `StandWaitLockedCheck run` adds controls for the record rule (privacy-only plan counts; old record, door/other lock in the same plan, unknown source kept; next plan starts a new record). Run plan: Collins IP soak (s2526 steps); must: `lock privacy (... on the way, room N): ... fix on: gave up cycle`.

**s2692 (ON arm, first build) [in game]:** HOLLOW. The long waits did not recur in that load (23 Collins DestinationPortalLocked lines against 90 in s2690; one locked wait, 2 cycles, ended by a push and a replan). Records worked (62 household locked answers classed `privacy only`, no errors), but that one wait read `other`: its MopPuddle goal is the 8>13 bathroom doorway, which [inferred] resolves to the Sim's own room, and the first build skipped Sims "in the destination room". That gate is dropped (the record already proves the locks were privacy only); the change is built from code and not yet run.

**s2693 (ON arm, second build) [in game]:** HOLLOW for the rule, and a gap found. Rosemarie's MopPuddle wait (goal in the
9>15 bathroom, Omar standing in its doorway) read `lock other: 5 locked cycles, 0 privacy`: after the wait's one async replan
(39 ms) every cycle's replan was sync, 1-2 ms, `DestinationPortalLocked`, and [inferred] asked the callback nothing, so the
record (at most 1 s old) was always stale. (The `routecause portal:` lines are capped at 3 per Sim, portal and rooms, so
their absence alone proves nothing; the stale record does.) Fix: `RcpPrivacyInWait` also takes a privacy-only record of this
wait's own plans (first answer at most 2 s before the wait began) when no locked answer came since; a newer locked answer of
any other kind still replaces it. Controls added to `StandWaitLockedCheck run`. The run also lacked `standwaitlockedhh`
(needed with `standwaitlockwayhh` for household Sims), so the line said `fix off` whatever the rule found; the rerun sets it.

**s2794 (IP soak 12-10, B2) [from the log; the source is inferred]:** Rosemarie waited 21.3 sim-min on SocialInteractionA
(`end timeout ... lock other: 12 locked cycles, 0 privacy`). Every replan was `Replan sync`, 0-3 ms, `DestinationPortalLocked`,
with routecause `locked doors 0, privacy in target room 0` and no `routecause portal:` line for that Sim, door and room pair at
all (so not the per-key cap). Her start is the door's own spot: she stands at 927.4,55.0,1204.5, the position of
`DoorSingleCountry 0x4FC00534CA4C1E0` (rooms 13/14), and the goal is the target Sim's own position 927.4,55.0,1203.5, 1 m past
the door in room 14 (an earlier `PlanFromPoint` failed NoPath with that Sim as the blocker). The same shape as s2693 (Omar in
the doorway). No script callback answered "locked" in this wait, so no handler, privacy situation or player lock is involved;
the 18 comes from the native goal step [inferred: the goal-room search from a start that sits on the portal, or a goal under a
Sim in the door's far lane, marks its rejected record +0x30 = 1 without asking script; docs/548 §2 reads that flag as
"locked portal on the way"]. Not fixed: the source is not proven, and both Sims are household Sims in one social, so any
change (clip through the door, re-pick the social spot) is a movement change that needs its own repro. Next step: when a
blocked cycle fails `DestinationPortalLocked` with no locked answer in the wait, the standwait line says `no callback lock`
and names the nearest portal within 1 m of the start and of the goal; a forced repro is two household Sims chatting across a
doorway, one on the door's spot.

**Native source of a `DestinationPortalLocked` with no callback lock (2026-12-10, Ghidra 12.1.4 + llvm-objdump on the repack, static, NOT RUN).**
- [verified bytes] The goal step's lot portal search (`Route_GoalStep 0x75C2D0 -> 0x63F490 -> 0x63EC40`) returns -1 ("locked") when it finds no way and *any* edge on the frontier cost >= 1e6 (`0x63EC40`, `bVar4`); the goal step turns -1 into the rejected record's `+0x30 = 1`, i.e. status 18.
- [verified bytes] An edge through a portal (`PortalEdgeCost 0x634500`) costs 1e6 in three cases: a one-way portal from the wrong side; `Portal_IsLocked` (`0x64F2C0`: native cost/AGS/forbidden list, then the script answer, which overrides them when `lot+0x8F` is set); **or the portal's endpoint on either side fails the cell test `0x6338A0`** (quadtree cell class at the Sim's lane endpoint `0x64E910`; passable only for class < 2 or 0xD, `0x66B090`). The script is asked first and answers "open", so the routecause portal hook (locked answers only) prints nothing: that is exactly the `lock other ... 0 privacy`, `locked doors 0`, no `routecause portal:` shape of s2693/s2794 and the 12-10 Collins waits.
- [verified bytes] The per-portal answer cache (`0x64F1E0`, hash at ctx `+0x20`) lives in a stack context built by each `0x63EC40` call, so it is not stale across plans; no reservation or lock flag outlives its owner on this path.
- [inferred, from positions] The failing endpoint is a door's lane spot with a standing Sim on it: the waits stand about 1 m from the Collins doors (932.4,58.0,1202.5; 927.4,55.0,1204.5), Rosemarie on the door spot itself in s2794, Omar in the doorway in s2693. Standing Sims keep a footprint in the lot quadtree (`UpdateSimFootprint 0x833560`); in a plan with `BlockedByPeople` (the stand-and-wait replan) another Sim parked on a lane spot closes that door to every goal-step plan until it moves (the routing Sim's own footprint does not: see the correction below); EA's stand-and-wait only waits for others to move. Confirm by logging the cell class at both endpoints of the door nearest the start when a blocked cycle fails 18 with no locked answer.
- [measured, 2026-12-12, docs/704 §8; corrects the [inferred] bullet above for fresh plans] A Sim standing or mopping on any
  spot of a door does not fail a fresh plan through it. The spots tried were the far and near slot lane ends, the
  threshold, the door position, and 0.25 m past each end. `PlanToPoint` answered Succeeded at all of them, plain and with
  `BlockedByPeople` (laneplanclip1211 h, laneholderpush1211 e), and a mopping holder was walked through. So a standing
  Sim's footprint alone is not what fails `0x6338A0` here.
  - The no-lock 18s in the logs then need another state: a lane still held by a Sim whose walk stopped inside the door
    (the player's 1211 log: the holder's walk ended on the door spot 16.9 m short of its goal, then the 18s began
    [inferred]), a replan after a stand-and-wait, or the door's own lock state (29 of 40 laneplanclip "kept" lines in the
    combo-1211 i/k soaks are "a door locked to it").
  - Forced repros that teleport a holder onto a lane spot do not show the case.
- **Not fixed:** the "lock" has a live owner (a Sim standing there) and no stale state was found, so the brief's stale-lock fix does not apply; the cure is a movement change (step the waiting Sim off the lane spot, which `standwaitfix`'s yield/pass already tries) that needs the forced repro below and a run first.
- [verified bytes, 2026-12-10 second recheck; corrects the first recheck, which said the test never sees the routing Sim] The endpoint cell test `0x6338A0` (thiscall, `ret 0x10`) copies the search context's `ctx+0x40` into its query (`Q+0x40`), and `ctx+0x40` is not a quadtree but the **routing agent record**: `LotPortalSearch 0x63EC40` stores its own first argument there (`0x63ECE6`), `LotPlanner_GoalRooms 0x63F490` passes its first argument through, and `Route_GoalStep 0x75C2D0` passes its sixth (`[ebp+0x1C]`, both calls `0x75C93C` / `0x75CB40`), which `Route_PlanCommon` builds on its stack at `0x760B58..0x760BC7`: `+0` = `route+0x3C` (agent class), `+0x08/+0x0C` = `route+0x40/+0x44` (the follower's ObjectGuid, docs/143 §5), `+0x28` = `route+0x158` (the route options). All three cell classifiers the class read reaches (`0x66B600 -> 0x66B090 -> 0x6681E0 / 0x668C40 / 0x667DB0`) take `agent = Q+0x40` and, per footprint, (a) skip owners in the options' ignore list `O+0x38` (`0x81C970`, when the routing world `0x836200` exists), (b) skip footprints whose filter (vtable `+0x60`) refuses the agent class, (c) **skip the footprint whose owner id (vtable `+0x84`) equals the agent's `+0x08/+0x0C`, i.e. the routing Sim itself**, and (d) give footprint type `0x14` class 1 (passable) unless the options have `BlockedByPeople | BlockedByDynamicFootprints` (`0x81C880(0x1004)`). So the routing Sim's own footprint never fails its portal endpoint test, and the inline list (`&0x114C900`, capacity 1) is not the ignore list (the ignore lists come from the options). What fails the test in a stand-and-wait replan is **another** Sim's (or a dynamic object's) footprint on a lane end, or a static footprint. No self-ignore fix applies (`[PortalSelfCell]` not built); in s2794 the other Sim at the far end is the social target 1 m past the door [inferred, from positions].
- **Diagnostic (built, `routecauselog`, no new switch, NOT RUN):** a `routecause:` line for `DestinationPortalLocked` with no locked door now ends `no callback lock; lane ends at the start <portal> <id> <m> m: L0=<a>/<b> ...; at the goal ...`, naming the Sims within 0.5 m of each lane end (`self` = the routing Sim; its own footprint is skipped by the test, so `self` alone does not explain a failed end). The cell class itself is native-only (lead).
- **Standwait line names the lane holders (2026-12-11, line text only, no switch, built from code, NOT RUN).** rlr1210on (Collins IP, readlane on arm) had five waits of 20-22 sim-min (Rosemarie BrushTeeth and SocialInteractionA, Cristobel SocialInteractionA, Martina EnterSleeping, Christopher MopPuddle) reading `lock other` with no locker. [inferred from the log] Each was this shape, not a stale lock: every locked callback answer for the Collins that run was a live `PrivacySituation.OnPortalPathPlan` of an occupied bathroom (owner inside), the waits' replans got no locked answer at all, and the `routecause:` lines show another household Sim on the far lane end of the bathroom door `DoorSingleCountry 0x4FC00534D025B50` (`L0=Cristobel/self`, `L0=self+Christopher/Omar`, ...): Sims leaving the bathroom and Sims waiting to enter hold each other's lane end. [verified, decompiled] EA's privacy lock is registered and removed with the situation (`PrivacySituation.RegisterCallbacks` / `CleanUp`, `Lot.PortalPathPlan` add/remove), so no lock outlives its owner on that path either. When the record has no privacy answer and the plan locked no door, the `standwait:` line now reads `lock other (no callback lock; on the lane ends of <portal> <id>: <full names>)` (Sims within 0.5 m of a lane end of the portal nearest the Sim and the goal, the routing Sim left out); `no callback lock` is said only when the per-Sim record is kept (`routecauselog` or `standwaitlockway` on). The wait itself is unchanged. `StandWaitLockedCheck run` adds `no callback lock in the wait`.

**Forced repro `standwaitlockway-force` (2026-12-10, built, NOT RUN).** A 3x6 house: room C (no fixtures) reachable only
through bathroom B (toilet), B through hall A; both inner doors are real doors (build_layout map `D`; a wall gap is an archway,
which no privacy situation locks). [verified, decompiled] `PrivacySituation.OnPortalPathPlan` locks the bathroom only for a
walk that is autonomous (priority up to Privacy) or non-autonomous below UserDirected, so a player's Go Here is never locked:
Bo's walk is queued as his own (`go_here autonomous: true`), planned while the toilet is free (gate: plan Succeeded), then Ada
sits. Off: Bo stands and waits (`lock other (..., standwaitlockway off)`); on: `lock privacy (ToiletSituation of Ada Lockway
on the way, room R) ... fix on: gave up cycle 2`. Queue `tools/harness/queues/standwaitlockway-force-1210.json`.

## 7b. Waits on an answer no waiting can change (`standwaitdead` / `standwaitdeadhh`, 2026-12-10, `post/portallocked-1209`, built from code, default off, NOT RUN)

**Log lead (IP soaks s2781-s2784).** (a) An unseen townie (VisitCommunityLot) 1 m from its goal: 9 of 10 blocked cycles, 20.8 sim-min, `NoPathToDestination blocker None, end timeout`; each cycle's unseenrelax plan (people and dynamic footprints cleared) failed the same way, and each replan cost 256-384 ms (ten sim-cpu hitches of 274-333 ms). Twelve more unseenrelax lines show the same <= 1 m shape near y ~ 30. (b) A Collins birthday guest (ParticipateInBirthdayCelebration) 13 of 14 cycles, 21.6 sim-min, `NoDestinationSpecified blocker None, end timeout`, 18 routefail lines; a GoHere in the same room the same.

**What EA does [verified, decompiled; §2].** The obstacle wait replans with "blocked by people" every cycle and, while that fails, answers "keep waiting" until the timeout fails the route. Its purpose is blockers that move (Sims). "No destination" and "no path, no blocker" are not about Sims once a plan without people fails the same way.

**Fix (`StandWaitDead.cs`, rules in `StandWaitDeadCore.cs`).** A blocked cycle whose replan answers `FailedBecauseNoDestinationSpecified`, or `FailedBecauseNoPathToDestination` with blocker None, is dead once a people-free plan in this wait failed with such an answer: unseenrelax's own plan of that replan (record at most 1 s old), standwaitfix's pass plan of the same cycle, or else one people-free plan of ours (once per wait; when it finds a way, the plan is put back with people and the game's wait goes on). After `kStandWaitDeadCycles` (2) dead cycles in a row the wait ends as §7 does: the handler answers "stop" without electing an exit, the route fails the game's way and the interaction takes its own failure branch. A player's order ends the same way, only sooner; nothing is redirected. On a no-path answer (a no-destination answer has no goal to go to) an unseen townie (not household, UfWhy 0, not on screen or near the camera) is instead placed on the goal when the clip grace (`kClipGraceMinutes`) has passed, no Sim stands within 0.5 m of it, no crib is within 1 m and no player-set door lock closes the goal's room; the route is then planned once more from there (else it fails as above). A baby or toddler target, or a crib / high chair target, keeps the game's wait (cribwait's case, docs/703). Household and selected Sims need `standwaitdeadhh` as well (acts only with `standwaitdead`; never clipped). Off: compare mode counts (`would end`, `would plan without people`). Counters 8740-8750.

**Checks (2026-12-10, no game).** `node tools/selftest/standwaitdead/run.ts` (answers, decisions, clip rule, both logged waits modelled: end in cycle 2 instead of 20.8 / 21.6 sim-min; Sim blockers and non-consecutive dead answers keep the wait). In game: `StandWaitDeadCheck run` (repro `standwaitdead-check`). Run plan: Collins IP soak with `standwaitlog`, A/B; must on the ON arm: `dead no path, no blocker: ... (unseenrelax), gave up (waiting cannot help) cycle 2` or `clipped to the goal`; count `end timeout` lines with those answers and the ReplanAsync hitches between them.

## 7c. Lane-end deadlock at a bathroom door (`standwaitlane` / `standwaitlanehh`, 2026-12-11, `fix/lanedeadlock-1211`, built from code, default off, NOT RUN)

**Log lead (Collins IP soak `phase-20261210-2303`, readlane on arm).** Five household waits of 20.5-22.1 sim-min ran to EA's timeout: Rosemarie BrushTeeth (13 of 14 cycles blocked) and SocialInteractionA (12 of 13), Cristobel SocialInteractionA (12 of 13, a late yield in cycle 12), Martina EnterSleeping, Christopher MopPuddle. Every one reads `plan FailedBecauseDestinationPortalLocked blocker None ... fix on: yield cycle 0, pushed 0 in 0 cycles, pass cycle 0 (1-5 plans) ... lock other: N locked cycles, 0 privacy`, and their `routecause:` lines say `no callback lock; lane ends at the start DoorSingleCountry 0x4FC00534D025B50 0.7 m: L0=Cristobel/self` (and the like): another household Sim on the far lane end of the bathroom door.

**Why standwaitfix did not resolve them [from the log + source].**
- The switch was on: `fix on` on every line (household waiters, so `standwaitfixhh` too).
- Push: `SwfBlockers` names the plan's blocker (None for a lock answer), Sims within 0.6 m of the goal point and Sims within 0.5 m of the waiter. The holder stands on the door's other lane end, about 1.4 m away and not at the goal: never named, so `pushed 0` and `StandWaitCore.Decide`'s mutual rule (Waiting + NamedMe) never sees the pair. It is two waiters each waiting on the other, neither naming the other.
- Pass: `SwfCycle`'s people-free replan (`BlockedByPeople` off) ran 1-5 times and failed each time: [verified native, LadderFoot.cs header / §7a] the lane-end point test `0x6338A0` reads the routing cells, where a standing Sim's footprint lies, for every plan with or without people.
- Yield: needs a push request or a cancel for the waiter; nobody sends one (the other waiter does not name it either). Cristobel's one yield at cycle 12 came from outside [inferred].
- So no step-off spot is even looked for: standwaitfix only pushes Sims it names and never moves the waiter itself.

**What EA does [verified, decompiled].** `Door.DoAdditionalLaneChecks` (and `NonAnimatedDoor`) pushes the Sims within 0.5 m of the lane's two slots that are not routing (`RoutingComponent.PushSimsStatic`, `PushSimsAwayDistanceMin/Max`), but only for a Sim that arrives at the door after a plan that succeeded. A routing Sim (a waiter) is pushed by `SimRoutingComponent.RequestMidRoutePush` (from `PushSimsStatic`), which sets `MidRoutePushRequested`; standwaitfix's yield answers it with the game's own exit. EA's stand-and-wait handler pushes the Sims its plan names; here the plan names none, so the door's own rule never gets its turn.

**Fix (`StandWaitLane.cs`, rules in `StandWaitLaneCore.cs`).** In a blocked cycle whose replan failed `DestinationPortalLocked`, with no door locked during the plan (`LockedDoorsDuringPlan` empty: a player's door lock or door rule fills it) and no locked callback answer since the wait began (the per-Sim record of `RouteCausePortal.cs`, now also kept when `standwaitlane` is on), and the portal nearest the waiter (else its goal) is a `Door` / `NonAnimatedDoor`, the Sims within the door's 0.5 m of a lane end join the cycle's blockers (`Blocker.Lane`). standwaitfix's own rules then decide: the game's push (`PushSims`, as for any blocker), the game's `IsSimPushable`, the scope rule, and the mutual rule (both waiters name each other from the second cycle: only the outranked one is pushed and yields, the other walks on). A lane holder is pushed even when it is the waiter's social partner (the door's rule spares no partner; without `Lane` the partner rule is unchanged). Never taken: a Sim of a privacy situation (a bathroom in use stays EA's), a Sim on a player's order (never redirected, not even to step aside), a Sim walking through. Nothing teleports; no door or lock is opened; the waiter's own route is never redirected. Needs `standwaitfix` (+ `standwaitfixhh` for household waiters); household and selected Sims as waiter or as holder need `standwaitlanehh`, read only after `standwaitlane` (lane holders are added only with the base on). No hook of its own (it runs in standwaitfix's cycle hook, installed from ApplyTuned). Off: the standwait line names the holders and says `standwaitlane off: would push in N cycles` (with `routecauselog` on). Counters 6040-6043 (`fixes-6040`).

**Pre-mortem (how this could go wrong).**
- First named cycle: neither waiter has named the other yet, so both may push once; both then yield and step aside, and can meet again. From the next cycle the mutual rule picks one. Watch for repeated `yield` lines on the same pair.
- The pushed Sim steps aside with EA's push route (`PlanRouteForPush`: its own room, push radii). In a 1-tile bathroom there may be no spot: EA's push then fails and the wait goes on as before (no worse than today).
- A holder busy in an interaction at the door (brushing teeth at a sink beside it) gets `BePushed` at the waiter's priority: EA's priority rule decides (as at a door arrival). **Wrong (§7d):** `PushSimsStatic` queues no `BePushed` for a Sim in any ordinary interaction or a conversation; such a holder never moves.
- A real lock not seen by the record (a native-only lock from the cost/AGS list in `Portal_IsLocked 0x64F2C0`) with a Sim on the lane end: we push the Sim, the replan still fails, the wait continues as EA's. Cost: one push.
- Nearest-portal pick: a door within 2 m of the waiter that is not the one on the way (two doors side by side): the holders of the wrong door are pushed. Bounded to 0.5 m lane ends; the line names the door.
- Caught exceptions count in `kSwnErrors` (6043); the cycle then runs as without the rule.

**Static review (2026-12-11).** Gating: every action path needs `standwaitlane` and standwaitfix's own `on`; household gates read `standwaitlanehh` only on paths that already passed `standwaitlane`. Loops: lanes capped at 4, ends 2, `SwfAdd` capped at `kSwfMaxBlockers`; no retry. Order: null checks before use (`door` via `is`, `SimRoutingComponent` null counts as a locked door = keep EA's wait). Player order: a waiter's order is never touched (we only push others); holders on an order are refused. Privacy: holders in a privacy situation refused, and any privacy answer in the wait (record) disables the rule; unreadable handler list counts as in privacy. No teleport, no clip, no tuning value changed. Propagation: the same "Sims on a lane end close a portal with no blocker named" shape is covered for ladders by `ladderfootshoo` (LadderFoot.cs) at plan time; doors at plan time (a first plan that fails at once, no stand-and-wait) are not covered here: lead, not built.

**Checks (no game).** `node tools/selftest/standwaitlane/run.ts` (shape, holder answers, the Collins pair modelled: before nothing is pushed; after exactly one of the pair is pushed and yields; partner off the lane, scope and `IsSimPushable` refusals hold); `node tools/selftest/standwait/run.ts` unchanged PASS. In game: `StandWaitLaneCheck run`. Forced repro `standwaitlane-force` (repros.json): a 3x4 house, bathroom and hall joined by one door; Ina and Oz placed one tile behind the two lane ends and sent through back to back as their own walks (placing them on the lane ends makes each first plan fail at once, no wait; see the repro note). Off must show `standwaitlane off: would push`; on must show `end yield|pass|replan ok after push ... standwaitlane on: named in N cycles`. Package built `--on kStandWaitLane,kStandWaitLaneHousehold`.

## 7d. Pushes that do not free the lane; clip through the door (`standwaitlaneclip` / `standwaitlanecliphh`, 2026-12-11, `fix/lanedeadlock-1211`, built from code, default off, NOT RUN)

**Log (IP soak `lnsoak1211`, Collins, standwaitfix + hh, standwaitlane + hh, standwaitdead + hh, standwaitlog on; counters 6040 = 27, 6041 = 0, 6042 = 8, 6043 = 0).** Read from the per-cycle `routecause:` / `routefail:` lines with positions (bathroom door `DoorSingleCountry 0x4FC00534D025B50` at about 932.4, 58.0, 1202.5; its lane ends about 1201.6-1202.0 and 1203.0-1203.4 on z).

| wait | holder named | where the holder was | pushes | end |
|---|---|---|---|---|
| Omar SocialInteractionA, at 932.0,58.0,1203.3 | Cristobel (his social target) | 932.3-932.4,58.0,1202.5, the doorway, before (his `PlanFromPoint` blocker Sim at 932.4,58.0,1202.5), during and after (her own plans from 932.3,58.0,1202.5 at the wait's end) | 13 in 12 cycles | timeout 21.1 |
| Rosemarie GussyUp, at 932.9,58.0,1203.7 | Martina | 932.4,58.0,1202.5, the doorway; her own `SocialInteractionA` plans failed `DestinationPortalLocked` from there (no stand-and-wait: she never routed) | 9 in 9 | timeout 21.1 |
| Martina SocialInteractionA, at 937.8,55.0,1202.9 | (none by the lane rule) | Rosemarie on the far lane end of `DoorSingleColonialContemporary 0x4FC00533DD168C0`, 3 m on, at Martina's goal side | 0 | timeout 23.7 |
| Cristobel MopPuddle, at 932.4,58.0,1203.5 | Rosemarie | Rosemarie left the lane end | 1 | replan ok after push |

Answers. (1) The holders never moved: no push was carried out. [verified, decompiled] `RoutingComponent.PushSimsStatic` (standwaitfix's `PushSims(list, false)`) removes a Sim with a `Conversation` (`allowPushOutOfConversation` false), and for a standing Sim queues `BePushed` only when its running (or transition) interaction is null (`Allow`) or an `IBePushedCanCancel` (three objects in the game: BarAdvanced, TanningBooth, Treehouse); every other interaction is `Disallow` (`bForceAllowPushOutOfInteraction` false). Only a routing Sim gets `RequestMidRoutePush`. Cristobel stood in Omar's social; Martina in her own social, planning and failing without routing. `pushed N` counted asks; none was taken (the line did not say). §7c's pre-mortem ("EA's priority rule decides") was wrong: no priority is compared on this path. Even EA's own door rule (`Door.DoAdditionalLaneChecks`) uses the same call (with `allowPushOutOfConversation` true) and would not move them either. (2) No replan failed for another reason: every failing cycle had the same Sim on the same lane end; the one success (Cristobel's) came in the cycle after the holder had left. No sign of the native lane-cell scratch staying stale (tendclip's probe-plan note, docs/895 §2b): busy households search all the time. (3) Martina's 0 pushes: `SwnLaneHolders` read only the door nearest the waiter if it was a door (a French door 0.5 m from her, with Cristobel walking through its lane end: refused as walking, part of 6042 = 8) and never the goal's door where Rosemarie stood. (4) The `standwait:` line is cut at the diag channel's 470 characters (`DiagLine`): the lane part was lost in every soak line, so the soak's musts could not see it.

**Fix (`StandWaitLane.cs`, rules `StandWaitLaneCore.cs`).**
- Bug fix inside `standwaitlane`: both the door nearest the waiter and the door nearest its goal are read; the named door is the first with a holder taken.
- Push accounting: after standwaitfix's push, each lane holder counts as taken (a `BePushed` queued or a push running, `SwfPushTaken`, now shared with `PushAcceptedLast`) or not taken.
- `standwaitlaneclip` (needs `standwaitlane`; household and selected waiters `standwaitlanecliphh` too): after `kClipAfterCycles` (3) blocked cycles in a row with a holder taken (cycles 1-2 pushed it), in the cycle after yield, pass and standwaitdead had their turn and before the push, the waiter is set on a free spot just beyond the door: the far lane end of the lane nearest it, else 0.6 m further in, else 0.3 m in and 0.6 m to either side, else 1 m in (`StandWaitLaneCore.Spot`); the spot must be on the far end's lot and room, with no Sim within 0.5 m (never on a Sim), no crib within 1 m (`SwfCribNear`, now shared with standwaitdead's clip), and routable (`Route.IsPointRoutable`). Then `Route.Replan()`; on success the handler exits "follow the path" as standwaitdead's clip does; on failure the game's wait goes on from beyond the door (`kSwnClipPlanFailed`). Once per wait.
- Never: a door or a room beyond the player locked against the waiter (`CommonDoor.LockType` / `IsAllowedThrough`, `HhDoorLockedAgainst`); a room beyond with a privacy situation whose owner is inside and which holds for the waiter (`SwlRoom` with the game's `OtherSimCanIgnorePrivacy`); a walk to a Sim standing on the door's lane ends (Omar's social: passing Cristobel does not bring him to her); a waiter more than 2 m from the near lane end (no teleport for a walk); a goal that is not beyond the door (far end not nearer the goal than the near end; no goal = no clip). Holders are never moved by it. A player's order is never redirected: the waiter goes on with its own walk (clipping at portals is allowed at once).
- Off (or the waiter out of scope): compare mode, `would clip cycle N`; refusals are named (`kept (<reason>)`).
- A `standwaitlane:` line of its own (with `standwaitlog`, same line cap) carries the waiter, goal, end, door, lane cycles and longest run, holder pushes taken of asked, the clip, and each holder with its interaction and position. `StandWaitLaneCheck result` returns the last one; `ends:<Sim>` names the lane ends of the door nearest a Sim (repro gate).
- Counters 6044 clipped, 6045 would clip, 6046 kept (once per wait), 6047 clipped but the replan failed (`fixes-6044`).

Of the soak waits this would have changed: Rosemarie GussyUp (1 m from the door, mirror beyond, Martina in the doorway: a spot further in or to the side). Not Omar (walk to the holder: `standwaitsocial`'s case, household exempt there), not Martina (3 m from the door, the near lane end held by Christopher, her target on the far one).

**Pre-mortem.**
- The spot is beyond the far lane end, inside the room the waiter was going to. A spot that is routable but boxed in (behind a tub) makes the replan fail: counted (6047), the waiter waits there instead of in the doorway; EA's timeout still ends it.
- A holder that is the waiter's mutual partner (both waiting on each other): standwaitfix's mutual rule acts in cycles 1-2; only if neither moved does the clip come. The clipped one walks on; the other's next replan sees its lane end free.
- Clip visible on screen: a portal pop, as at stairs and ladders (allowed at portals). No fade (same as standwaitdead's clip in this handler: no yield inside the route callback).
- Two doors side by side: the lane nearest the waiter is used; the side check (goal beyond) refuses the wrong door.
- A Sim carrying a child (Christopher's `PutCarriedChildInCrib`) clips with the child; the crib rule only keeps the spot out of a crib.
- Plan from the spot: `PlanFromPoint` replaces the stand-and-wait route's failed plan with another failed one when it fails; the game's next cycle replans from where the Sim stands, as before. One plan per blocked cycle at most (bounded by EA's cycles).
- A holder whose own story or task keeps it on the lane end (Omar reading to Martina) is not this rule's: readlane steps the parent off; standwaitlaneclip keeps out when the goal lies on the waiter's side.
- Caught exceptions count in 6043 (the cycle runs on as without the rule).

**Static review (2026-12-11).** Gating: the clip acts only with `standwaitlaneclip` (which reads `kStandWaitLane` too), the lane rule's `on` for this waiter (standwaitfix + scope + standwaitlanehh) and, for household and selected waiters, `standwaitlanecliphh`. Loops: lanes <= 4, spots 5, once per wait; `LaneRun` resets on any cycle without a taken holder or with a plan that succeeded. Order: door null/destroyed/kind checked before `PortalComponent`; lock and privacy before geometry; the spot search only when every other rule allows; compare mode never plans (no side effect); the plan from the spot comes before the move, so a failed plan moves nobody. Spot rule `SpotOk` (room, Sim, crib, 0.3 m from the start, routable) checked offline with 6 more hand mutants. No new hook (standwaitfix's cycle hook, installed from ApplyTuned). No EA value tuned. Propagation: standwaitdead's crib test now uses the shared `SwfCribNear`; the push-taken test is shared with `PushAcceptedLast`. Same shape elsewhere ("a push asked of a Sim busy in place is silently dropped"): `clipwait` (ClipWait.cs) already treats it as the reason to clip after the grace; listed as a lead for any other caller that counts `PushSims` asks as pushes.

**Checks (no game).** `node tools/selftest/standwaitlane/run.ts`: the clip rules (soak case clips; lock, privacy, walk to holder, reach, side, no spot refuse; due only after the push cycles, once) run against 12 hand mutants (each guard dropped, the order swapped, off-by-one reach, a level goal, twice per wait, one cycle short, no pushes first), all caught; spot geometry. In game: `StandWaitLaneCheck run` (adds the clip and its controls).

**Soak socialdoor1211 (2026-12-11, phase-20261211-0647; this branch under fix/socialdoor-1211).** Two clips fired. The line's `at` is where the waiter stood at the wait's end, so after a clip it equals the spot: that read as "the clip went to the waiter's own place", but the routefail lines show real moves: Christopher BrushTeeth from 932.2,58.0,1203.7 (hall, room 9) to 932.4,58.0,1201.5 (room 15), MopPuddle from 932.8,58.0,1202.1 (room 15) to 932.4,58.0,1203.5 (room 9, plan ok). Two changes: (1) the clip part now says `from <start> to <spot>`, and `StandWaitLaneCore.SpotOk` refuses any spot within `kClipMinMove` (0.3 m) of the waiter (a guard, never seen); (2) BrushTeeth's clip landed in the bathroom but his replan failed `NoPath`, blocker Omar (the same holder, in the doorway, on the sink's way), so he waited on there. The route is now planned from the spot first (`Route.PlanFromPoint`, the game's own call); only when that succeeds is the waiter moved and the handler exits "follow the path", else the wait stays EA's (`kept (no way on from the spot)`, counter 6047, once per wait in 6046). Martina's Bed_BeReadToSleep waits (12.5, 21.3 sim-min, `holder pushes taken 0 of 13, clip kept (goal not beyond the door)`): the holder is Omar idling in Bed_ReadToSleep on the lane end while Martina walks to her bed. That is readlane's case exactly (ReadWalk.cs on test/merged-1210h, docs/686 §22.8: the story's parent idling within 0.5 m of a portal lane end while the child's transition is to the bed steps off to a free spot in its room); readlane was not in that package. The clip rightly refused: her bed is on her side of the door. No extension built.

**Repro `standwaitlane-force` (redesigned).** The Go Here version went HOLLOW twice: two walks meeting at a door do not deadlock live. The soak's shape is a holder busy in place on a lane end and a waiter whose plan was made while the lane was clear. Map: bathroom with a floor mirror (`MirrorFloorCountry`, facing the door) whose user spot is the door's inner lane end, a toilet beside it, a 4-row hall. Per arm: Ina (bathroom, beside the mirror) gets her own Practice Speech, Oz (4 m down the hall) his own toilet visit right after, so his plan sees the lane clear and he arrives after she stands there. Case check: Practice Speech is no `IBePushedCanCancel` and Ina does not route, so EA's push, the door's step-away and standwaitfix's push all leave her; the people-free plan fails on her footprint; only her stopping or EA's 20 sim-min timeout ends the wait. Gates: doors, Sims on their tiles, Ina on a lane end in PracticeSpeech (`ends:`), else HOLLOW. Arms: off (lane cycles, no pushes), lane (pushes asked, taken 0, would clip), clip (`end clipped through the door (lane ends held)`, plan ok). Package `--on kStandWaitLane,kStandWaitLaneHousehold,kStandWaitLaneClip,kStandWaitLaneClipHousehold`.

## 7e. A social's starter and its partner on the lane end (`standwaitlanesocial` / `standwaitlanesocialhh`, 2026-12-11, `fix/socialdoor-1211`, built from code, default off, NOT RUN)

**The two waits §7d did not cover (lnsoak1211, `phase-20261211-0457`).**
- Omar `SocialInteractionA`, 21.1 sim-min, at 932.0,58.0,1203.3 (hall, room 9): goal 932.4,58.0,1202.5 = his partner Cristobel's position, `target Sim ... room 15` (the bathroom); Cristobel stood in the doorway of `DoorSingleCountry 0x4FC00534D025B50` the whole wait. Every replan `FailedBecauseDestinationPortalLocked`; standwaitsocial: 4 failed people-free passes, `exempt (household)` (standwaitsocialhh off). §7d's clip would keep it: "its walk is to a lane holder".
- Martina `SocialInteractionA`, 23.7 sim-min, at 937.8,55.0,1202.9 (room 0): goal 934.3,55.0,1202.0 = her partner Rosemarie (room 14), who stood on the far lane end of `DoorSingleColonialContemporary 0x4FC00533DD168C0`; Christopher (his own `PutCarriedChildInCrib` wait) stood on its near lane end. Replans 1-2 ms, all `DestinationPortalLocked`; 5 failed passes, `exempt (household)`.
- Code 18 [verified, decompiled `RoutePlanResultType`]: the native plan result 18 is `FailedBecauseDestinationPortalLocked` (0 Unknown, 1 Succeeded, ..., 16 NoPathToDestination, 18 DestinationPortalLocked); the `routefail job ... result 18` lines are the same answer. Martina's plans out of the bathroom (lines 9565/9567, `kind foreign`, `nodes 0 in 0 plans`, `door asks 1`) are the plans her partner's task makes for her (`RouteSimsToSocial`, see below) while she stands at 932.4,58.0,1202.5 in the doorway and Rosemarie (GussyUp waiter) stands on the hall lane end: the planner refuses the start portal before it expands a node, so `PlaceSocial` returns false and the social ends with no walk (no route, so no stand-and-wait of her own). That is the GussyUp wait's other half; §7d's clip of Rosemarie is the answer there.

**What EA does [verified, decompiled `Sims3.Gameplay.Socializing.SocialInteraction`].**
- `BeginSocialInteraction` -> `SocialRouteA` (starter's task): `LockSimB` pushes the partner's `SocialInteractionB`; then only on another level, or farther than `kSocialRouteMinDist` (5 m) from a partner not routing, a walk to a `RadialRangeDestination` ring round the partner with `route.SetValidRooms(partner lot, { partner.RoomId })`; otherwise a turn in place (also when the partner is inside a `PortalAction`).
- The partner's `ReceiveSocialInteraction` waits for that first step (`mbInitialRoute`), then `SetupTwoPersonSocial`: `Route.IsOkToIdleAtCurrentLocation(partner, radius = mSocialDist / 2)`; `TooCloseToWall/Object` -> a step aside (`Sim.Wander`, the partner's room); `InDoorWay`, wall or object -> a `SocialJigTwoPerson` placed by `GlobalFunctions.FindGoodLocationNearby` (same room, then the starter's spot, then adjacent rooms) and both walk to its slots; else `PlaceSocial` -> `RouteSimsToSocial`: the starter's walk to a ring at the social's distance round the partner, again `SetValidRooms` with the partner's room (on a non-world lot), planned in the partner's task, and a turn for the partner. The starter walks that plan (`actor.DoRoute(mRoute)`) after the partner reached `SyncLevel.Routed`; the partner stands in `SocialInteractionB` until then.
- So EA's social route never targets the person directly and never picks a jig spot unless the setup judged the partner's spot bad; the ring is always limited to the partner's room. EA's only doorway answer is that one setup test (`InDoorWay` is used nowhere else in the game). Once it passed, nothing re-checks: the partner holding the lane end of the door to its own room makes every replan `DestinationPortalLocked`, and `PushSimsStatic` never moves a Sim in an interaction (§7d). `SimRoutingComponent.DoRoute` with a failed plan fails at once (no replan), so even the jig path cannot help after the fact: the starter's slot plan is made while the partner still holds the lane.
- Whether the setup test missed Cristobel (the native idle check, radius `mSocialDist / 2`) or she reached the doorway after it ran is not in the log [inferred: the goal is her exact spot, so `PlaceSocial` ran, not the jig].

**Fix (`StandWaitLane.cs` `SwnSocialClip`, rules `StandWaitLaneCore.Social` / `ClipSocial`).** Inside §7d's clip, when its answer is "a walk to a lane holder": if the waiter runs a plain `SocialInteractionA` (exact class, no `SocialJig`), the holder is its target running the `SocialInteractionB` of this social (exact class, target = the waiter), and the partner's `RoomId` (EA's ring room) is the room of the door's far lane end and not of the near one, then passing the door does bring the starter to its goal: the walk-to-holder and goal-side answers are replaced by that room test. Everything else of the clip holds, in order: a door or room beyond locked against the waiter by the player (never bypassed), a privacy situation beyond whose owner is inside (never entered), the 2 m reach from the near lane end (no teleport for a walk), a free spot (no Sim within 0.5 m, no crib within 1 m, routable, same lot and room), once per wait, after `kClipAfterCycles` held cycles. Then `Route.Replan()`: from inside the partner's room the ring needs no portal. The partner is never moved; a player's order is never redirected (the starter goes on with its own walk; clipping at a portal is at once).
- Switches: `standwaitlanesocial` (needs `standwaitlaneclip`, which needs `standwaitlane`; read through `ShortcutOn`), household and selected starters `standwaitlanesocialhh`, read only after the base; the clip itself still needs `standwaitlanecliphh` for them. No hook of its own: it runs in standwaitfix's cycle hook, installed from ApplyTuned only when standwaitfix is on at load.
- Off: compare mode, `standwaitlanesocial off: would clip cycle N` on the `standwaitlane:` line; refusals `standwaitlanesocial kept (<reason>)`. Counters 6048 clipped by this rule, 6049 would, 6050 kept (once per wait), 6051 spare (`fixes-6048`); errors in 6043 as the rest of the lane rule.

Of the two soak waits: Omar would be clipped (0.4 m from the hall lane end, Cristobel's room 15 beyond, spots further into the bathroom more than 0.5 m from her). Martina not: 2.5 m from the near lane end (`too far from the door`; a clip from there is a teleport of a walk) and Christopher stands on it. Her wait ends as before by EA's timeout, or earlier by `standwaitsocialhh` (2 failed people-free passes; existing switch, off in the soak) [inferred: the same `exempt (household)` tail on both lines].

**Pre-mortem.**
- The partner stands on the far lane end, not in the door: every spot within 0.5 m of her is refused; spot 1-4 (0.6-1 m in, or to a side) remain; a 1-tile bathroom may have none: `kept (no free spot beyond)`, EA's wait as before.
- The ring round her in her room may be cramped (tub, toilet): the replan fails (6047), the starter waits inside the room instead of the hall; EA's timeout still ends it. The partner then stands between him and the hall: his later walks out need her lane end too [inferred; the next social or her own walk frees it].
- She leaves the lane end in the same cycle (her `SocialInteractionB` ends): the clip has already happened; the replan from beyond still reaches the ring or `ContinueAndFollowPath` follows a plan to where she was. Harmless.
- A social started by the player (Omar selected, user-directed): the starter's own walk continues through the portal; no redirect. Privacy beyond: refused when it holds for him.
- NPC starters: `standwaitsocial` (on by default) gives up after 2 failed passes; the clip is due after 3 held cycles, so which comes first depends on when the passes fall. Both end the 20-min wait; the clip keeps the social.
- Rooms: `Sim.RoomId` of a Sim in a doorway is the room EA used for the ring (the routecause line read room 15 for Cristobel); the near and far ends' rooms come from `World.GetLotLocation`. An unknown room (-1) refuses.

**Static review (2026-12-11).** Gating: acts only after §7d's clip computed `kClipToHolder` and only when `standwaitlanesocial` (and for household/selected starters `standwaitlanesocialhh`) is on; the clip's own `on` (standwaitlaneclip + hh) still decides the act. Loops: none added. Order: null checks (`as`, `HasBeenDestroyed`, `InteractionQueue`) before use; lock and privacy before reach and spot (`ClipSocial` reuses `Clip` with the same order). Exact types only (no subclasses such as pillow fights, pool socials). No tuning value changed; no teleport for a walk (2 m reach); never on a Sim or in a crib (shared `SwnSpot`). Propagation: rule `tools/static/room-limited-route.astgrep.yml` (a route limited to a target's room, `SetValidRooms(lot, { x.RoomId })`) finds 44 sites in the decompiled game; the two social ones are this fix. Those whose target can be a Sim standing still are leads, not built (the rule here reads the social pair only): `PerformanceCareer.cs:1084`, `PhotographableUtil.cs:48`, `OccultImaginaryFriend.cs:109`; the rest target objects, which never stand on a lane end.

**Checks (no game).** `node tools/selftest/standwaitlane/run.ts`: 16 social rule checks (Omar clips; not a starter, a jig, not the partner, the partner's room on the waiter's side, in a third room, a one-room lane, unknown rooms; lock, privacy, reach, no spot) and 14 hand mutants (each guard dropped, unknown room passes, one-room lane passes, wrong order, the walk-to-holder or side test kept), all caught; the §7c/§7d checks unchanged PASS. In game: `StandWaitLaneCheck run` adds `social clip=` and its controls. Held job `socialdoor1211` (Collins IP soak, lnsoak format, package `--on kStandWaitLane,kStandWaitLaneHousehold,kStandWaitLaneClip,kStandWaitLaneClipHousehold,kStandWaitLaneSocial,kStandWaitLaneSocialHousehold`): a natural case shows `standwaitlanesocial: to the partner's room` on a `standwaitlane:` line and 6048 > 0; no forced repro (fix-repro-check EXEMPT with the reason: EA's own setup moves a partner it judges in a doorway, so a placed partner may not hold the lane).

## 7f. Idle Sims on a door's lane end step aside (`laneidlenudge` / `laneidlenudgehh`, 2026-12-11, `fix/laneidle-1211`, built from code, default off, NOT RUN)

**Why one rule.** §7c-§7e and readlane (§22.8, on the merged test branch) each fixed one holder: a story's parent (`Bed_ReadToSleep`), a social's partner, a mirror user. The holder tally of the 12-10/12-11 runs' `standwaitlane:` lines: `Bed_ReadToSleep` 5, walking 3, `ReactionInteraction` 2, `SocialInteractionB` 1, a player's order 1, `Fridge_CleanOutBadFood` 1. Other leads: bathing a large dog, TeachToWalk, woohoo in a small bathroom, Mirror PracticeSpeech. The common shape is a Sim busy in place on a lane end, which the game never moves.

**What EA does [verified, decompiled].**
- `Door` / `NonAnimatedDoor.DoAdditionalLaneChecks` pushes Sims within 0.5 m of a lane's two slots that are not routing, and only when a Sim arrives at the door after a plan that succeeded. The push is `RoutingComponent.PushSimsStatic`. It drops Sims in a conversation, and it queues `BePushed` only for a Sim with no interaction or an `IBePushedCanCancel` one (§7d).
- A standing Sim's footprint fails the lane-end cell test of every plan through that door. The answer is `FailedBecauseDestinationPortalLocked` with no callback lock (§7a, [verified bytes]).
- `Sim.LoopIdle` starts the standing idle loop. EA's in-place waits call it inside their wait loops. `Bed_ReadToSleep.Run` calls it every tick while the child walks to the bed. `Conversation.BeginJoin` calls it every tick, and so do `TeachToWalk`, `SimQueue`, `GoHereWith`, seesaws, bars and stylists. Sibling rule `tools/static/idle-wait-loop.astgrep.yml` finds 32 such loops in 25 files. `SocialInteraction.ReceiveSocialInteraction` (the partner's `SocialInteractionB`) calls it only once, before its `Sleep(0)` wait for the starter.
- EA has one doorway test, `Route.IsOkToIdleAtCurrentLocation` (`InDoorWay`). Only `SetupTwoPersonSocial` uses it, once (§7e).

**Trigger: the failed plan, not the start.**
- I chose the alternative trigger. A plan that fails `FailedBecauseDestinationPortalLocked` with no door locked during it (`RclNoDoorLock`) marks the Sims within 0.5 m of a lane end of the doors nearest its start and goal (`RclNearestPortal`, standwaitlane's door test). Sims routing through are not marked (`SwnWalking`).
- The marked Sim acts at its next `Sim.LoopIdle` on its own task (`LoopIdleHook`, before the idle). That is the safe point.
- Why this trigger and not "every stationary start on a lane end":
  - Cheaper. Nothing runs until such a plan fails, which is rare. A start test would scan the lot's portals at every `LoopIdle`, and several wait loops call that every tick.
  - More robust. A Sim idling in a doorway nobody needs is left alone (immersion). The mark names the blocked Sim, so a social partner waiting for exactly that Sim can step for it.
- Hooks: two existing ones, `RouteFailLog.RflPlan` (every plan) and the single `Sim.LoopIdle` swap. Each gets one static test, `sLinOn`, read once from `ApplyTuned` at load. Off at load, nothing runs. On at load and switched off later (an A/B arm), it runs in compare mode: "would step" is counted and nobody moves.

**The step (`LaneIdle.cs`, rules `LaneIdleCore.cs`).**
- The marked Sim walks to a candidate spot:
  - on rings of 0.6, 0.8 and 0.95 m, the direction away from the lane end first, then 45-degree turns;
  - in its own lot and room (`World.GetLotLocation`);
  - at least 0.75 m from every lane end of the lot's portals on that floor (petrelax's `PrxLaneEnds`);
  - with no other Sim within 0.5 m, no crib within 1 m (`SwfCribNear`), and routable.
- The plan is `PlanToPoint` with EA's push options (`SetValidRooms` of its room, `DoRouteFail` off), at most 4 plans. A planned walk longer than 1.0 m is refused. Then `Sim.DoRoute`.
- The interaction goes on and nothing is cancelled. The Sim never teleports, never goes through the door, never ends on a Sim or in a crib.
- EA's own helpers: `Route.PlanToPoint` / `SetValidRooms` / `Sim.DoRoute` are the parts of the game's push plan. `Sim.Wander` (EA's social bump, 0.35-0.5 m) picks a random point and cannot keep lane ends or cribs out.
- Not moved:
  - a mark older than 3 sim-min, or a Sim already 0.5 m off the marked end;
  - a routing Sim;
  - the Sim of a privacy situation (`SwnInPrivacy`);
  - household and selected Sims while `laneidlenudgehh` is off;
  - a Sim synced (`SynchronizationLevel` Started..Completed) to anyone but the blocked Sim. This leaves jig and social placements and TeachToWalk's adult alone;
  - a Sim not in `StandingPosture`;
  - a Sim that stepped in the last 5 sim-min.
- Player's orders: the step is taken only if it is under 0.5 m and in the same room (0.45 m ring, planned walk < 0.5 m). I chose that over excluding orders: the order is not redirected, only shifted in place.
- Reported, not moved: a Sim bound to an object slot (mirror, sink, tub, a bed slot) or waiting in a loop with no `LoopIdle` (`ReceiveSocialInteraction`'s wait) never reaches the safe point. When the same Sim is marked again 2 sim-min after the first mark, one `laneidlenudge: no idle point: <Sim> (<interaction>) ...` line is written (6963).
- Counters 6958 marked, 6959 stepped off, 6960 would (compare mode), 6961 kept by a rule (the line names it), 6962 no spot or walk stopped, 6963 no idle point, 6964 exempt (household), 6965 errors (`fixes-6958`). Lines are capped (20 a minute, 300 a session). `LaneIdleCheck run|result`.
- Relation to the older rules:
  - It complements standwaitlane: standwaitlane still names and pushes holders, and the push is still refused by busy Sims.
  - It does not replace §7d's clip of the waiter.
  - readlane (§22.8) is the special case of this rule for the story's parent. It stays on its branch, and the two do not stack on one Sim (each steps it off once; the second finds it off the end).

**Pre-mortem.**
- The holder stands in a 1-tile hall or bathroom. No candidate clears 0.75 m, so it is `kept, no free spot` (6962) and EA's wait goes on. standwaitlaneclip may still clip the waiter.
- The holder idles on the lane end again (EA's next walk ends there). The 5 sim-min cooldown stops back and forth, and a later failure marks it again.
- A social partner (`SocialInteractionB`) steps while its starter is already walking to a ring round its old spot. This only happens when the starter is the blocked Sim, whose plan was failing anyway, and its next replan aims at the new spot. A partner synced to a third Sim is never moved.
- The step itself happens inside `LoopIdle`, so the frame depth grows by `DoRoute`. readlane does the same at the same point (LoopIdleHook keeps the chain to two frames). The walk is not caught, so a reset unwinds the Sim.
- A mark taken while the holder walks by is not possible (`SwnWalking`). A mark on a Sim that later leaves is dropped by the off-end test.
- A Sim on a lane end of a door that is not the one in the failed plan (third door) is not marked. Only the start's and goal's doors are read (§7d's lesson).
- Pets: only a `StandingPosture` Sim steps. Pets whose standing posture is another class are kept (`not standing`).

**Static review (2026-12-11).**
- Gating: the switches are read at load (`sLinOn`) and again at the step (`laneidlenudge`, `laneidlenudgehh`).
- Loops: candidate loop bounded (24 candidates, 4 plans), lane loop bounded (4 lanes x 2 ends), mark table capped at 64, step table at 256.
- Order: null and `HasBeenDestroyed` checks come before use. The task check (`Simulator.CurrentTask`) comes before consuming the mark, so a sync partner's `LoopIdle` call on another task leaves it for the Sim's own.
- `ResetException` is rethrown. No tuning value is changed and no EA method is replaced.
- Household: `IsPlayerSim` (household or selected) needs `laneidlenudgehh`.
- Player locks: the step stays in its room, so it never passes a door. A plan with a door locked during it (`LockedDoorsDuringPlan`) never marks anyone.

**Checks (no game).**
- `node tools/selftest/laneidle/run.ts`: decide, spot, walk and ring checks, with 18 hand mutants (each guard dropped or loosened), all caught.
- In game: `LaneIdleCheck run`.
- Repro `laneidle-force`: readlane-force's staging, the parent in `Bed_ReadToSleep` on the bedroom door's lane end while the child walks to the bed. Arms: off, then `laneidlenudge` + hh. The package is built `--on kLaneIdleNudge,kLaneIdleNudgeHousehold`.
- Held jobs: `laneidle1211force` and the Collins IP soak `laneidle1211soak`.

## 8. Sims share stairs, doors and ladders and walk through each other (`sharelanes`, `laddershare`, `simpass`, `angleentry`; 2026-11-21, `feat/sharelanes-1121`, built, default off; storms s444-s495, see §8.7)

A player's wish: Sims may use the same stairs and doors at the same time in both directions and enter stairs and
ladders at an angle; clipping through each other is fine, waiting is not. No teleport, nothing unstable. `ShareLanes.cs`,
rules in `ShareLanesCore.cs`, counters 4364-4389, check `ShareLanesCheck run | result | lot`, selftest
`tools/selftest/sharelanes`, repro `sharelanes-check`. Each behaviour has a household switch; all off.

### 8.1 How the game serialises a portal [verified, decompiled `Sims3.Gameplay` unless marked]

- **The lane table.** `PortalComponent.mLockedLaneIndices` maps a Sim to the lane it holds (index, start slot, end
  slot). `PortalAction.PerformAction` calls `LockRoutingLane` when the Sim begins the sub-path that *ends* at the
  portal, so a lane is held for the whole approach, not only the crossing. `GetFreeRoutingLane` walks the start slots
  nearest first and refuses a lane when the first holder of that lane entered at another slot (or it is an elevator
  lane): **same direction shares, opposite direction waits.** Then come the portal's `DoAdditionalLaneChecks` and
  `IsLaneUnobstructed`; a lane that fails only those is still handed out as a fallback when no lane passes.
- **The wait.** With no lane, `PortalAction` inserts `WaitForLaneAndPlantToItRouteInterruptCallback`: the Sim walks to
  a spot 0.75-3 m from the portal (45 degree cone, same room) and `AcquireLaneRouteAction` asks again every 0.25
  sim-minutes for 20 sim-minutes, footprint on. Portals with `NoLanesAvailableFailsRoute` fail the route instead.
- **Lanes.** Stairs: routing slots / 2 lanes (2 on the stairs logged), lane test ignores Sims. Doors: one lane per
  door leaf (a single door has **one**), `DoAdditionalLaneChecks` pushes standing Sims off the lane ends and waits for
  them. `NonAnimatedDoor` (gates, arches): as doors, open state instead of a leaf. Ladder: 2 lanes, lane test ignores
  Sims.
- **What several Sims on one lane touch.** The table is keyed by Sim. `Door.Open` / `Close` count users per leaf
  (`mUseCount`, close alarm at 0), so two directions keep the door open until the last Sim is through; only the swing
  side is the first opener's. The use list is per Sim. `OnSimRouteActionsFinished` and `FreeRoutingLane` are per Sim.
  The stair walk is native and per Sim: `RouteManager_BeginPortalRouting 0x74D720` -> `0x955FB0` drops the Sim's
  locomotion body, makes a new `Locomotion/AnimatedSimStairsBody` (0x160 bytes) and initialises it in `0x8555E0` from
  the spec (stair object, lane, the two slot positions, direction); `0x844BE0` tests the geometry only. No lane
  occupancy is read there **[verified in the decompile of those three functions; callees below depth 2 not read]**.
  The script side keeps one sleeping task per Sim (`mSleepingTasks`). So nothing but looks depends on one Sim per
  lane; the direction test is a presentation rule.
- **The ladder has a second gate.** `Ladder.LadderPortalComponent.OnPortalStart` runs the interaction
  `PortalClimb`, whose `Run` first waits for its turn in `Ladder.Line` (`SimQueue`, wait where you stand, at most 3
  Sims, 30 sim-minutes; a fourth Sim gets `ObjectInUse` and a route failure). One climber at a time, the others
  stand on the lane ends: the standing Sims of docs/183 §9. The climb enters the state machine `ladder` with the
  ladder as an actor **[inferred: two Sims in that machine at once are not known to be safe; not run]**.
- **Standing Sims close a portal for planning** only in a plan with "blocked by people" (the obstacle stand-and-wait
  sets it): `PortalEdgeCost 0x634500` -> `0x6338A0` (docs/183 §9). All 8 `ladderfoot:` lines of the storms are
  `Replan`.
- **Sims in the way.** `SimSteeringAdaptor.HandleEventEncounteredObstacles` skips every obstacle while the Sim's
  `ShouldIgnoreAllObstacles` timer runs and then inserts no wait (unless the event forces a replan). The game starts
  that timer itself after a portal with a Sim within 0.15 m (`EndOfPortalInvicibilityDuration`, 5 sim-minutes) and
  after a wait in a crowd. The crossing itself (`PortalTraversalAction`) already runs with avoidance off.
- **The approach.** Stairs (`PortalAnimateThroughAction.DoPortal`): the route's first sub-path is the native plan to
  the lane's start; when the Sim did not get the planned lane, or the lane says `ForcePortalPlan`, the game replaces
  it by `GetPathToLane`, a plan to the slot's point with no facing. The walk to the lane start uses the stop
  animation; then `OnPortalStart` -> `StartStairTraversal`. In `0x8555E0` the body **sets the Sim's transform itself**:
  position = the spec's begin position, facing from the two lane ends (`0x860460`, vtable `+0x30`); when the body
  cannot be made the Sim is set to the end position (result 2, "skip"). So the stair walk does not need the Sim to
  arrive facing the stairs, but it does need it at the lane's start point: starting elsewhere would be a jump.
  Ladder: `GetPathToLane` plans to the *slot* (`PlanToSlotNotPosition`), which carries the slot's facing; the climb
  up then sets the Sim's position and facing in script (`RoutingSlot_3`), the climb down plays from where the Sim
  stands and only places it at the bottom.

### 8.2 Measured (storm logs, read-only)

316 logs of 2026-11-20/21 (`phase-2026112[01]*`), 100 `standwait:` lines in 49 of them (the line exists only with
`standwaitlog`):

| Who | Waits | Sim-min standing | Of them plan `DestinationPortalLocked` |
|---|---|---|---|
| household / selected | 39 | 565.7 | 26 waits, 422.1 sim-min = **75%** |
| other Sims | 61 | 1102.9 | 52 waits, 1015.6 sim-min = **92%** |

Runs s420-s431 alone (12 logs, 5 lines): household 3 of 4 waits, 35.7 of 40.8 sim-min (88%). Most household lines
are at 927.5,58,1203-1205, the foot of Colonial Casa's ladder, and say `would pass` / `pass`: a plan without people
succeeds, so standing Sims were the lock. Failed-plan lines in the 316 logs: `DestinationPortalLocked` 752 of 4,037.

**Not measured by any log so far:** the lane wait of §8.1 itself (no line, no counter). Counters 4370-4374 and
`lanewaitlog` do that from now on, switch off or on.

### 8.3 What is built

| Switch (+ household) | What it does | The game's own step it uses |
|---|---|---|
| `sharelanes` (`sharelaneshh`) | A lock the game refused on stairs, a door, a gate or a ladder only by the direction test is searched once more: nearest start slot first, lanes held from the other end count as free, the portal's extra checks and obstruction test run as in the game, its fallback lane is kept. Exact types only (`StairsPortalComponent`, `DoorPortalComponent`, `NonAnimatedDoorPortalComponent`, `LadderPortalComponent`); elevators, spiral stairs, turnstiles, tomb doors, ropes, pools keep the table. | `GetFreeRoutingLane`'s own order and checks; `LockRoutingLane` then enters the Sim as always (door count, use list). |
| same | A blocked stand-and-wait cycle whose plan says `DestinationPortalLocked` plans without "blocked by people" on the first such cycle (then every 3rd); success = only people closed it, the Sim walks on with the ignore-obstacles timer. Failure = a real lock, the wait goes on (counter 4377). Not with a Sim other than the partner at the route's end. | the pass step of `standwaitfix` (§3 rule 2), without waiting for cycle 2 and without that switch |
| `laddershare` (`laddersharehh`) | `SimQueue.WaitForTurn` answers "your turn" for a `PortalClimb` on its ladder's own line; the Sim is not entered in the line. | none: this drops a wait the game has. Own switch because of the state machine question above. |
| `spiralshare` (`spiralsharehh`) | Spiral stairs (`StaircaseSpiralPortalComponent`, exact type): the `sharelanes` search for its one lane, and `SimQueue.WaitForTurn` answers "your turn" for the staircase's walk (`UseInternal`) on its own line. Both are needed: the Sims in the line hold the lane from their end, so the Sim coming the other way waits for the whole line (7.2 and 12.0 sim-min in s465 / s469, the only lane waits left with the other pairs on). The railing slide keeps its line. Counters 4390-4397. | `GetFreeRoutingLane`'s own order and checks; the line: none, a wait the game has is dropped |
| `simpass` (`simpasshh`) | Only Sims in the way (toddler or older), none within 0.6 m of the route's end, walker not already ignoring: `StartIgnoringObstacles(kSimPassMinutes = 3)`, then the game's handler runs and skips them. **At once** (at the obstacle event, or `ContinueAndFollowPath` at a wait that still starts) only near a portal; anywhere else the wait begins and its first cycle after `kClipGraceMinutes` ends it the same way (§8.8). | `StartIgnoringObstacles`, the game's exit from a wait in a crowd |
| `angleentry` (`angleentryhh`) | Stairs: when the Sim got its planned lane, the first sub-path is replaced by `GetPathToLane` (kept when that plan fails). Ladder climbed from below: `GetPathToLane` gets the lane without `PlanToSlotNotPosition`, so the game takes its point plan. Climb down: unchanged. | the game's own replacement approach for a lane that was not the planned one |
| `lanewaitlog` | `lanewait: <Sim> <scope>, <interaction>: <Type> 0x<id> (<kind>), X sim-min from the refusal, got a lane / gave up, held then by: ..., at x,y,z` | log only |

**Scope.** Without the household switch a household or selected Sim (`Fixes.HouseholdExempt`) is exempt as the
arriving Sim, and a lane it holds from the other end stays closed for everybody; `simpass` needs the walker and every
Sim in the way in scope; `laddershare` the climber and everybody in the line. The storms' waits are household Sims,
so test arms need both switches of a pair.

**Off = compare mode.** The hooks are always in: refused locks by cause, lane waits and their length, what each
switch would have done.

**Why spiral stairs can share [verified, decompiled].** The walk is one interaction per Sim with its own state
machine and the Sim as the only actor (the slide alone names the staircase as an actor); it places the Sim at its
animation events and at the end. The staircase keeps nothing per walker but the table and the use list, both per Sim;
the route's end frees the lane and takes the Sim off the use list whatever the walk did. The lane's extra check only
pushes Sims that stand on a lane end and are not routing. On stacked spiral stairs the game itself moves a walker
onto the next staircase without that staircase's lane or line, so two Sims on one spiral staircase in opposite
directions already happen. What is new is the look: Sims walk through each other on the steps. The line's cap (three
Sims, the fourth fails with "object in use") goes with the line. Two storms with the pair on next to the other
four pairs (s478, s479, 2026-11-22; counters read in s479 only): line skipped 15, no spiral lock refused at all (nobody
stands in the line holding the lane), lane waits 0, errors 0; both runs no crash, no script error, route failures as in the four runs without it
(138 / 151 against 118-160). Two runs do not show the wait gone (the four runs without it had no lane wait
either); by eye not checked.

**For seamless doors both `sharelanes` and `simpass` are needed:** the lane is shared, but a Sim walking up to the
door still meets the one coming out of it as an obstacle.

### 8.4 Not built, and why

- **Entering stairs from the side (cutting the corner past the lane's start point).** The stair body places the Sim
  at the spec's begin position when it starts (§8.1). A begin position other than where the Sim stands is a jump; a
  begin position off the slot is untested geometry for `0x844BE0`. Needs a native change (blend from the current
  transform) and live runs; not safe from script.
- **The stop animation at the lane's start.** `DoPortal` adds `UseStopAnim` unless the portal object is an
  `IPortalIgnoreStartStopAnim`. Dropping it means rewriting `DoPortal` or changing the flag in `PerformRoute`
  for these actions; whether the stair body takes over a Sim that has not stopped is not known. Left as is.
- **The ladder climb down from an angle.** It plays from the Sim's own transform; a wrong facing would walk the
  animation off the ladder until the event that places the Sim. Keeps the slot plan.
- **The endpoint test in the native search** (`0x6338A0` ignoring Sim footprints for these portals): needs a native
  build (MSVC, not on this machine). The script side covers the logged cases: every one is a replan with "blocked
  by people" inside the stand-and-wait, which `sharelanes` now retries without people at once and `simpass` mostly
  never reaches.

### 8.5 Limits [inferred unless marked]

- `angleentry` on stairs changes the look only if the native approach sub-path carries an end facing that the point
  plan lacks. Not checked in the native code. It costs one more short plan per stair use. Compare by eye.
- A shared fallback lane (a Sim on a lane end) comes back with "not the preferred lane", as in the game: the door
  action then replans the three sub-paths around the door and replans after it.
- `would share` (4368) counts refused calls, and a waiting Sim asks every 0.25 sim-minutes: read waits from 4370.
- `simpass` makes the walker unpushable while its timer runs (the game's rule for an ignoring Sim).
- Two Sims ending a stair walk on the same slot is what the game already has for same-direction sharing; its own
  0.15 m rule then starts the ignore timer.

### 8.6 Checks (2026-11-21, no game) and run plan

- `node tools/selftest/sharelanes/run.ts`: lane classes against the game's first-holder test (4,000 random tables),
  decision by switch and scope, the lane choice with fallback, a crossing model (6 Sims, 300 runs: the game's table
  6,329 refused steps at a one-lane door, 57 on two-lane stairs, shared 0 and every table empty at the end), portal
  pass schedule, walk-through rule, ladder rules, wait counter.
- `build-fixes.ts` builds, `refs-resolve-check` 0 unresolved.
- Live, one pair at a time, off / on interleaved, `lanewaitlog standwaitlog routefaillog` on in both:
  1. `sharelanes-check` once (off `BROKEN`, on `FIXED`, `members found=True`; the `fix_applied` lines
     `PortalComponent.GetFreeRoutingLane: ok`, `...WaitForLaneAndPlantToItRouteInterruptCallback: ok`,
     `AcquireLaneRouteAction.PerformAction: ok`, `PortalComponent.GetPathToLane: ok`, `SimQueue.WaitForTurn: ok`,
     `SimSteeringAdaptor.HandleEventEncounteredObstacles: ok`).
  2. Storms as s420 (Colonial Casa, 2-minute route storms): off arm gives the first numbers for lane waits
     (4370-4374, `lanewait:` lines). On arm `sharelanes sharelaneshh`: 4366 > 0, lane waits and their sim-minutes
     down, `standwait:` lines with `DestinationPortalLocked` end `pass` in 1 blocked cycle or carry 4377.
  3. Then `simpass simpasshh` added: `standwait:` lines with a Sim blocker gone, 4381 > 0; then `laddershare
     laddersharehh` (watch the ladder with two climbers: animation, both arrive); then `angleentry angleentryhh`
     (by eye at the stairs and the ladder foot; 4386 / 4387 > 0, 4389 low).
  4. Repros `upstairs-landing-jam`, `standwait-landing-crowd`, `ladderfoot-force` with the pairs on (the last two need agent steps and loads that are not upstream yet).
- Pass: errors 4367 = 0, no new script errors, no Sim stuck in a portal (`StairWaitEndCheck result` waits asleep 0
  after the storm), door left open with nobody near = fail (use count), no new routefail kinds or `route false`
  beyond the off arms, `gohere end` lines stay `route ok`.

### 8.7 Storm results (2026-11-22, Steam Deck, Isla Paradiso test lot)

16 route storms s480-s495 (2-minute storms, the same load and seed each time). On = `sharelanes`, `laddershare`,
`spiralshare`, `simpass`, `angleentry`, each with its household switch. Both arms had `standwaitfix`, `standwaitfixhh`,
`standwaitlog`, `lanewaitlog` and `routefaillog` on (and the combo branch's `standwaitlocked`, §7, which is not in this
file), so the table compares the lane switches on top of `standwaitfix`; `standwaitfix` itself was not switched.

| | off arms | on arms |
|---|---|---|
| lane waits (`lanewait:`) | 11 waits, about 26 sim-minutes in all | 0 |
| obstacle stand-and-waits with blocked cycles (`standwait:`) | 1 wait of 13.1 sim-minutes | 0 |
| townie waits at the spiral stair | 7-12 sim-minutes each | none |
| `sharelanes` errors / crashes | - | 0 / 0 |
| hitches of 500 ms or more | none | none |

Per on-storm on average: `simpass` acted about 55 times, `angleentry` about 270 times, the spiral stair's line was
skipped about 12 times. Earlier batches s444-s473 (after the fix for a ladder with an empty `SimQueue`, which threw in
the line hook): errors 0. Not watched by eye yet: how two Sims crossing on stairs, a door or a ladder look, and the
angled stair and ladder entry.

### 8.8 The timing rule: at once only at portals (2026-11-22, built, NOT RUN)

A player's rule: "doors and shower and stairs etc can be almost always but other things should have at least that
2 or 3 second wait". Clipping is not the standard. It binds `simpass`, `petrelax` (§11) and `clipwait` (§9):

| Where | What walks through at once | What waits first |
|---|---|---|
| Portals: doors, gates, stairs, ladders, spiral stairs, elevator lanes (`sharelanes`, `laddershare`, `spiralshare`, `angleentry`) | lane sharing as built; `simpass` and `petrelax` when the walker or a Sim or pet in its way is within `kClipPortalNear` (1.5 m) of a portal lane, on the stairs included | nothing |
| Anywhere else: open space, hallways, rooms | nothing | the game's stand-and-wait runs `kClipGraceMinutes` (2.5 sim-minutes, 2-3 seconds at normal speed), with its own replans and pushes; then `simpass`, `petrelax` or `clipwait` end it |

- **Near a portal** (`ShareLanesCore.NearLane`): the distance in three dimensions from a Sim to the line between a
  lane's two ends is under `kClipPortalNear`. So a Sim anywhere on the stairs, in a doorway or within 1.5 m of a
  lane end is near; a Sim on the floor above a door is not. The lanes of a lot are read once per 30 sim-minutes
  (`ShlLanesOf`); the world lot has none. `kClipPortalNear = 0` = the grace everywhere; `kClipGraceMinutes = 0` =
  at once everywhere (the behaviour before this rule).
- **One grace.** `kClipGraceMinutes` replaces `kClipWaitGraceMinutes` (2); all three read it.
- **Each switch keeps its own grace path.** `simpass`: `SpsObstacleCycle` in the obstacle wait's cycle hook (plan
  intact, only Sims in the way, none at the route's end) ends the wait with the game's own "continue and follow the
  path". `petrelax`: `PrxClip` in the cycle hooks of both waits. Neither needs the `clipwait` switch; with it on,
  `clipwait` takes the waits the other two leave (a Sim at the route's end, a plan that failed on people, horses).
- `petrelax` rule 2 (§11.2): routes ignore a lying pet's floor jig only when the pet lies near a portal lane.
- Counters: no free slot in the blocks. `ShareLanesCheck result` and `PetRelaxCheck result` show, per session, the waits begun away from a
  portal and left to the grace, and the walks after it. 4381 now counts only walks near a portal; 4382 the waits
  ended at their begin (near a portal) or after the grace.
- Selftests: `sharelanes` (`Timing`: the rule, the near-lane test on a door and a stair lane), `petrelax`
  (`Timing`), `clipwait` (2.5).
- §8.2 and §8.7: the lane waits, lane shares and line skips are at doors, stairs and ladders and are not touched.
  The `simpass` count of §8.7 (about 55 acts per storm) was taken before this rule; away from portals those walks
  now come after the grace.

## 10. A slot closed by furniture or a wall is used anyway (`blockeduse`, `blockedusehh`; 2026-11-22, `feat/blockeduse-1122`, built, default off; forced repro run, §10.6)

A player's wish: "if he can't get in because there's something in the way he could just go in, and bed, if one of the
sides is next to the wall just teleport him to the animation and then back". Clipping on the last stretch and a short
jump onto the slot and back are fine; ordinary walking stays real. `BlockedUse.cs`, rules in `BlockedUseCore.cs`.

### 10.1 How object use reaches a slot [verified, decompiled `Sims3.Gameplay`, `ScriptCore`, unless marked]

- `RoutingComponent.RouteToSlot` (one slot, or a list with an optional preferred slot: 735 call sites with its
  `...AndCheckInUse` / `RouteToSlotList` wrappers) makes a route, adds one slot destination (`Route.PlanToSlot`), plans
  and calls `DoRoute`. `SimRoutingComponent.RouteToUnusedPart` (beds, seats; 20 sites) adds one slot destination per
  part: weight 0 for a part in use, 1000 for the preferred part, 500 for the others, plus a "near the object" goal
  while the Sim is not close; once close, only the slots of free parts are left. So the game takes whichever free bed
  side it can reach; a side that cannot be reached is only a failure when it is the last one free.
- `SimRoutingComponent.DoRoute` tests the plan result first. A failed plan: route-fail behaviour (a walk to 1-3 m from
  the blocker in its room, the balloon), exit reason `RouteFailed`, `false`; the interaction ends. Afterwards the
  callers read the route's plan result only: the slot's name hash, and `RouteToUnusedPart` the end point, which it
  compares with the slot's place to find the part.
- The route's destination list is native and cannot be read back, so the slots a plan wanted are noted when they are
  added (`Route.AddDestination`, cleared with `Route.ClearDestinationList`).
- The game has its own switches for a relaxed plan: `PassThroughObjects` (used for ghosts, with `PassThroughWalls`)
  and `UserOverrideSlotObstruction` + `DoSlotObstructionChecksUserOverride = false` (carry, repair, houseboat routes).
- Not covered by a route at all: interaction tests that plan to a slot and hide or grey the interaction when the plan
  fails (`Sink.CanRouteToSink` and others among the 178 direct `PlanToSlot` sites).

### 10.2 Measured (storm logs `phase-*`, `routefail:` lines, read-only)

56,328 failed plans in 1,042 logs (household Sims; storms on crowded lots, so Sims and locked doors dominate). Of the
6,622 from object-use interactions (bed, tub, shower, toilet, sink, fridge, seats, counters, mirrors):

| result, blocker | lines |
|---|---|
| no path, no blocker named | 1,886 |
| destination portal locked | 1,826 |
| no destination (every wanted slot refused before the search) [what refused them: not logged] | 1,719 |
| no path, a Sim | 735 |
| no path, furniture | 403 |
| no path, a wall | 16 |

Furniture cases by pair: `TakeBath` blocked by a litter pile 107, mirror interactions by the double bed 127, toilet by
a dining chair or bar stool 18, tub by a dresser 14, sink / toilet by the crib or the tub 31. No log line says how
often a bed side at a wall fails: with the other side free the plan succeeds.

### 10.3 What is built

In `DoRoute`, for a failed plan whose route has slot destinations on an object, result "no path", "no destination" or
"slots / points obstructed", blocker not a Sim:

1. Walk up. Unless the Sim stands in the object's room, on its level, within 3 m of a wanted slot, the game's own
   "near the object" plan (1-3 m, the object's room: the plan of its route-fail behaviour) is walked as a normal
   route. No such plan = the object is out of reach (another level, a closed room): the game's behaviour stays.
2. Grace, then clip. The Sim first stands the shared grace (2-3 s; a shower is entered at once, a seat has its own)
   and the route is planned again as the game planned it: a plan that now succeeds is walked. A cancel during the
   grace ends the rule (no cooldown); the Sim and the object are read again after it. Else the route is planned with
   "pass through objects" and "no slot obstruction test"; walls still count. A plan of at most 6 m whose end no Sim
   stands on is walked; the options are put back afterwards. A walk that ends on a Sim that came meanwhile is not an
   arrival (the game's answer); a walk that stops with no exit reason cools the case.
3. Snap. Otherwise the Sim is put on the nearest wanted slot within 2 m (1 m in height) in its own room and on its
   level that no Sim stands on and no crib covers, facing as the slot does, and the route answers "arrived" with that
   slot's hash and place, which is all the callers read. A slot in another room (behind a wall, a room locked
   against the Sim, a room with a privacy situation) is never snapped to (2026-12-11, review r2-clip; before: 4 m,
   any room that was not locked).
4. Out. The Sim is remembered with the spot it stood on before step 2 or 3. Later, when it plans a route (`Plan` /
   `Replan`), is done with that interaction, sits or lies in nothing and is still at the slot: a plan that succeeds
   ends the entry (it walks). A plan that fails is followed by one plan to the remembered spot; if that fails too the
   Sim is put on that spot (or, if that spot is not routable any more, on a spot the game's placement search finds
   near it) and the plan is made again.

Scope: `blockeduse` = Sims the player does not control, `blockedusehh` = household and selected Sims, each alone
(`IsPlayerSim`; `[Experimental] HouseholdToo` does not lift it: this is a teleport). Humans only, not riding, not in
a vehicle. Not with a Sim, a door or stair, a rabbit hole or a vehicle as the object; not on the world lot. Go Here and
every other point route has no slot destination and never comes here. A case that kept the game's behaviour is not
tried again by that Sim on that object for 30 sim-minutes. Off = compare mode: 4414 / 4415 count.

Counters 4414-4429 (`kCounterSlots` 4430): failed slot plans / would / exempt / walked up / clip / snap in / snap out /
walked out / not this kind / kept: out of reach / kept: no slot in range / walk up stopped / errors / clip walk
stopped / snap out to a found spot / kept: cooling down. Lines `blockeduse: <who> <Sim> -> <Object> ...: clip | snap in
| kept`, `blockeduse: ... snap out from ... to ...`, `blockeduse: error at <site>` (20 a minute, 300 a session).

### 10.4 Limits [inferred unless marked]

- "No destination" is taken as "every slot refused by an obstruction" from the logs' shape; a plan that answers it for
  another reason costs one walk up and one extra plan, then keeps the game's behaviour and cools down.
- A snap is a visible jump of up to 2 m within the room (the way out too, on the Sim's own task only; a spot that
  fails the snap's end rules leaves the Sim to the game); a clip walks through furniture for up to 6 m. The animation that follows
  plays where the game would play it; with a wall at the slot the Sim stands in or behind the wall for its length.
- The way out waits for the Sim's next plan. A Sim with nothing to do stands on the closed slot until autonomy or the
  player gives it a route.
- Three swaps are new: `Route.AddDestination`, `Route.ClearDestinationList` (no yield) and
  `SimRoutingComponent.DoRoute` (yields; stub, `savedstacks`). Every Sim saved mid-route has a frame in the `DoRoute`
  hook; its body is two lines on purpose, since a build that changes it resets those Sims once at the next load
  (docs/242 §2). The earlier `DoRoute` hook was removed for that reason because it only logged.
- Pets, interaction tests that plan to a slot (10.1), jig routes (socials, `SocialJigTwoPerson` blockers) and objects
  the Sim reaches by a radius route (TV, easel at a distance) are not covered.

### 10.5 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/blockeduse/run.ts`: 45 checks of the rules. `BlockedUseCheck run | result | lot` (`lot`: plans
  of the selected Sim to every routing slot of the lot's tubs, showers, toilets, sinks, beds, chairs and sofas, lists
  the objects with a closed slot). Repro `blockeduse-check` (rules, counters). The forced repro `blockeduse-force` (a room built with
  `build_layout`, a fridge put on the toilet's slot with the agent's `put_in_front` step) stays on the contributor's
  combo branch until that agent step is upstream; §10.6 gives its results.
- Run plan, about 30 min of game time: 1. load, `ts3fixes applied` must show `SimRoutingComponent.DoRoute: ok`,
  `Route.AddDestination: ok`, `Route.ClearDestinationList: ok`; save and load with the switches off, Sims mid-route
  must come back (`savedstacks` 761 = 0). 2. `blockeduse-force`. 3. By hand: a double bed with one side at a wall and
  two sleepers; a tub with a dresser in front. 4. One storm with both switches on.
- Pass: 4426 = 0, no `blockeduse: error at` line, no new script errors, the Sim ends on a routable spot after use
  (4420 or 4421 follows every 4418 / 4419), no Sim left standing in a wall, `gohere` lines unchanged.

### 10.6 Results (2026-11-22, Steam Deck, Sunset Valley new game)

- Forced repro `blockeduse-force`, run bu-r11 (exit 0): a two-Sim household on an empty lot, a toilet at a wall with a
  fridge on the tile in front of it. Before each arm `BlockedUseCheck lot` showed `ToiletModerate ... 1 of 1 slots
  closed (FailedBecauseNoPathToDestination blocker Object)`.
  - off: `routefail: ... UseToilet ... FailedBecauseNoPathToDestination blocker Object` (the fridge), `would` 1; the Sim
    does not use the toilet.
  - on: `blockeduse: ... clip 1.0 m to slot ..., walked up first`; counters walked up 1, clip 2 (the interaction routes
    to the slot twice), walked out 1, errors 0.
- The same off / on by hand in a second session (bu-m1).
- Not exercised yet: snap in / snap out (a slot the clip plan cannot reach, such as a bed side at a wall). Not
  confirmed by eye: no screenshot of the Sim seated. Not run: a save and load with a Sim mid-route (the `DoRoute`
  swap is installed whatever the switches say, and its stub keeps saved stacks loading).

## 13. A bed half that cannot be reached is made from the other side (`makebedboth`, `makebedbothhh`; 2026-11-22, `feat/makebedboth-1122`, built, default off; forced repro run, §13.5)

A player's wish: when half of a bed cannot be reached, the Sim makes it from the other side and the whole bed is
made. `MakeBedBoth.cs`, rules in `MakeBedBothCore.cs`, counters 4462-4469, check
`MakeBedBothCheck run | result | lot`, selftest `tools/selftest/makebedboth`, repro `makebedboth-check`.

### 13.1 How Make Bed works [verified, decompiled `Sims3.Gameplay.Objects.Beds` unless marked]

- **The walk.** `BedMakeBed.Run` collects the routing slots of every part that is unmade with no Sim in it and
  walks to one (`RouteToSlotList`). A double bed has two parts (`BedData`, slots 0 and 1), a single bed too
  (`BedSingleData`, slots 4 and 5: its two sides).
- **The run.** State machine `BedMakeBed`, `Enter_MakeBed_<Route0|Route1>`, loop `MakeBed`,
  `Exit_MakeBed_<...>`, then `BedMade = true` on that part. When the other part is unmade the interaction pushes
  itself again as a continuation.
- **The bug.** When the other part's slot is closed the continuation's walk fails. The bed stays half made, the
  definition's `Test` passes for any unmade part not in use, so autonomy offers the bed again and fails again,
  and the room keeps the unmade bed's penalty. A bed whose only unmade part is the closed one fails on the first
  walk. With `blockeduse` (§10, a separate change) Sims get into and out of a closed half, which makes such halves common.
- **The look.** No script call sets a half's made or unmade look. `BedData.BedMade` keeps a flag and the "dirty"
  alarm; `Bed.DoReset` sets the flags only. The look is the bed model's last animation pose, left by the bed's
  track of the get-out and make clips.
- **The clips** [verified, JAZZ `BedMakeBed` in `Game/Bin/Jazz/JazzData.package`, CLIP names from
  `FullBuild0`]. The Sim plays `a2o_bed_make_start / pat / smooth / stop_x`, the bed `..._bed`, as two tracks.
  `Route1` mirrors both. The parameter `MakeOppositeSide` changes the bed's mirror alone: at `Route0` the bed is
  mirrored when it is set, at `Route1` the bed is mirrored when it is not set. So with the parameter the Sim plays
  at the side it stands on and the bed plays the other half. The Sim is not moved: its clips are relative to its
  own slot.
- **Who sets it.** `BedData.SetPartParameters` sets it false; `BedSingleData` sets it to "other part unmade".
  A single bed's parts copy "made" to each other and Make Bed walks to the unmade part, so in the game the
  parameter is never true during Make Bed [inferred].

### 13.2 What is built

At the start of `BedMakeBed.Run` (swap with stub `RunOrig`), for a bed with two plain parts (`BedData` or
`BedSingleData`; no tent, igloo, pod, upper bunk) of which exactly one is unmade and free:

1. A route plan to that part's slots succeeds: the game's run. Double beds whose both sides are open are walked
   round as before.
2. Otherwise, when the other part is made, has no Sim and is not in use, and a plan to its slots succeeds: the two
   parts' made flags are swapped for the run. The game's own run then walks to the other part's slot (no walk when
   the Sim stands there after the first half), animates there and sets that part made at its end. Both parts are
   made, the game pushes no continuation, a Murphy bed gets its Close, the events fire as in the game.
   `BedData.SetPartParameters` and `BedSingleData.SetPartParameters` (two swaps, no yield) set
   `MakeOppositeSide` for that part while this Sim is in it, so the bed animates the far half.
3. The run does not end with that part made (walk failed, part taken, reset, error): the flags are put back.

Both halves unmade and one closed: the game's run makes the open one, and its continuation is case 2. The plans
are read-only (`Route.PlanToSlot`), at most two per Make Bed run on such a bed. With the bed made `Test` no longer
passes, so autonomy stops offering it. No change to `Test` itself.

Scope: `makebedboth` = Sims the player does not control, `makebedbothhh` = household and selected Sims, each
stands alone. Off = counted (`would`), nothing changed. `makebedbothlog` writes one `makebedboth:` line per act.

| Counter | Meaning |
|---|---|
| 4462 | Make Bed runs on a bed with exactly one unmade free half |
| 4463 | second half made from the first side |
| 4464 | closed half made from the other side (first make) |
| 4465 | kept: the half can be reached (the game's walk) |
| 4466 | kept: no side to make it from (other half taken, or closed too) |
| 4467 | errors (`makebedboth: error at begin | end | parameter | run`) |
| 4468 | would: switch off, or household without `makebedbothhh` |
| 4469 | run ended early, flags put back |

### 13.3 Limits [inferred unless marked]

- **By eye, not yet seen.** The Sim pats the half in front of it while the far half is the one that moves. The
  mirrored bed track on a double bed with the Sim's unmirrored track is the game's own state-machine path, but one
  the game never takes, so the far half's look after it needs a look in the game. If the track does not move the
  far half, the flags are still right (no retries, no penalty) and that half looks unmade until it is next used.
- The bed's mirror is not cleared on the `Route0` exit path of the state machine. Whether that outlives the state
  machine is not known.
- During the walk in case 2 the flags are swapped: another Sim's Make Bed can pick the same part, as it can in the
  game for any unmade part. A Sim that gets into the part first makes the game's run fail and the flags go back.
- A save made during such a run resumes in the stub (the game's run): the bed ends made, the parameter is not set
  again after the load.
- The closed half's "dirty" state restarts its 30-minute alarm when the flags are put back.
- With `blockeduse` on as well this rule comes first: the Sim stays at the open side.

### 13.4 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/makebedboth/run.ts`: 406 checks (the decision table over every input, the end of the
  run, second half or first make, the parameter, scope). `build-fixes.ts` builds; the selftest compiles
  `BlockedUseCore.cs` too (the scope rule is shared with `blockeduse`); `swap-stack-audit` has the three new rows (`BedMakeBed.Run` yields, stub `RunOrig`).
- The forced repro `makebedboth-force` (a room built with `build_layout`, the bed set up with the agent's
  `bed_setup` step) stays on the contributor's combo branch until that agent step is upstream; §13.5 gives its results.
- Live: `makebedboth-check` once (off `BROKEN`, on `FIXED`, `members found=True`). A household with a double bed
  whose one side stands at a wall or behind furniture, `blockeduse blockedusehh` on so both halves get used:
  off arm 4462 and 4468 up, the bed stays half made; on arm `makebedboth makebedbothhh makebedbothlog`: 4463 or
  4464 up, `makebedboth: ... made from the ... side`, 4467 = 0, no `makebedboth: error at` line, the bed no
  longer offered. `MakeBedBothCheck lot` lists the lot's beds with an unmade half and the plan to each part.
  By eye: the far half's look after the run (13.3).

### 13.5 Results (2026-11-22, Steam Deck)

- Forced repro `makebedboth-force`, run mb-r2: off, one half stays unmade (`would` 1, `Left half closed: would be
  made from the Right side`); on, both halves made (`made from the Right side (second half)`), errors 0.
- By hand, a double bed with one side at a wall (session bu-m1): off, the Right half stays unmade with two
  `routefail: ... BedMakeBed ... FailedBecauseNoDestinationSpecified` lines; on, both halves made.
- Not confirmed: whether the far half's look visibly changes to made (13.3); the counters and the bed's flags say made.

## Import 2026-11-23 (maintainer): PRs #648, #649, #650

Imported by Dalexlol's commits of PR #648 (§1-§8: `standwaitfix`, `sharelanes`, `laddershare`, `spiralshare`, `simpass`, `angleentry`, the `...hh` household variants, `standwaitlog`, `lanewaitlog`), PR #649 (§10: `blockeduse`, `blockedusehh`) and PR #650 (§13: `makebedboth`, `makebedbothhh`, `makebedbothlog`). Stacked PRs #651 (petrelax, clipwait), #652 (reachuse), #654-#656 and #657-#659 are **not** imported. `docs/686` was the same file in all of them; the sections were merged here. Counters kept: 4300-4319, 4364-4397 (PR #648), 4414-4429 (#649), 4462-4469 (#650), `kCounterSlots` 4470; 4320-4363 and 4398-4413 are left to other work (4352-4363 are `ladderfootshoohh`, import 637-644).

| Switch | Default | Why |
|---|---|---|
| `sharelanes`, `laddershare`, `spiralshare` | ON | his natural route-storm A/B (16 storms, Isla Paradiso): lane waits 11 (about 26 sim-minutes) off / 0 on, spiral-stair waits of 7-12 sim-minutes gone, errors 0, no hitch of 500 ms or more. Caveat: both arms also had `standwaitfix`, the on arms had all five lane switches and their `hh` variants, no ms/s or p99 figures were taken, how crossing Sims look was not watched (§8.7). Not household: NPC scope only, see below |
| `blockeduse` | ON | his forced repro `blockeduse-force` (Sunset Valley, run bu-r11): off `FailedBecauseNoPathToDestination` for a toilet behind a fridge, on the Sim walks up (clip) with errors 0, same by hand. The repro itself needs the agent step `put_in_front` that is not upstream, so only `blockeduse-check` is in repros.json. Snap in / out was never exercised in game; the extra save/load test idea is dropped |
| `makebedboth` | ON | his forced repro `makebedboth-force` (run mb-r2): off one half unmade, on both made, errors 0, same by hand. The far half's look was not checked on screen. `makebedboth-check` in repros.json |
| `sharelaneshh`, `laddersharehh`, `spiralsharehh`, `blockedusehh`, `makebedbothhh`, `simpasshh`, `angleentryhh`, `standwaitfixhh` | OFF | household and selected Sims keep EA's behaviour (CLAUDE.md household rule). In code every switch exempts a household, selected or unknown-scope Sim unless its `hh` switch is on. Changed at import: the scope tests of `ShareLanes.cs` (`ShlScope`) and `StandWait.cs` (`SwfInScope`) now use `IsPlayerSim`, not `HouseholdExempt`, so `[Experimental] HouseholdToo` does not lift lane skips, clip-through or path changes; `BlockedUse` and `MakeBedBoth` never read it (the snap branch is never lifted) |
| `simpass` | OFF | the clip-through rule was changed after his storm run (walk through at once only within 1.5 m of a portal, else after 2.5 sim-minutes, §8.8) and is **NOT RUN** in game; walking through Sims is player-visible |
| `angleentry` | OFF | acted about 270 times per storm but there is no per-switch result and the angled entry was not watched by eye |
| `standwaitfix`, `standwaitlog`, `lanewaitlog`, `makebedbothlog` | OFF | `standwaitfix` is unproven alone (both A/B arms had it, §6 run plan open); the others only write log lines |

The `blockeduse` `DoRoute` swap is installed even with the switches off (saves keep a frame in it), so the save change matrix (docs/242 §2) still applies before the swap is relied on; `blockedusehh` and `HouseholdToo` must never lift its snap branch. PR #651 later adds a second swap of `SimRoutingComponent.DoRoute` (not imported). Repros `standwait-check`, `sharelanes-check`, `blockeduse-check`, `makebedboth-check` added to repros.json.

## 9. Sims walk through a Sim or pet that keeps them waiting (`clipwait`, `clipwaithh`; 2026-11-22, `feat/clipwait-1122`, built, default off, NOT RUN; here as the waits' plumbing for §11)

A player's wish: a Sim busy at a mirror, standing, or chatting in a hallway should not keep a passing Sim waiting;
after a moment the walker clips through, as in other games. No teleport, the Sim walks its own route. Two Sims at
one object are not wanted. `ClipWait.cs`, rules in `ClipWaitCore.cs`, counters 4398-4413, check
`ClipWaitCheck run | result`, selftest `tools/selftest/clipwait`, repro `clipwait-check`.

### 9.1 Where a Sim waits for a Sim outside portals [verified, decompiled `Sims3.Gameplay` unless marked]

| Case | The game's code | Cost | How often |
|---|---|---|---|
| A Sim or pet in the route's way | `SimSteeringAdaptor.HandleEventEncounteredObstacles` -> `ObstacleEncounteredRouteInterruptAction`: stand-and-wait, each cycle a replan with "blocked by people" and a push of the pushable Sims | up to `kDefaultStandAndWaitDuration` (50 sim-min in code, 20 in tuning), then route failed | every meeting of two Sims on a route; 374 storm logs of 11-20/22: 422 failed plans with a Sim as blocker (`NoPathToDestination`), 9 `standwait:` lines with a Sim blocker (3 ran to the timeout). Waits whose plan succeeds (the walker stands while the other Sim is pushed or leaves) had no counter |
| A Sim that cannot be pushed | `RoutingComponent.PushSimsStatic`: a Sim in a conversation is skipped, a Sim in an interaction only moves when the interaction is an `IBePushedCanCancel` that allows it | the wait above runs until that Sim is done | the mirror, sink, fridge and hallway-chat cases; not measured |
| A Sim on the route's end point | `HandleEventDestinationObstructed` -> `DestinationObstructedRouteInterruptAction`: stand-and-wait, pushes Sims within 0.6 m of the end every cycle, replans every few | same duration; ends with the "Sim in the way" balloon (`PlayRouteFailureIfAppropriate`) | not measured before (1 stall-watch stack in the logs); counters 4409-4411 now |
| Arrived inside a Sim | `SimRoutingComponent.DoRoute`, only for routes with `CheckForFootprintsNearGoals` (dance floor, stereo, karaoke, jukebox, DJ booth, some spawners): push, replan around people, else an emergency walk 0.6-2.5 m away and route failed | one short walk + the failed interaction | rare, those objects only |
| Pushed out of the way | `PushSimsStatic` with `waitForPushes` (doors, gates, footprints of objects being placed, pet landing spots): the pusher idles up to `TotalSimMinutesToWaitForSimsToBePushed` | short | doors: §8; else rare |
| A pet lying in the path | a pet is a `Sim` for all of the above (`ToddlerOrAbove`); a running pet does not stop for Sims | as rows 1-3 | not measured |
| Car, bike, bed side | route ends at an object's slot: row 3 | | |

Not a routing wait and not touched: an object in use (`InUse`, lines such as `SimQueue`) is the game's rule for
one user at a time.

### 9.2 What is built

After `kClipGraceMinutes` (2.5 sim-minutes, 2-3 seconds at normal speed; the one grace of §8.8, shared with
`simpass` and `petrelax`; it was `kClipWaitGraceMinutes` = 2) of either stand-and-wait that the
game wants to continue, `ClipWaitCore.Decide`:

- **Walk through.** Only Sims and pets in the way (toddler or older; anything else in the way keeps the wait): when
  the route's plan had failed it is planned once without "blocked by people" (still failed = a real block, the wait
  goes on, 4408); then `StartIgnoringObstacles(kClipWaitMinutes = 3)` and the wait ends with the game's own
  "continue and follow the path". This is the exit the game takes itself after a wait in a crowd.
- **The route's end.** A Sim within the game's 0.6 m of the end is walked into only when the route ends on a plain
  floor spot, or at an object that Sim is not using (its interaction, transition, posture and parent are not that
  object; `kClipWaitObjectDest = false` limits it to floor spots). Never when the walker's interaction targets a Sim
  or the route goes to a Sim (social placement), never on a Go Here the player gave to a household Sim, never when
  the Sim at the end uses the object. The route's next destination-obstructed event then starts no new wait
  (4412). When the end may not be walked into but other Sims block the way, the walker passes those and the game's
  own handling of the end runs when it arrives.
- **Why a grace and not at once.** The first cycles are the game's own answer: a replan around the Sim and a push
  of a Sim that can step aside. Both look better than clipping and take under one cycle when they work. The rule is
  judged at the end of a wait cycle, so the real wait is one or two cycles.

`simpass` (§8) acts first where it applies (at once near a portal, elsewhere at the same grace, §8.8; nobody at the route's end); `clipwait`
is the rule for the waits that still begin, with or without `simpass`. Lanes and lines (`sharelanes`,
`laddershare`, `spiralshare`) are other code paths. `standwaitfix` runs first in a blocked cycle.

**Scope.** `clipwait`: walker and every Sim walked through are Sims the player does not control. `clipwaithh`:
household and selected Sims too. Off = compare mode: the waits are counted and what the rule would do (4402).

### 9.3 Not built

- **Arrival inside a Sim** (`DoRoute`, `CheckForFootprintsNearGoals`): the game's replan there finds another spot
  around the object, which is the better answer; only its fallback fails. Rare objects.
- **Two Sims at one object's slot in use**: not wanted.
- **Babies** on the floor stay obstacles (the game treats them as objects).
- **The native planner's endpoint test**: needs a native build; the script side covers the waits.

### 9.4 Limits [inferred unless marked]

- That the walk goes on to an occupied end point when the destination event starts no wait is taken from the
  game's own cases with that handler off (ghosts, portal crossings); not run.
- The walker cannot be pushed while its timer runs (the game's rule for an ignoring Sim), 3 sim-minutes per walk.
- A failed plan names one blocker; the Sims within 0.5 m of the waiter are the second guess. A plan that fails
  because of Sims farther away (a portal closed by standing Sims) is `sharelanes`' case, not this one.

### 9.5 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/clipwait/run.ts`: the rule's cases and a sweep of every input combination (go only on, Sims
  only, past the grace, in scope; a walk ends in a Sim only where allowed).
- `build-fixes.ts` builds, `refs-resolve-check` 0 unresolved; selftests `standwait` and `sharelanes` pass.
- Live: `clipwait-check` once (off `BROKEN`, on `FIXED`, `members found=True`). Storms off / on interleaved with
  `clipwaitlog standwaitlog routefaillog`: off arm gives the first numbers (4398 waits past the grace, 4402 would,
  4409-4411 destination waits, their sim-minutes and failures); on arm `clipwait clipwaithh`: 4399 / 4400 > 0, 4411
  and the `standwait:` timeouts with a Sim blocker down, 4401 = 0, no `clipwait: error at` line. By eye: a Sim at a
  sink or mirror in a corridor, a chatting pair in a doorway, a dog lying in a hallway.

## 11. Pets block less and get blocked less (`petrelax`, `petrelaxhh`; 2026-11-22, `feat/petrelax-1122`, built, default off, rule 1 and 2 run §11.6)

A player's wish: pets block Sims and get blocked a lot, be less strict with them; clipping is fine. No teleport,
every Sim and pet walks its own route. `PetRelax.cs`, rules in `PetRelaxCore.cs`, counters 4430-4445, check
`PetRelaxCheck run | result | lot`, selftest `tools/selftest/petrelax`, repro `petrelax-check`.

### 11.1 How pets block and get blocked [verified, decompiled `Sims3.Gameplay` unless marked]

| Case | The game's code | Cost | How often |
|---|---|---|---|
| A pet that cannot be pushed | `RoutingComponent.PushSimsStatic`: a Sim with a running or transition interaction is pushed only when that interaction is an `IBePushedCanCancel` (three classes in the game, none a pet's). A pet that naps, sits, begs, follows, watches or scratches stays. Only a pet with no interaction is pushed (`BePushed`, with larger distances for dogs, foals and horses) | the walker's obstacle or destination stand-and-wait of §9.1 runs until the pet is done or the route fails | pets are in such interactions most of the time; not measured (no pet lot ran with `standwaitlog`) |
| A pet lying on the floor | `PetSurfacePosture.LayDownHere` (lie down, nap, sleep): autonomous = the pet's own position (favourite spot by chance, "next to my sleeping mother / mate / owner" on the home lot), then `FindGoodLocationNearby` for a `PetSurfaceFloorJig`. `SocialJig.OnStartup` locks the jig's routing footprint (`RoutingFootprintLocking`, `MustHaveKey` = the jig), and only the pet's own route ignores it | the lying pet is an **object** for every other Sim's plan: a doorway, stair foot or hallway it lies in is closed (`NoPathToDestination`, blocker Object), and `simpass` / `clipwait` keep a wait with an object in it | every floor nap; where = where the pet stood, so often next to its Sim, in doorways and at stair feet. Not measured |
| A pet on a lane end | door: `DoAdditionalLaneChecks` pushes standing Sims (a busy pet stays; the crossing then runs with avoidance off, so the Sim walks through it), and refuses the lane when a lane slot is blocked by an object (the floor jig); stairs and ladders: a standing Sim closes the portal in a plan with "blocked by people" (§8.1) | lane refused or fallback lane; `DestinationPortalLocked` in the stand-and-wait | part of the rows below |
| A pet behind Sims | a walking pet gets the same obstacle event and stand-and-wait as a Sim. Only a running pet (`PetRun`, gallop) skips every Sim in `HandleEventEncounteredObstacles` and cannot be pushed: the game itself clips running pets through Sims | §9.1 rows 1-3 | 65 run logs with pet interactions in their `routefail:` lines, 1,084 failed plans of pets: 68 `NoPathToDestination` with a Sim as blocker (42 of them `Replan` = inside a stand-and-wait; litter box 25, scratching 17, begging 12), 250 with an object as blocker |
| Following, greeting, begging | `PetFollowSimAround`, `PetInitateSocial`, `PetBegForFood`: routes to a Sim; the pet then stands next to it, unpushable | the Sim's next route starts with the pet in its way: row 1 | `PetFollowSimAround` 240 failed plans, the most of any pet interaction |
| Horses | no door (`CommonDoor`: only a large gate), so `DestinationPortalLocked` on every plan into a house: 448 of the 1,084 failed plans, 387 of them two horses of one household | EA's design, not a wait | not touched |
| Bowls, beds, litter boxes | one user at a time (`InUse`), the game's rule | | not touched |

### 11.2 What is built

1. **Walk through** (`PetRelaxCore.Pass`). A small pet (cat, dog, puppy, kitten, raccoon) walks through the Sims
   and small pets in its way; a Sim walks through small pets when nothing else is in its way.
   `StartIgnoringObstacles(kPetRelaxMinutes = 3)`, the game's own timer; a Sim that also has a Sim in its way is
   left to `simpass` / `clipwait` (the timer ignores everything). **When (§8.8):** at once, at the obstacle event
   (before `simpass`) or at an obstacle wait that still begins, only when the walker or one of those in its way is
   within `kClipPortalNear` (1.5 m) of a portal lane; anywhere else the game's wait runs and the rule ends it in
   the first cycle after `kClipGraceMinutes` (2.5), in both stand-and-waits, with the `clipwait` switch on or off.
   Where the walk may end is `ClipWaitCore.Decide` unchanged (never into a Sim or pet that uses the object the
   walker goes to, never for a social, never at the end of a player's Go Here).
   **Horses, foals, deer** and Sims riding or leading a horse, as walker or in the way: kept (4439); they get the
   `clipwait` grace as any Sim.
2. **A pet lying near a portal is not an object.** `SimRoutingComponent.SetRouteOptions` (every route a Sim
   creates) adds the floor jigs of the lying pets on the walker's lot that lie within `kClipPortalNear` of a portal
   lane (read once, when the pet lay down) to the route's ignore list (`AddObjectToIgnoreForRoute`, the call the
   game makes for the pet itself). A pet that lies anywhere else is walked around as the game has it (§8.8); when
   there is no way around (the plan fails and names the pet's jig as its blocker, a pet across a hallway), the
   walker stands where it is for `kClipGraceMinutes`, then the route is planned again with the jig ignored and
   walked (`PrxPlanFailed`, from `BuRouteHook.RouteHook` since 2026-11-24 (was `PrxRouteHook`; docs/130 §11), the swap of `SimRoutingComponent.DoRoute` for routes that come in
   with a failed plan; up to 3 lying pets per plan; a cancelled Sim or a plan that fails without the pet too gets
   the game's answer). The pet itself is then passed without a second grace. `blockeduse` (#649) swaps the same
   method: whichever lands second calls `PrxPlanFailed` from the other's failed-plan step instead of a second swap. The
   jigs are listed when `LayDownHere.Run` returns and leave the list when the pet is up. In the obstacle event and
   the two waits every floor jig counts as its pet (rule 1 and its timing), and the route ignores it once the walk
   through begins.
3. **Not on a lane end.** Before the game's autonomous floor lie-down at the pet's own position: when a stair, door,
   gate, ladder, spiral stair or elevator lane end of the lot is within `kPetRelaxPortalClear` (1.25 m, same floor),
   the pet walks to a spot 2 or 3 m away (16 candidates, the direction away from the lane end first, none near any
   lane end, at most 4 plans), then the game's lie-down runs from where it stands. No spot or a failed walk: the
   game's lie-down as it was (4442). Not on the world lot, not for a spot the player chose.

**Scope.** `petrelax`: walker and everyone walked through are Sims and pets the player does not control (townies'
pets, strays, service pets); `petrelaxhh` adds household and selected Sims and pets. Rule 2 needs the walker and
the lying pet in scope. Off = compare mode (4437 would; 4443 / 4444 count the lie-downs).

### 11.3 Not built, and why

- **Pushable pet idles** (an `IBePushedCanCancel` answer for naps and sits): with rules 1 and 2 nobody waits for
  the pet, and a push would wake a sleeping pet (energy, moodlets): a change of EA's design, not wanted.
- **One-tile hallways** as lie-down chokepoints: no cheap test for "hallway" in script. A pet lying across a
  hallway away from every door costs the walker the grace, not the route (rule 2, the failed plan).
- **Favourite and "next to my owner" sleeping spots** on a lane end: the player's or EA's choice of spot; rule 2
  covers the passing Sims.
- **Horse naps** (`HorseNap`, own jig, outdoors) and horses at house doors: large bodies, EA's door rule.
- **Bowls, beds, litter boxes in use**: the game's one-user rule.
- **The door's lane test with a floor jig on a lane slot** (`IsRoutingSlotObstructed` is native and does not read
  the route's ignore list): the door hands out its fallback lane; rule 3 keeps new jigs off lane ends.

### 11.4 Limits [inferred unless marked]

- That a route with the jig on its ignore list plans and walks through the jig's footprint is taken from the
  game's own use for the lying pet; not run for other Sims.
- A route may now end where a pet lies; the destination-obstructed event then runs rule 1.
- The walker cannot be pushed while its timer runs (as `simpass`).
- Rule 3 reads the lot's object list once per autonomous floor lie-down.
- Before the grace every stand-and-wait cycle gathers who is in the way (the cycles of 2.5 sim-minutes per wait).
- The stand at a failed plan is a plain wait in `DoRoute` (half sim-minute steps, ended by any exit reason); the
  Sim plays no animation in it. A replan that fails on a lying pet in the middle of a walk is not covered here
  (the hook acts on routes that come in with a failed plan).
- §8.8: "near a portal" is read where the pet lay down; a door built next to a lying pet counts from its next nap.

### 11.5 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/petrelax/run.ts`: the rule's cases, a sweep of every input combination (go only with a small
  pet in the case, no large body, no object, on and in scope), the lie-down rule, distance test and candidates.
- `build-fixes.ts` builds, `refs-resolve-check` 0 unresolved; selftests `clipwait` and `sharelanes` pass.
- Live: `petrelax-check` once (off `BROKEN`, on `FIXED`, `members found=True`; `fix_applied`
  `PetSurfacePosture.LayDownHere.Run: ok`). A pet household (the storms' cat and horse lots), off / on interleaved
  with `petrelaxlog standwaitlog routefaillog`: off arm 4437 would, 4443 / 4444 lie-downs; on arm `petrelax
  petrelaxhh`: 4430-4435 > 0, pets' `NoPathToDestination` with a Sim blocker and `standwait:` lines naming a pet
  down, 4436 = 0, no `petrelax: error at` line. `PetRelaxCheck lot` lists the pets and each lying pet's distance to
  a lane end. By eye: a cat napping in a doorway (Sims pass through it), a dog following its Sim through a door, a
  pet lying down at a stair foot (walks off first).

### 11.6 Run in the game (2026-11-22, Deck, Sunset Valley new game) [verified]

Repro `petrelax-force` (run `pr-r1`, and by hand in session `fr-m1`): a house built with the real tools, a corridor
one tile wide and two long between two closed cells, a household dog adopted out of EA's pool (`pet_adopt {active}`)
and ordered to lie in the corridor with the player's own order (`Lay Down Here` on the floor, the dog selected).

| | off | on (`petrelax petrelaxhh`) |
|---|---|---|
| Go Here past the dog | `Plan ... FailedBecauseNoPathToDestination, blocker Object ... PetSurfaceFloorJig`; the game's Go Here then walks to 1.0 m before the dog and stops | `Plan ... Succeeded, path 3.6 m`, `petrelax: ... walked through at the obstacle event: <dog> (none)`, arrived 0.0 m from the goal after 5.4 s |
| Back again | a Sim behind the dog cannot leave (same failed plan, by hand) | `path 2.4 m`, walked through, arrived after 3.7 s |
| Counters | would (4437) up | 4430 = 2, 4434 = 4, errors 0 |

- Rule 2 (the jig on the route's ignore list) is what lets the plan through; the jig stays locked with its own key
  (`RoutingFootprintLocking`, read back by `pet_jigs`), and the plan succeeds all the same. §11.4's first limit is
  settled. Rule 1 then passes the dog itself at the obstacle event.
- After the walk the game queued its own `Move Away` for the Sim standing next to the dog (`RouteAway`,
  `destination accepted`), which is the game's push and no part of the rule.
- Not a case: a doorway without depth (a gap in a wall line). The game's `FindGoodLocationNearby` puts the jig
  beside it and the Sim walks through in both arms.
- The forced repro `petrelax-force` stays on the contributor's combo branch: it needs the agent steps `order_at`,
  `go_at`, `pet_adopt {active}` and `pet_jigs`, which are not upstream yet. `petrelax-check` is included.
- This run was before the timing rule of §8.8. With it the dog in this corridor is passed at once only when it
  lies within 1.5 m of a portal lane; otherwise the Sim stands the grace at the failed plan and then walks
  through. NOT RUN with §8.8. [inferred: `Route.Replan` on a route whose first plan failed plans it again from
  where the Sim stands, as it does inside the stand-and-wait.]
- Open: rule 3 (no lie-down on a lane end) and a walking pet behind Sims did not run; a dog standing idle is pushed by
  the game itself.
## 12. A chore whose spot is closed is done from within reach (`reachuse`, `reachusehh`; 2026-11-22, `feat/reachuse-1122`, built, default off, rule 1 run for a pile §12.7)

A player's wish: a firefighter, a maid or a Sim cleaning should do the job from a step further away when the place
is blocked, not give up. `ReachUse.cs`, rules in `ReachUseCore.cs`, counters 4446-4461, check
`ReachUseCheck run | result | lot`, selftest `tools/selftest/reachuse`, repro `reachuse-check`.

### 12.1 How the chores walk [verified, decompiled `Sims3.Gameplay` unless marked]

- Every route below ends in `SimRoutingComponent.DoRoute`, whose first test is the plan result: a failed plan runs
  the route-fail behaviour, adds the exit reason `RouteFailed` and returns false (§10.1). A replan that fails during
  the walk ends the same way after the walk.
- Mop (`Terrain.Mopping`: `MopPuddle`, `MopBurnt`): `RouteToPuddle` plans a ring from 1 m round the puddle,
  restricted to the puddle's room and one level; a second plan drops the footprint test near the goal. After the
  walk `PuddleManager.CanMopPuddle` refuses a tile covered by an object or a Sim.
- Fire (`ExtinguishBase.RemoveFire`, pushed for household Sims and by the firefighter's situation as
  `Fire.Extinguish`): `Fire.PlanRouteToExtinguish` plans 0.5-2.5 m in the fire's room, then 0-2.5 m. The caller
  tests the plan before `DoRoute`: a fire whose plan failed is passed over for the next one, and with none left
  nothing is walked. A burning Sim (`Sim.ExtinguishSim`) is a 2 m ring round the Sim, straight into `DoRoute`.
- Pick up, clean away (`CarrySystem.PickUp`, trash and ash piles): `RouteToObjectRadius` in the object's room when
  the thing lies on the floor; a thing on a surface is reached by the surface's routing slots.
- Plants (`Plant.DoPlantRoute`): a ring from 0.7 m round the soil, in its room.
- Wash up at a sink, clean a toilet / tub / stove / counter, repair, fill a pet bowl: routing slots of the object
  (§10's case).
- Picking up a baby or toddler (`PickUpChild`) is a social interaction with its own jig: not a chore route.

### 12.2 Measured (storm logs `phase-*`, `routefail:` lines, read-only)

57,664 failed plans (spot probes left out). "Near" = the goal within 4 m of the Sim on its level. The logs hold no
`standwait: ... near:` lines.

| interaction | failed | near | how it fails near |
|---|---|---|---|
| MopPuddle | 3,614 | 2,296 | no path 743, no destination 1,027, portal locked 512 |
| UseToilet | 2,960 | 1,656 | §10 |
| socials (A, B) | 3,884 | 2,779 | a Sim as target: out of scope |
| WashDishes | 1,253 | 1,146 | sink slots: no destination 841, no path 183, portal locked 96 |
| Fridge / serving (eat) | 1,646 | 1,271 | object use, §10 |
| Clean (toilet, counter, sink) | 468 | 331 | slots |
| PutAwayLeftovers | 172 | 153 | plate: no destination 99, no path 31 |
| ServingContainer_CleanUp | 852 | 112 | plate / bowl |
| PutDownHeldObject | 101 | 92 | the walk to a surface, not to the target |
| CleanSink / CleanBathtub / Stove_Clean | 235 | 171 | slots |
| Snack_CleanUp | 74 | 68 | no path |
| RecycleNewspaper | 133 | 55 | |
| GetHomework | 47 | 47 | no path 35 |
| RepairShower | 68 | 37 | slots |
| PutCarriedChildInCrib | 72 | 55 | crib slots, §10 |
| FillBowl / UseLitterBox / CleanLitterBox / DisposeTrash | 66 | 39 | |
| ReactToFire | 3,206 | 10 | fleeing, not a chore |
| Extinguish | 8 | 0 | the fire's plan is tested before the route: failures do not reach the log |

Gardening interactions do not appear (the storm lots have no gardens).

### 12.3 What is built

1. Point routes in `DoRoute` (the hook of §10): a failed plan with no slot destination, either the first plan or
   a replan that ended the walk (the walk answers false, the plan is failed, no exit reason on the Sim; a cancelled
   or interrupted walk keeps its answer). Plan results taken: no path, no destination, obstructed, destination
   blocked by a Sim (the chore is done from beside it); "portal locked" and aborted plans keep the game's
   behaviour. The Sim's running interaction gives the kind and the reach:

   | kind | interactions | reach | why |
   |---|---|---|---|
   | fire | `ExtinguishBase`, `ExtinguishSim` | 4 m, not nearer than 0.5 m | the game's own ring ends at 2.5 m; the spray is drawn from the Sim to the fire |
   | floor | `Terrain.Mopping` | 2.5 m | the game mops from 1 m; a tile and a half more |
   | small | targets `TrashPile`, `AshPile`, `Newspaper`, `Homework`, `LitterPile`, `FoodScrap`, `ToyScraps`; names with `CleanUp`, `PutAwayLeftovers`, `Recycle`, `PickUp`, `ThrowAway`, `DisposeTrash`, `PutInInventory` | 2 m | the game picks up from about 0.5 m; an arm and a tile more |
   | plant | any interaction on an object of `Sims3.Gameplay.Objects.Gardening` | 2 m | the game tends from 0.7 m |

   The route must be the one to the interaction's target (its goal within 1.5 m of the target; a terrain target's
   goal is the place). A Sim that stands within reach, on the target's level (1.5 m in height), with no wall between
   (`World.WallExistsBetweenPoints`, light-blocking walls, the test of the game's own line-of-sight helper) and
   sits or lies in nothing turns to the target and the route answers "arrived". Otherwise a normal plan to the
   nearest point within reach is made, in the target's room first, then in any room; its end must pass the same
   test; the Sim walks it and the route answers "arrived". The interaction then runs where the Sim stands.
2. Fires: `Fire.PlanRouteToExtinguish` (new swap, plans only) answers a failed plan with the plan of rule 1 (a
   plan to where the Sim stands when it is in reach already), so the fire is not passed over.
3. Slot chores (kind chore: names with `Clean`, `WashDishes`, `Repair`, `Unclog`, `FillBowl`, `EmptyTrash`,
   `TakeOutTrash`, `MakeBed`; and the kinds of rule 1 when the route goes to slots): a failed plan to the slots of
   the interaction's target, or of the surface the target lies on, gets §10's rules (walk up, clip, snap onto the
   slot, out again) with `reachuse` / `reachusehh` standing in for `blockeduse` / `blockedusehh`. The animations
   there need the slot.
4. A puddle tile covered by an object (not a Sim) is mopped when `mopunreachable`'s run is in use
   (`MopUnreachable.cs`, its copy of the game's tile step); the game's own run keeps refusing it.

Scope: `reachuse` = Sims the player does not control (townies, service Sims, firefighters, maids, repairmen),
`reachusehh` = household and selected Sims; each stands alone. Humans, not riding, not in a vehicle. Go Here and
every other interaction are untouched. A case that kept the game's behaviour is not tried again for 30 sim-minutes
(per Sim and goal tile). Off = compare mode. `reachuselog` writes one `reachuse:` line per act (capped).

Counters: 4446 failed point plans of a reach kind / 4447 would, off / 4448 exempt (household without `reachusehh`)
/ 4449 fire / 4450 floor / 4451 small / 4452 plant done from range / 4453 of them without a walk / 4454 slot chores
given to §10's rules / 4455 kept: nothing in reach / 4456 kept: other level or lot / 4457 kept: wall between /
4458 walk stopped / 4459 errors (`reachuse: error at <site>`) / 4460 kept: cooling down / 4461 other failed point
plans.

### 12.4 Not built, and why

- `DestinationPortalLocked` (512 of MopPuddle's near failures): a privacy-locked room, §7's subject.
- Walking through objects to a point (clip) for point routes: the Sim would end inside furniture with no slot to
  come out of. Slot routes have it (§10).
- Picking up a baby or toddler: a social with a two-person jig; a Sim as target is only taken for a Sim on fire.
- `PutDownHeldObject`, the walk of a clean-up to the dishwasher, sink or trash can: slots of another object than
  the target; `blockeduse` covers them.
- Burning windows (`Windows.PlanRouteToExtinguish`, a cone in front of the window), pets, the world lot.

### 12.5 Limits [inferred unless marked]

- The interaction's animation plays where the Sim stands: a mop or a pick-up 2 m from the thing shows a gap, a
  picked-up thing jumps into the hand. The mop jig is put on the puddle as the game does [verified].
- `WallExistsBetweenPoints` is read as "a wall crosses the straight line"; a doorway in that wall still counts as
  a wall, so a target seen through a door is kept.
- `GetApproximateOriginalDestination` of a failed plan is taken as the ring's centre; when it is not valid the
  target's place is used.
- The fire plan for a Sim in reach is a plan to its own place; `DoRoute` is expected to answer true for it.
- Replans are most of the failures (MopPuddle near: first plan 434, replan 1,091, plan from a point 765; WashDishes
  near: first plan 10, replan 945), so the hook's entry method `RouteHook` was changed once to pass a walk that
  ended on a failed plan to the rules (`RouteEnded`). [verified, docs/242 §2] A save made by a build with §10's
  hook (2026-11-22 builds only, never released) resets the Sims that were mid-route once at its first load. §10's
  slot rules get such walks too, and their counters 4414-4429 now include them.
- After a failed replan the game may have played its route-fail reaction inside the walk before the chore is done
  from where the Sim stands.
- Which plan a `PlanFromPoint` failure belongs to is not known from the logs; one that does not end in `DoRoute`
  is not covered.

### 12.6 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/reachuse/run.ts`: 53 checks (plan results, kinds, reach per kind, the goal test, the place test, the slot
  rule, the covered tile, scope). `build-fixes.ts` builds, `refs-resolve-check` 0 unresolved; selftest
  `blockeduse` passes; `swap-stack-audit` has the new row
  (`Fire.PlanRouteToExtinguish`, stub `PlanOrig`).
- Live: `reachuse-check` once (off `BROKEN`, on `FIXED`, `members found=True`; `fix_applied`
  `Fire.PlanRouteToExtinguish: ok`). A storm save, off / on interleaved with `reachuselog routefaillog`: off arm
  4446 and 4447 up; on arm `reachuse reachusehh` (with `mopunreachable` for rule 4): 4450 > 0, `routefail:` lines
  of MopPuddle with `Plan ... FailedBecauseNo(Path|Destination)` down, 4459 = 0, no `reachuse: error at` line.
  Before the arms: save with a Sim mid-route and load it (the `DoRoute` hook's entry changed).
  `ReachUseCheck lot` lists the puddles, burnt tiles, fires, piles and plants the game's plan cannot reach and
  whether a place in reach exists. By eye: a puddle in a nook behind a chair (mopped from the open side), a
  kitchen fire behind a counter with the firefighter called.

### 12.7 Run in the game (2026-11-22, Deck, Sunset Valley new game) [verified]

**When the game fails at all.** Every ring above starts at about 1 m and has no outer limit, so a pile or puddle
ringed by furniture in a big room is done from any free place of that room, 2 m away or more. The game's plan only
fails where the target's room has no place 1 m away that can be stood on. By hand (session `fr-m1`): a nook ringed
by fridges (cleaned from exactly 1.0 m), a closet 1 x 2 with the pile in its middle (cleaned from the far wall,
exactly 1.0 m), a closet 1 x 1 (cannot be entered, the door is the blocker; the game fails and the rule keeps: "no
place within 2.0 m can be walked to", the places outside are behind the wall).

**Repro `reachuse-force`** (run `ru-r2`; it stays on the contributor's combo branch: its agent step `add_trash` is not upstream yet): a closet one tile wide and two deep, a trash pile 1.3 m behind its door.

| | off | on (`reachuse reachusehh`) |
|---|---|---|
| Clean Up, Sim at the mailbox | `routefail: ... DisposeTrash target TrashPile, Plan ... FailedBecauseNoPathToDestination blocker Object ... DoorSingleCountry`; the pile stays | the same failed plan, then `reachuse: selected Bea Reach, DisposeTrash -> TrashPile at ... (small, FailedBecauseNoPathToDestination): from 0.0 m at ..., walked up`; the pile is carried to the outdoor can |
| Counters | tries (4446) 1, would (4447) 1 | small (4451) 1, errors 0 |
| `ReachUseCheck lot` after | targets 1, closed 1, in reach 1 | targets 0 |

- The Sim walks onto the pile ("from 0.0 m"): the rule's own plan has no least distance for the small kind
  (`MinDist` 0) and prefers the place nearest the target. The pick-up plays there. Not changed.
- A puddle on the closet's far tile is mopped by the game itself from the closet's middle: no case.
- `ReachUseCheck lot` made one plan in any room and read "wall between" for a pile in a closet; it now plans as the
  rule does, the target's room first, with the game's 1 m ring for piles (fixed, check only).
- Open [inferred, not run]: for a puddle the rule may end within 0.6 m of the tile's centre, where the game's
  `PuddleManager.CanMopPuddle(ignoreSims: false)` counts the mopping Sim itself as blocker and plays the route-fail.
  No layout in these runs produced a failed mop plan with a place in reach, so it is not changed.
- Not run: fires, plants, slot chores (rule 3), replans that fail during the walk (most of §12.2's failures).
## 14. Sims share rabbit hole doors and serving platters; line waits logged (`rhshare`, `servingshare`, `linewaitlog`; 2026-11-22, `feat/objshare-1122`, built, default off, run §14.5)

A player's wish: Sims share more things, clipping is fine. Privacy objects (toilet, shower, bath, bed) are not
touched. Source `ObjShare.cs`, rules `ObjShareCore.cs`, counters 4470-4493, `kCounterSlots` 4494, check
`ObjShareCheck`, selftest `tools/selftest/objshare`, repros `objshare-check`, `rhshare-rush`, `servingshare-buffet`.

### 14.1 Where Sims queue at objects [verified, decompiled `Sims3.Gameplay` unless marked]

- `SimQueue.WaitForTurn` is the one line of the game: 58 classes own one. A Sim is entered, walks behind the Sim
  before it, and its place is looked at once per check period; after the timeout it gets `ObjectInUse` + `TimedOut`
  and the route-fail balloon. After the line most objects test `InUse` again.
- `RabbitHole.AnimateEnterRabbitHole` calls `WaitForEnterSlot` before each walk to its enter slot. One Sim holds
  the slot (`ReservedEnterSlots`, `ReservedEnterSlotsPerPerson`) until that walk has ended; the caller's `finally`
  takes the reservation off and names the nearest Sim of `WaitingToEnterSims` as the next holder. The waiting loop
  sleeps 10 ticks a turn, never looks at exit reasons (a cancelled Sim stays), and breaks a reservation only after
  15 sim-minutes with the same holder. The caller's retry path takes the slot's reservation off without asking
  whose it is. Riders and horses come through the same call.
- `ServingContainerGroup.RunBodyForGrabAServing` (platters, buffet food, pizza through its override's base call):
  a walk near the platter, the platter's line (`servings - 1` long, 10 sim-minutes), the surface slot's walk (which
  waits in the surface's line when it has one), then `InUse` -> `ObjectInUse`, `HasFoodLeft`, `StandardEntry`, the
  state machine `TakeAServing` (actors: the Sim and its own plate) and `DecrementServings` after the take. Food on
  an `IBuffetTable` is never decremented. Nothing but the line and the use list keeps two Sims from both passing
  `HasFoodLeft` on the last serving.

### 14.2 What is built

- `linewaitlog` (log only). `LdsQueueHook.WaitHook` (sharelanes' swap of `WaitForTurn`, no second swap) times the
  game's body: from half a sim-minute one line and counters 4470-4473; shorter ones 4493, a refusal at once at a
  line with Sims in it 4492. The enter-slot hook below does the same for every wait at a held slot (4474-4477).
  `linewait: <Sim> npc|household|selected, <interaction>: <TargetType> line|rhdoor, waited N sim-min, line length L, outcome got turn|timed out|cancelled|shared, at x,y,z`.
  Line: `timed out` = refused after the whole timeout, `cancelled` = refused earlier. rhdoor: `timed out` = the
  wait lasted the 15 sim-minutes after which a reservation is broken, `shared` = rhshare let the Sim walk.
  The counters run with the switch off. With `linewaitlog` on rhshare and servingshare write one line per act too.
- `rhshare` / `rhsharehh`: swap of `RabbitHole.WaitForEnterSlot` (yields, stub `WaitOrig`). When another Sim
  holds the slot:
  - holder in scope and a plain walker: the Sim returns at once and walks to the slot. It takes no reservation and
    is not in the waiting list, so the holder's `finally` and the hand-over are what they were (4479).
  - the reservation names no living Sim: it is removed, the game's code reserves for this Sim (4484).
  - holder out of scope, or a horse / rider / carrier: the Sim waits in our loop, entered in the waiting list. It
    is the game's loop with three more exits: an exit reason on the Sim (4483; the caller's walk then fails and it
    ends), the holder changing to one it may share with, and a dead holder. After 15 sim-minutes with one holder
    the reservation is removed as the game does. Then the game's own code runs (free slot or handed over).
  - horses, riders, Sims carrying a child and toddlers keep the game's wait (4482 with the kept holders).
- `servingshare` / `servingsharehh`: swap of `ServingContainerGroup.RunBodyForGrabAServing` (yields, stub
  `GrabOrig`) opens a run for a Sim in scope when every Sim in the platter's line and use list is in scope; the
  game's own body runs inside it.
  - `WaitForTurn` for a Sim whose run has not begun its take answers true without entering the Sim, for the
    platter's line and the surface's, while the Sims in that line are in scope (4486 when somebody was there).
  - `ServingContainerGroup.HasFoodLeft` (swap, no yield; one integer test while no run is open): the run's first
    call is the test before the take. Servings that other runs are taking now count as gone; with none left it
    answers false and the game's run ends as at an empty platter (4491). Otherwise the serving is spoken for. The
    run's second call is the game's test after `DecrementServings`, which ends the reservation. Buffets always
    have food. Other callers get the game's answer.
  - `StateMachineClient.SetActor` (`SmcSetActor.cs`; on the combo branch actdelay's swap; one integer test while no run is open): the first call for a
    Sim that has passed the food test is its take; the Sim leaves the platter's use list there, before the first
    yield, so the next Sim's `InUse` test passes (4487 counts takes that began while another was running).

### 14.3 Limits [inferred unless marked]

- Scope is not exact at the platter: a Sim out of scope that arrives while a Sim in scope takes finds the line
  empty and the platter free, so it does not wait either.
- While a Sim takes (a few seconds) the platter is not in use for other interactions (pick up, clean up, drag).
  A platter destroyed in those seconds would make the game's `DecrementServings` run on a dead object.
- A Sim that leaves the enter-slot wait on a cancel is handed to the caller's walk, which has to fail on the exit
  reason. If a route ignores it the Sim walks to the slot and enters.
- A sharing Sim whose walk fails runs the game's retry path, which takes the holder's reservation off; the next
  waiting Sim is then named while the holder still walks. The tables stay consistent, Sims overlap.
- Sims walking to one slot stand in each other's footprint at the door: the obstacle wait there is `clipwait` /
  `simpass`' business (§8, §9).
- `LdsQueueHook.WaitHook` changed: Sims saved in a line by an older build are reset once at the first load
  (docs/242 §2).
- A serving run's identity is the Sim's task: a `HasFoodLeft` call on the same platter from that task before the
  game's own test would be taken for it (none found in the walk).

### 14.4 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/objshare/run.ts`: 29 checks. `build-fixes.ts` builds; selftests `sharelanes`, `clipwait`,
  `standwait` pass; `swap-stack-audit` has the three new rows.
- Live: `objshare-check` once (off `BROKEN`, on `FIXED`, one switch on `MIXED`). Then a storm with the switches
  off and `linewaitlog` on to rank the lines by 4470-4477, before any on arm.
- `rhshare-rush`: a town at 08:00-09:00 on a weekday (school and work), or a festival / showtime venue. Off arm:
  4474 / 4475 and `rhdoor` lines; on arm `rhshare rhsharehh`: 4479 up, 4475 near zero, no `objshare: error at`.
  Cancel a household Sim that waits behind a held slot (hh off): 4483.
- `servingshare-buffet`: a party or a community lot with a buffet table / a platter on a counter and 4+ hungry
  Sims. Off arm: `ServingContainerGroup... line` waits; on arm: 4486 / 4487 up; a platter with 2 servings and 3
  Sims: 4491 once, servings never below 0 (`ObjShareCheck lot`).

### 14.5 Run in the game (2026-11-22, Deck, Sunset Valley new game) [verified]

Four household young adults, nobody autonomous; by hand in session `sh-m1`, then the entries below (exit 0 each). The
forced repros `servingshare-force` and `rhshare-force` stay on the contributor's combo branch: their agent steps
(`add_platter` and others) are not upstream yet. In these runs the `SetActor` hook was actdelay's; here it is
`SmcSetActor.cs` with the same body.

**Repro `servingshare-force`** (run `sv-r1`): a finished group meal on the ground of the front yard (agent step
`add_platter`: `Recipe.CreateFinishedFood`, Group), the Sims 6 m away on four sides, Grab a Serving for three at
once and the fourth 6 s later.

| | off | on (`servingshare servingsharehh`) |
|---|---|---|
| 8 servings, 4 Sims | `linewait: Di Platter household, ServingContainerGroup_GrabAServing target BowlL: BowlLarge line, waited 3.1 sim-min, line length 1, outcome got turn`, Cy 5.9 and Bo 5.0 sim-min (line length 2); 4 plates | no line wait; `servingshare: Di Platter household takes from BowlLarge with 1 other Sim(s), 4 left`, `Cy ... with 2 other Sim(s)`; 4 plates, servings 0 |
| Counters | line waits (4470) 3 more, runs at a busy platter (4485) 1, would (4488) 1 | took with another Sim (4487) 2, line waits unchanged, errors 0 |
| 2 servings, 3 Sims | | exactly 2 plates, servings 0, lines skipped (4486) 1 |
| 1 serving, 3 Sims | | exactly 1 plate, `servingshare: Bea Platter selected does not take from BowlLarge: 1 left, 1 being taken`, last serving refused (4491) 1 (2 in `sh-m1`), servings 0 |

- Sims that come from one side, or through one door, reach the platter one after the other and take 3 s apart
  with the switch on (6 s off): they never meet at it and 4487 stays 0. From several sides the takes overlap.
- 4485 and 4488 count a run only when the platter was in use or had a line when the run began (before the walk):
  orders given at one time leave them at 0. Counters only, not changed.
- The third Sim at a platter with 2 servings found it empty the game's own way; 4491 needs a Sim that asks while
  the last serving is being taken (the 1-serving arm).

**Repro `rhshare-force`** (run `rh-r1`): the four Sims put 20 m before City Hall's doors and ordered Tour City Hall.

| | off | on (`rhshare rhsharehh`) |
|---|---|---|
| Lines | `linewait: Di Rabbit household, VisitRabbitHole target CityHall: CityHall rhdoor, waited 0.9 sim-min, line length 2, outcome got turn`, Cy 2.1, Bea 5.1 sim-min | `rhshare: Bo Rabbit household walks to enter slot 1212927037 of CityHall held by another Sim, 1 waiting`, `linewait: Bo Rabbit household, ...: CityHall rhdoor, waited 0.0 sim-min, line length 1, outcome shared`; the same for Bea and Cy |
| Counters | rhdoor waits (4474) 4, 9.4 sim-min (4475), would (4480) 4 | walked to a held slot (4479) 3, sim-min unchanged, errors 0 |
| After 30 s | all four in the tour | all four in the tour, no reserved enter slot left |

- NPCs shared too in the on arm (`rhshare: Monika Morris npc walks to enter slot ... of Stadium`).
- Not run: the cancel exit (4483), dead reservations (4484), horses and riders (4482).

## 15. Partners shower together; a Sim with no usable toilet takes a shower (`showertogether`, `showerpee`; 2026-11-22, `feat/showershare-1122`, built, default off, run §15.5)

A player's wish: romantic Sims shower together (they clip and come out one at a time), also in the all-in-one
bathroom, and a Sim that has to pee with the toilet busy or no toilet on the lot does it in the shower, as a
shower: no new interaction. Source `ShowerShare.cs`, rules `ShowerShareCore.cs`, counters 4494-4509,
`kCounterSlots` 4510, check `ShowerShareCheck`, selftest `tools/selftest/showershare`, repro `showershare-check`.

### 15.1 How the game's shower, all-in-one bathroom and bladder failure work [verified, decompiled `Sims3.Gameplay` unless marked]

- `Shower.TakeShower.Run` (target `IShowerable`: every shower and shower tub): `SimLine.WaitForTurn` (line of 2,
  waits outside the room's door, evicts after 15 sim-minutes), `RouteToSlotAndCheckInUse(RoutingSlot_0)`, a
  `ShowerPrivacySituation`, `StandardEntry` (use list), a second walk to the slot, the outfit change, its own
  "Shower" state machine (actors `x` and `Shower`), `SimInShower = Actor`, the loop until hygiene is full, then
  `WaitToLeaveShower`, the exit animation and `StandardExit`.
- `SimRoutingComponent.RouteToSlotAndCheckInUse`: `PreRouteCheckForLine` (asks the line once more, never
  waiting), `RouteToSlot`, then `InUse` -> exit reason `ObjectInUse`.
- `WaitToLeaveShower`: `EnableFootprintAndPushSims(824351308, actor)` pushes every other Sim off the exit
  footprint, then sleeps while `IsRoutingSlotObstructed(actor, RoutingSlot_0)`.
- Privacy: `ShowerPrivacySituation.OtherSimCanIgnorePrivacy` is true for a Sim in a romantic relationship
  (`Sim.CanIgnoreNormalPrivacySituationsWith` -> `IsInRomanticRelationshipWith`: the relationship's long-term state
  is romantic). A partner is neither shooed out nor reacted to; nothing had to change there.
- The game's own second Sim in a shower is `Shower.WooHoo`: actor `y` on the first Sim's state machine, on
  `RoutingSlot_0`. There is no "shower with" interaction to unlock, so a partner runs its own Take Shower with
  its own state machine on the same slot.
- `AllInOneBathroom.UseAllInOneBathroom`: its line (6, cut ahead of lower priority), the same in-use walk, no
  privacy situation, a footprint shut while a Sim is inside, the Sim fades out; hygiene and the bladder fill
  (bladder in 5 sim-minutes). No exit wait.
- Bladder: `Motive.MotiveDistress(sim, Bladder)` runs when the motive is at its minimum and queues
  `Sim.BladderFailure` (puddle, embarrassment) unless one is queued. `BuffReallyHasToPee` is added shortly before.
  Toilets fill the bladder with a motive delta on the interaction (`Motives.LerpToFill`).

### 15.2 What is built

`showertogether` (NPCs) / `showertogetherhh` (household and selected Sims too; both Sims must be in scope):

- Rule (`ShowerShareCore.Join`): exactly one other Sim uses the object or is in its line, it runs the same
  interaction there (Take Shower, or the all-in-one bathroom's use; not a bath, a repair, a WooHoo), both are
  humans and no robots, both young adults or older, the game's romantic test holds, and their liking is not
  below zero.
- The line: `LdsQueueHook.WaitHook` (sharelanes' swap of `SimQueue.WaitForTurn`) returns at once for such a Sim
  and notes the two as the object's pair. A third Sim keeps the line.
- The in-use test: swap of `SimRoutingComponent.RouteToSlotAndCheckInUse` (yields, stub `InUseOrig`). Switch
  off: the game's body. Switch on: the game's three steps in the hook, with "in use" passing while every Sim
  using the object is of its pair (so a pair formed during a walk still counts after it). For an all-in-one
  bathroom the partner's walk first opens the footprint the Sim inside shut.
- The exit (showers): swap of `GameObject.PushSimsFromFootprint` (yields, stub `PushOrig`) adds the partner to
  the push's exceptions for footprint 824351308, and swap of `GameObject.IsRoutingSlotObstructed` (8 arguments,
  no yield, stub `ObstructedOrig`) answers the game's wait for a Sim of a pair: obstructed while the partner
  plays its exit and is still in the use list (cap 10 sim-minutes), free otherwise. So the partner in the
  shower does not hold the leaving Sim, and two leaving Sims come out one after the other.

`showerpee` / `showerpeehh`:

- Rule (`ShowerShareCore.Pee`): a human Sim, child or older, no robot, not swimming, on a lot; no toilet, urinal
  or all-in-one bathroom there that is not broken, not used by another Sim, with nobody else in its line (a
  urinal only for a male Sim); and a shower that is not broken and free, or held by a partner `showertogether`
  lets the Sim join.
- At the last warning (swap of `BuffReallyHasToPee.OnAddition`, stub `AddOrig`): the game's Take Shower is
  queued next at high priority, unless the Sim is selectable and has orders from the player.
- At the failure (swap of `Motive.MotiveDistress`, stub `DistressOrig`): the same shower is queued instead of
  `BladderFailure`, and further distress calls are held back while that shower is queued or runs. A shower that
  has not begun within 30 sim-minutes, or that left the queue, gives the failure back to the game, and the Sim is
  not sent again for 60 sim-minutes.
- The bladder: a Take Shower started by such a Sim (pushed or of its own accord, noted in the line hook) gets a
  bladder delta when the shower becomes an actor of its state machine (`StateMachineClient.SetActor`, `SmcSetActor.cs`
  (actdelay's hook on the combo branch); 5 sim-minutes to full), and the bladder is set full when the Sim steps out. Hygiene is the shower's own.
- An all-in-one bathroom is a toilet for this rule: when it is free the game uses it.

`showersharelog`: one `showertogether:` / `showerpee:` line per act.

### 15.3 Limits [inferred unless marked]

- Not run. Open questions for the first run: whether a walk to `RoutingSlot_0` succeeds while the partner stands
  on it (the game's own shower WooHoo does exactly that), whether two "Shower" state machines on one shower
  fight over the door and water effects (they overlap; the first exit closes the door on the second Sim), and
  whether the all-in-one bathroom's shut footprint covers its routing slot.
- Autonomy does not offer a shower that is in use, so a join happens for a directed Sim, for a Sim whose shower
  was queued by `showerpee`, and for a Sim that was already walking there. No autonomy change was made.
- `SimInShower` is the last Sim that began, and is cleared by the first that ends: "WooHoo in shower" may be
  missing on the shower until the next shower begins.
- All-in-one bathroom: no exit wait exists in the game, so both exits may overlap; the second Sim's use starts
  no second sound, and the first exit stops the sound.
- A toilet that cannot be reached counts as usable (no route test is made); a toilet on another level too.
- `showerpee` sends a visitor into the host's shower; the alternative was a puddle.
- The failure is held back for up to 30 sim-minutes while the Sim walks to the shower; its bladder stays at the
  minimum for that time.
- With `showertogether` on, every `RouteToSlotAndCheckInUse` in the game runs through the hook's three steps
  (the same calls in the same order).
- `LdsQueueHook.WaitHook` changed: Sims saved in a line by an older build are reset once at the first load
  (docs/242 §2).

### 15.4 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/showershare/run.ts`: 41 checks. `build-fixes.ts` builds; selftests `objshare`,
  `sharelanes`, `standwait` pass; `swap-stack-audit` has the five new rows.
- Live: `showershare-check` once (off `BROKEN`, on `FIXED`, one switch on `MIXED`).
- Forced repro, partners (outline, existing agent steps): `make_household` with two young adults on an empty
  lot; `build_layout` one room with a door; `buy_object` one shower (then a shower tub, then an all-in-one
  bathroom); `modify_relationship` to Partner (and a control pair: friends; a teen); `set_motive` Hygiene -80 for
  both; `do_interaction` Take Shower for the first, the same for the second once the first is in the use list
  (`ShowerShareCheck lot`). Off arm: the second waits at the door, 4495 up. On arm (`showertogether`
  `showertogetherhh` `showersharelog`): a `showertogether: ... joins ...` line, 4494 up, both in the use list,
  no shoo, 4500 up when both end together, both end standing outside, 4501 = 0.
- Forced repro, bladder (outline): the same lot without a toilet (or with the toilet in use by the other Sim);
  `set_motive` Bladder -95 for the active Sim, no orders. Off arm: the puddle, 4506 up. On arm (`showerpee`
  `showerpeehh`): `showerpee: ... takes a shower ...` and `... bladder fills ...` lines, 4503 or 4504 and 4502
  up, no puddle, bladder full after the shower. Control: a free toilet on the lot -> the game's way, nothing
  counted; no shower -> 4505 and the puddle.

### 15.5 Run in the game (2026-11-22, Deck, Sunset Valley new game) [verified]

Repro `showershare-force` (run `sh-r7`, exit 0; by hand in sessions `sh-m1`, `sh-m2`): four young adults, Bea and
Bo partners, a room without roof, one shower, later an all-in-one bathroom.

| | off | on |
|---|---|---|
| Take Shower for Bea, then Bo | `in use by 1, in line 1`, Bo waits at the door (`linewait: Bo Share household, TakeShower target ShowerBasic: ShowerBasic line, waited 11.9 sim-min, line length 1, outcome cancelled`), would (4495) 1 | `showertogether: Bo Share household, TakeShower target ShowerBasic: joins Bea Share selected in ShowerBasic`, `in use by 2`, joined (4494) 1, both end clean and stand outside, exits held (4500) 1 when both end together (`sh-m1`, `sh-r5`; 0 in `sh-r7`), errors 0 |
| Bladder -97, no toilet, no orders | Pee Self, Embarrassed, Smelly; would (4506) 1 | `showerpee: Di Share household, none: no usable toilet, takes a shower in ShowerBasic ... at the last warning`, `... bladder fills in ShowerBasic`; 4503 1, 4502 1, bladder 98, hygiene 99, no accident |
| All-in-one bathroom | `in use by 1, in line 1`, would 2 | `showertogether: Bo Share household, UseAllInOneBathroom target AllInOneBathroom: joins Bea Share selected`, `in use by 2`, 4509 1, both come out |

- How it looks: both Sims stand on the shower's one place inside each other, under one censor mosaic; from outside
  it reads as one occupied shower. They step out one after the other and dry off side by side.
- Answers to §15.3: the walk to `RoutingSlot_0` succeeds while the partner showers; the two state machines did not
  disturb each other in these runs; the all-in-one bathroom's footprint opens for the partner.
- **Fixed here: a partner that arrives while the other leaves.** Bea nearly clean, Bo 8 s away: Bo joins (no line),
  Bea's exit footprint and then Bea herself cover the slot, Bo's walk fails and his Take Shower ended, where the
  game's line would have held him (`sh-m1`, twice). The walk hook now waits until the partner no longer uses the
  shower (cap 10 sim-min) plus 2 sim-min, takes the route-fail exit reason off and walks again, up to three times:
  `showertogether: Bo Share household: the walk failed while Bea Share left ShowerBasic, waited 6.3 sim-min, walks
  again` (twice in `sh-r7`), then Bo showers. He still plays the route-fail reaction once per failed walk.
- The shower lasts about a minute at speed 1 from hygiene -95, so a second order 20 s late is this late case.
- Not run: 4504 (the failure itself replaced: the last warning always came first), a shower tub, a teen or friend
  as control, a visitor, 4508.
- The forced repro `showershare-force` stays on the contributor's combo branch: its agent steps and the
  harness's `noKeepAlive` flag are not upstream yet.
- Harness: profile-world's `keep_alive` fills every household motive below -50 each 30 s and hid the bladder
  failure in three runs; a repro entry with `"noKeepAlive": true` runs without it.

## 16. No route-fail balloon for looking at things (`viewlenient`; 2026-11-22, `feat/viewlenient-1122`, built, default off, NOT RUN)

A player's remark: "Routing errors contemplating surroundings or viewing something makes no sense." A Sim that
only looks at something needs no exact spot; a failed plan to the chosen spot should not end in the route-fail
balloon when a place with a view is at hand.

### 16.1 How the game routes a spectator [verified, decompiled `Sims3.Gameplay` / `Sims3GameplayObjects`]

| kind | class | route | on a failed plan |
|---|---|---|---|
| contemplate | `Terrain.Contemplate` (Genius trait, autonomous on residential and venue lots) | `PlanToPointRadialRange` 0.3-1 m round the clicked point, valid rooms = the room of one randomly picked object near the Sim | `DoRoute` false: the next object is tried (a balloon each time), with none left "bored" and the interaction ends |
| art | `ViewObjects` (`IViewable`: paintings, sculptures, photos, altars) | `CreateRouteToObject`: a ring of the viewable's min..max distance, one level; in range with a view only a turn | ends |
| performer | `MusicalInstrument.WatchBase<T>` (`Guitar+Watch`, `Drums+Watch`, ...) | `DoRouteForWatchOrDance`: a dance floor near the instrument, else a ring 1 m .. 0.9 x the sound radius in the instrument's room (front half, then all round, then platforms allowed) | ends |
| tv | `TV.WatchTV`, standing | `TV.RouteToCone`: 2-6 m, a 3/8 pi cone in front of the TV, in its room | ends |
| stars | `Sim.WatchTheStars` (two Sims) | `SocialJigTwoPerson.RouteToJigA/B` to a jig placed by `FindGoodDeltaLevelPosition` | both Sims' interactions end |

All of them hand the plan to `SimRoutingComponent.DoRoute`. A plan that failed before the walk gets
`DoRouteFailureBehavior` (the balloon, for a locked door the door reaction) when `Route.DoRouteFail` is set, the
exit reason `RouteFailed` and false. A walk that ends on a failed replan answers false with no balloon of its own
(the balloon there is only for a Sim standing on the goal or a turn jig).

Route failures in the storm logs (`ts3fixes: routefail:` lines of `ts3native-full.log`, all phases) [verified]:

| interaction | no destination | no path | portal locked | aborted | first plan / from a point / replan |
|---|---|---|---|---|---|
| Contemplate (target Terrain) | 296 | 4 | 0 | 0 | 297 / 3 / 0 |
| Watch (Guitar 61, KeyBoard 24, LaserHarp 18, Drums 5, GrandPiano 4, BassGuitar 1) | 1 | 76 | 36 | 0 | 6 / 59 / 48 |
| WatchTV | 6 | 55 | 6 | 0 | 43 / 18 / 6 |
| WatchTheStars (target Sim) | 7 | 25 | 0 | 9 | 35 / 5 / 1 |
| ViewObjects (paintings 4, altar 2) | 0 | 6 | 0 | 0 | 0 / 6 / 0 |

Contemplate's 296 "no destination" plans are the room filter: the picked object's room is not the room of the
point, so the ring has no place at all. `ViewText` (6, a phone) has no route of its own and is left out.
`ListenToGhostStory` (46, a group round a storyteller) and `LookOutWindow` (12, a window's slot) are not in.

### 16.2 What is built

`ViewLenient.cs` / `ViewLenientCore.cs`, no swap of its own: the case is a third step in blockeduse's `DoRoute`
hook (`BuRouteHook.RouteBlocked` -> `RouteReach` -> `RouteView`), reached for a failed plan (the first plan, or a
replan that ended the walk with no exit reason) that blockeduse and reachuse left alone.

- Which: the Sim's running interaction is one of the five kinds (class names, `ViewLenientCore.Kind`), the plan
  failed with no destination, no path, obstructed goal, a Sim on the goal, no free slot or portal locked
  (`PlanKind`), the route would show the balloon (`DoRouteFail`), the Sim is a human on foot.
- contemplate: a standing Sim stays where it is and the route answers "arrived" (the game then turns it to the
  object it picked). A sitting, lying or swimming Sim walks a normal plan to the nearest place within 6 m of the
  point.
- art, performer, tv: the failed route must go to the target (goal within range + 1.5 m). The Sim stands within
  the game's range (the viewable's `MaxDistanceFromObjectToView`; 0.9 x the instrument's `DanceRadius`; 6 m for a
  TV), on the target's level (1.5 m), no light-blocking wall between it and the target (for a painting or a TV a
  point 0.3 m in front of it), for a TV on its front side: it turns to the target, "arrived". Otherwise a normal
  plan to the nearest such place (reachuse's `RuNearPlan`: the target's room first, then any room) is walked and
  tested again at its end.
- stars, or no such place (also a walk that was stopped): the game's own answer (exit reason, false) with the
  route's `DoRouteFail` cleared for that call, so no balloon. A target with no place is not searched again by
  that Sim for 30 sim-minutes (quiet end at once).
- Scope: `viewlenient` = Sims the player does not control, `viewlenienthh` = household and selected Sims, each
  stands alone. Off = compare mode (counted as "would"). `viewlenientlog` = one `viewlenient:` line per act.
- `ReachUse.cs` lost its copy of the search: `RuPlace` and `ViewLenient.cs` share `RuNearPlan` and `RuWall`.

Counters 4510-4525 (`kCounterSlots` 4526): tries 4510, would 4511, exempt 4512, handled by kind: contemplate
4513, art 4514, performer 4515, tv 4516, stars 4517; by outcome: stayed in place 4518, walked to the nearest
place 4519, quiet ends 4520; kept as the game has it 4521, walk stopped or ended with no view 4522, errors 4523
(`viewlenient: error at <site>`), quiet ends while cooling down 4524, tries after a walk 4525.

### 16.3 Limits [inferred unless marked]

- Not in: socials, Go Here, every interaction not named in §16.1, routes to routing slots (blockeduse), aborted
  plans (WatchTheStars has 9), pets, riders, Sims in vehicles.
- Watch the Stars is a pose for two on a jig: only the balloon goes, the interaction ends as before.
- Contemplate in place may look at an object in another room (the game picks it before the route).
- A Sim that stays in place turns at once (`SetForward`, as reachuse does), not with a turn animation.
- A failed route onto a dance floor near an instrument (`RouteOntoDanceFloorAndFaceObject`) is answered the same
  way when it would show the balloon: the Sim watches from the nearest place and is entered in that dance floor's
  use list.
- A TV watched from a place the game's cone would not give (up to 6.5 m, anywhere on the front side): `WatchTV`
  runs its own facing test after the route.
- `RouteReach`'s body changed (it calls `RouteView`): a Sim saved in a reachuse walk by an older build resets once.
- The household switch changes what a player-ordered View / Watch does when its spot is closed (it is done from
  the nearest place); Go Here is never touched.

### 16.4 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/viewlenient/run.ts`: 56 checks ok. reachuse 53, blockeduse 45, showershare 41 ok.
  `swap-stack-audit`: no change. Build ok.
- Repro `viewlenient-check` (any save): `ViewLenientCheck run` off -> `verdict: BROKEN`, on -> `verdict: FIXED`,
  `controls ok=True`; `result` = counters and the last line; `lot` = the TVs, viewables and instruments of the
  selected Sim's lot its plan cannot reach as the game does, and what the rule finds.
- Storms: with the switches off 4510 and 4511 count the cases (Contemplate is common: expect most of 4510 there);
  with `viewlenient` on 4513 and 4518 rise together (contemplate in place), `routefail:` lines for Contemplate /
  Watch / WatchTV stay (they are written at the plan) but no balloon follows; 4523 must stay 0.

### 16.5 Storms (2026-11-22, Deck) and what is still open

Ten route storms s520-s529 (5 on, 5 off, the switches of §16-§18 together): no contemplate route failure happened
in either arm, so the storms did not exercise this rule. Errors 0, crashes 0. **Not run in the game yet**: a forced
repro (a sculpture or a view spot whose view slot cannot be reached) is pending.

## 17. Talk socials from a distance (`socialreach`; 2026-11-22, `feat/socialreach-1122`, built, default off, NOT RUN)

A player's wish, after Sims 4: Sims should be able to chat at a distance (across a counter, a fence, a crowded
room) instead of ending the social with the route-fail balloon. No clipping: every walk is a normal plan.

### 17.1 How the game places a social [verified, decompiled `Sims3.Gameplay.Socializing.SocialInteraction`]

`SocialInteractionA` runs on the starter, `SocialInteractionB` on the partner; both are `SocialInteraction`.

| step | method (task) | route | on a failure |
|---|---|---|---|
| 1 approach | `BeginSocialInteraction` -> `SocialRouteA` (starter) | other level, or farther than 5 m (`kSocialRouteMinDist`) from a partner that is not walking: two ring destinations round the partner, the social's distance .. 3 m (`kSocialRouteRadiusMax`), valid room = the partner's. Else a turn (`PlanRouteTurnToFace`). `DoRoute` | result code `PathPlanToToSocialTargetFailed`, the starter's `Run` leaves the conversation, adds `RouteFailed`, and with a group walks away 3 m |
| 2 placement | `ReceiveSocialInteraction` -> `SetupTwoPersonSocial` (partner) | `RouteSimsToSocial`: the starter's walk to a ring at exactly the social's distance in the partner's room, facing it, planned from the end of the starter's current walk; a turn for the partner. Roles swapped when the starter is outside and not at home and the partner at home. Partner too close to a wall or object (`Route.IsOkToIdleAtCurrentLocation`): a step aside (`Wander` 0.35-0.5 m), then the ring again. Still too close, or in a doorway: `SocialJigTwoPerson` placed at the partner, at the starter, then near the mailbox or in an adjacent room (within 6 m), both walk to its slots | no plan: false. `SocialInteractionB.Run` adds `RouteFailed`, copies it to the starter and waits for the starter's social to end |
| 3 walk and face | both `DoRoute` the routes of step 2; then, when they do not stand exactly face to face at the social's distance (`SimsAreFacing`), the partner and the starter each `RouteTurnToFace` the other | the partner's failed route or turn: step 2's failure. The starter's: its own failure as in step 1 |

Conversations of three or more use `SetupGroupSocial` (positions from `SocialGroupInteractionSituation`); a
baby uses `SetupTwoPersonSocialWithBaby`. Neither is touched.

How the game marks socials whose Sims touch [verified]:

- `ActionData.SocialJig` (the `jig` attribute of the social's data). `SocialJigOnePerson` (the default) = each
  Sim plays its own animation. Any other value (`SocialJigTwoPerson`, `_1Unit`, `_1_25Unit`, `_1_68Unit`,
  `_0_35Unit`, `_Dog_GrowlJig`, `UnderwaterSocial_Jig`) makes `SocialInteractionA.Run` set `mbPairedSocial`,
  and a paired social is refused unless the pair stands aligned at the social's distance
  (`VerifyPositionAndAlignment`).
- `ActionData.ForceCreateJig`, a horse or an adult full-size dog on either side: the social creates its own jig
  (`GetSocialDistanceAndSetupJig`), and both walk to its slots.
- Socials with steps of their own are subclasses or other classes: `PillowFight`, `PlayTagInteraction`,
  `PlayCatchSocialInteraction`, `DanceTogetherA`, `Pool.PoolSocialInteractionB`, `WatchTheStars`, ...

### 17.2 The failures in the storm logs [verified, `ts3fixes: routefail:` lines, all phases]

3,331 lines name `SocialInteractionA` (1,139) or `SocialInteractionB` (2,192), on 1,534 routes (a route that
replans writes one line per failed replan); the biggest group of all 19,338 route-fail lines. The lines do not
name the social (the action key), so the share of talk socials is not known [not measured].

| | A (starter) | B (partner) |
|---|---|---|
| no path | 547 | 1,831 |
| portal locked | 405 | 70 |
| no destination | 187 | 206 |
| planner aborted | 0 | 85 |
| first plan / from a point / replan / replan from a point | 148 / 338 / 619 / 34 | 523 / 283 / 1,363 / 23 |
| goal within 1 m of the Sim / 1-3 m / 3-6 m / farther / another level | 305 / 529 / 89 / 64 / 152 | 1,610 / 353 / 72 / 6 / 151 |
| blocker: a Sim / the placement jig / another object / none named | 206 / 20 / 111 / 802 | 757 / 29 / 667 / 739 |

2,797 lines have their goal within 3 m on the Sim's level. Named blockers besides Sims: beds 271, crib 117,
bathtub 107, sink 65, dresser 56, the two-person jig 45 (small rooms; toddlers are frequent). The partner's
1,610 lines within 1 m are the short moves of step 2 (the step aside, the jig slot, the turn) failing next to a
Sim or a piece of furniture.

### 17.3 What is built

`SocialReach.cs` / `SocialReachCore.cs`. Covered: the plain classes `SocialInteractionA` / `SocialInteractionB`
(no subclass) whose data says `SocialJigOnePerson`, that made no jig of their own, between two humans, no baby,
nobody riding, ridden, swimming or diving (`SocialReachCore.Cover`). Failed plans that count: no path, no
destination, all places obstructed, a Sim on the place; a locked door and an aborted plan keep the game's
answer and are not counted (`PlanKind`).

a. In `DoRoute` (blockeduse's hook, fourth step: `RouteBlocked` -> `RouteReach` -> `RouteView` ->
   `RouteSocial`), a failed plan (the first, or a replan that ended the walk with no exit reason) of a Sim whose
   running interaction is a covered social:
   - within 3 m of the partner (flat), on its level (1.5 m), no light-blocking wall of either Sim's lot between:
     the Sim turns to the partner and the route answers "arrived";
   - else, the starter only, standing, not for a failed turn: a normal plan to the nearest place 0.7-2 m from the
     partner with no wall between (reachuse's `RuNearPlan`: the partner's room first, then any room) is walked;
     it answers "arrived" when the walk ends within 3 m with no wall;
   - the partner never walks; its walk to the game's placement jig is left to the game (it has more tries).
b. `SetupTwoPersonSocial` (swap `SrSetupHook`, with a stub) answered false with no exit reason on either Sim
   and neither social cancelled: with the starter (or the end of its current walk) within 3 m, same level, no
   wall, the pair is placed where it stands: both routes none, and step 3's facing turns both with the game's
   own turn. Else, with a standing starter that is not walking, the starter's route becomes the plan of (a)'s
   second case. The placement jig of the game's failed tries is destroyed (the game's `Cleanup` would do it at
   the social's end).

After either, the game's flow goes on unchanged: sync levels, the conversation, the animation, the outcome.
Scope: `socialreach` = pairs with no Sim the player controls, `socialreachhh` = pairs with a household or
selected Sim; each stands alone. Off = compare mode (counted as "would"). `socialreachlog` = one `socialreach:`
line per act and per kept case. A walk search that found no place is not repeated for that pair for 30
sim-minutes.

Counters 4526-4537 (`kCounterSlots` 4550): tries 4526, would 4527, exempt 4528, paired or jig socials left alone
4529; handled by kind: the starter's route 4530, the partner's route 4531, the placement 4532; by outcome: from
where they stand 4533, walked to the nearest place 4534; kept as the game has it 4535 (reasons in
`SocialReachCheck result`: too far, other level, wall between, sitting or lying, starter still walking, a walk
to the placement jig, cooling down), walk stopped or ended out of reach 4536, errors 4537
(`socialreach: error at <site>`, sites: begin, arrive, placement, lot).

### 17.4 Limits [inferred unless marked]

- Excluded, the game's behaviour stays: every paired or jig social (hug, kiss, slap, fight, handshake, woohoo,
  carry, anything the data gives a two-person jig), every social with a pet, a horse or a baby, every subclass
  (pillow fight, tag, catch, dance, pool socials), conversations placed as a group, another level, a wall
  between, a locked door.
- The talk animations are played where the Sims stand, up to 3 m apart; an animation that hands something over
  or points at the partner is not known from the data and is not excluded when its jig is "one person"
  [not checked per social].
- A Sim that stays in place after a failed route turns at once (`SetForward`); in the placement case the game's
  own turn is played.
- Across a counter or fence the test is the game's light-blocking wall test: a fence is no wall; a half wall or
  window wall is [not checked].
- The partner's failed step aside (`Wander`, no balloon) is answered "arrived" too when the starter is within
  3 m; the game then goes on to its jig tries as after a successful step.
- One social can count several tries (its route, then its placement).
- A turn in place that fails because another Sim overlaps (757 partner lines name a Sim) is the common partner
  case: the social then runs with the Sims as they stand, overlap included.
- `RouteView`'s body changed (it calls `RouteSocial`), `Keep` now passes unstuck (§18): a Sim saved inside these
  helper frames by an older build resets once. `SetupTwoPersonSocial` yields; its swap has a stub
  (`docs/data/swap-stack-audit.csv`).

### 17.5 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/socialreach/run.ts`: 54 checks ok. Build ok, `swap-stack-audit` ok (one new row).
- Repro `socialreach-check` (any save): `SocialReachCheck run` off -> `verdict: BROKEN`, on -> `verdict: FIXED`,
  `controls ok=True`, `members found=True`; `result` = counters, kept reasons, the last line; `lot` = the Sims on
  the selected Sim's lot the game's placement ring cannot reach and what the rule finds.
- Forced repro, not built as an entry: a lot with a counter row (or a fence) across a room, Sim A on one side,
  Sim B on the other, 2 m apart, no way round within the room; `socialreachhh` and `socialreachlog` on; A:
  Chat with B. Off: balloon, `routefail:` line for SocialInteractionA or B, 4526 and 4527 rise. On: the two
  talk across the counter, 4532 + 4533 (or 4530 + 4533) rise, one `socialreach: ... placed where they stand`
  line, no balloon. Control on the same lot: Hug across the counter keeps the balloon, 4529 rises.
- Storms: off, 4526 / 4527 give the share of talk socials among the 1,534 failed routes; on, 4533 should carry
  most of it (2,797 of 3,331 lines are within 3 m), 4537 must stay 0, and the `SocialInteractionA/B` route-fail
  lines stay (they are written at the plan) while the balloons go.

## 18. Boxed-in Sims walk out through objects (`unstuck`; 2026-11-22, `feat/socialreach-1122`, built, default off, NOT RUN)

A player's wish: a Sim or pet that is trapped (furniture put round it, a spot it was reset or snapped to) should
walk out instead of failing every route. This is the one rule here that clips on purpose, so it waits: at least
2.5 sim-minutes (2-3 s at normal speed) and three failed plans from one spot, and it never passes a wall.

### 18.1 What the game has [verified, decompiled]

- `LotManager.RunStuckCheckHelper`: armed for every actor at the nightly lot update, it looks 20-60 sim-minutes
  later at a Sim that stands where it stood, is not on the active household's lot and is in no rabbit hole. On a
  lot: up to `Sim.kNumberOfPlanAttemptsForStuckSim` (10) plans to random lot points; on the world lot: four
  plans of 2 m, selectable Sims only. All failed: looked at again 20-60 minutes later, and the third time the
  Sim is reset (`SetObjectToReset`). `FewerPlans.cs` already wraps it (`StuckCheckRun`, counters 297-301).
- No `Sim.IsStuck`, no per-Sim counter of failed routes: `SimRoutingComponent.DoRoute` answers each failed plan
  on its own (route-fail behaviour, exit reason, false).
- NRaas Overwatch's nightly Stuck Check plans one route per standing Sim and resets as well
  (`OverwatchStuck.cs`).

So a boxed-in Sim on the played lot is never helped, and elsewhere it is reset after up to three sim-hours.

### 18.2 What is built

`Unstuck.cs` / `UnstuckCore.cs`, no swap of its own: the last step of blockeduse's `DoRoute` hook. `Keep`, the
hook's one exit for "the game's answer", now passes `RouteStuck` first, so every failed plan that blockeduse,
reachuse, viewlenient and socialreach leave to the game is seen.

- Signal: failed plans of the kinds no path, no destination, all places obstructed are counted per Sim and spot
  (0.6 m). Three from one spot, the first at least 2.5 sim-minutes ago, with no successful plan of 3 m or more
  from the Sim's spot between them (`BuAfterPlan` clears the count, only while Sims are counted). A pause of 120
  sim-minutes or another spot starts a new count. The game's stuck check stands for count and grace: a Sim it
  found no way for (`StuckCheckRun`'s outcome, any round) is looked at on its next failed plan.
- Never: a Sim that sits or lies in something (posture container), swims, dives, rides or is ridden, is carried
  or moved by a routing parent, a baby, a Sim with an exit reason. A Sim that was looked at is not looked at
  again for 30 sim-minutes.
- Probe (plans only): a normal plan to a ring 3-10 m round the Sim succeeds = it can walk, not boxed in (kept).
  Else a plan with `Route.RouteOption.PassThroughObjects` (walls still block) to the nearest ring, inner radius
  0.75, 1.5, then 3 m, at most 12 m long, whose end is routable (`IsPointRoutable`) and has a normal plan on to
  a ring 3-10 m away (the end is no second box). None = walled in (kept; the game's reset remains the answer).
- Act: the plan through the objects is walked as a real route. Then the failed route is planned again from the
  new spot and walked when it now succeeds; otherwise the game's answer for the failed plan.
- Scope: `unstuck` = Sims and pets the player does not control, `unstuckhh` = household and selected ones; each
  stands alone. Off = compare mode: the signal is counted ("would look"), no probe is made. `unstucklog` = one
  `unstuck:` line per act and per kept probe.

Counters 4538-4549: failed plans left to the game 4538, stuck signals 4539, Sims the game's stuck check found
no way for 4540, would look (off) 4541, exempt 4542, kept: sitting, lying, swimming, riding, carried or
cancelled 4543, kept: can walk 3 m away 4544, kept: walled in 4545, walked out through objects 4546, walk out
stopped 4547, the failed route planned again after the walk out: ok 4548, errors 4549
(`unstuck: error at <site>`, sites: begin, after the walk, plan seen, game signal, lot).

### 18.3 Limits [inferred unless marked]

- "Boxed in" means no normal plan to any place 3-10 m away. A Sim shut in a doorless room larger than that, or
  on an island, is not helped (walled in or "can walk"); a Sim in a pool with no ladder is excluded.
- A room whose only door is blocked by an object counts as boxed in: the Sim walks out through that object.
- Whether a pass-through-objects plan may end inside a footprint is not known; the end is tested with
  `IsPointRoutable` and a normal plan on from it [not run].
- The signal needs the Sim to try to walk: a Sim that stands idle and never plans is not seen (the game's check
  and its reset remain).
- With the switches off the signal count (4539, 4541) includes Sims the probe would call free: three failed
  plans from one spot over 2.5 minutes is common for a Sim whose targets are closed, not only for a boxed-in
  one. The probe count is only known with a switch on (4544 against 4546).
- Every failed plan now costs one table lookup; every plan one count test while Sims are counted (as blockeduse's
  way-out test).
- The count table holds 256 Sims; when full, counts older than 30 sim-minutes go.

### 18.4 Checks (2026-11-22, no game)

- `node tools/selftest/unstuck/run.ts`: 50 checks ok. reachuse 53, viewlenient 56, blockeduse 45 ok.
- Repro `unstuck-check` (any save): `UnstuckCheck run` off -> `verdict: BROKEN`, on -> `verdict: FIXED`,
  `controls ok=True`; `result` = counters and the last line; `lot` = the probe for the selected Sim and up to
  12 other Sims and pets on its lot.

### 18.5 Run plan

- Forced repro, not built as an entry: in buy mode put four pieces of furniture (counters or bookcases, no
  seats) round a standing household Sim in the middle of a room; `unstuckhh` and `unstucklog` on;
  `UnstuckCheck lot` must name it "boxed in, a way out through objects". Order Go Here three times across the
  room, 2.5 sim-minutes or more from the first to the third. Off: three balloons, 4539 and 4541 rise by one. On:
  at the third the Sim walks out through the furniture (4546, one `unstuck: ... walked out through objects`
  line) and then walks to the clicked point (4548). Controls: the same Sim seated on a chair inside the box is
  kept (4543); a Sim in a doorless walled room is kept (4545); an unreachable Go Here target for a free Sim is
  kept (4544).
- Storms: off, 4538 against 4539 says how often the signal fires; on (`unstuck`), 4544 is expected to carry
  nearly all of it and 4546 to be rare; 4549 must stay 0.

### 18.6 Storms for §17-§18 (2026-11-22, Deck)

Ten route storms s520-s529 (5 on, 5 off; §16-§18's switches together). `socialreach` acted once: `npc Liliana
Ichtaca, SocialInteractionB Share Interests -> Edward Dregg (FailedBecauseNoPathToDestination, a turn): talks from
where it stands`. `unstuck` walked a Sim out once (0.7 m; its route still had no plan afterwards). Errors 0, crashes
0; hitches per storm 4.8 on vs 5.8 off. **Not run in the game as a forced repro yet** (pending).
## 19. Crowded transport portals are skipped (`crowdport`; 2026-11-22, `feat/portalcrowd-1122`, built, default off, NOT RUN)

A player's wish: at elevators, rabbit holes, the subway and the like a Sim may be teleported when too many Sims
are going in. These count as portals for the timing rule (§8.7), so they may act almost at once: a crowd is
`kCrowdPortMin` Sims (3) waiting for or using the portal, this Sim included, or the Sim's own wait behind
another Sim has passed `kCrowdPortWait` sim-minutes (1). A single Sim with nobody in its way walks as in the
game. Where the game has a teleport of its own, that path is used.

### 19.1 Transport portals with a line [verified, decompiled `Sims3.Gameplay` / `Sims3GameplayObjects` unless marked]

| Portal | How Sims wait | Timeout | The game's own skip |
|---|---|---|---|
| Elevator (`ElevatorDoors`, `ElevatorInterior`) | `PortalComponent.AcquireLaneRouteAction.WaitInLine`: the doors' `SimQueue` (`kMaxSimsInElevatorLine` 12, stay where you are, ordered by distance), asked again every 0.25 sim-min while the lane (1 per door) is not locked | line 15 sim-min (`kElevatorSimQueueWaitBeforeTeleportSkipTime`), lane 30 (`kElevatorGiveupTime`) | `ElevatorDoorsPortalComponent.TryTeleportSkip` after the line timeout or with 2 riders in the car: doors open here, car not in use, same direction, then `OnPortalStart(bAlwaysTeleport)`: fade, set into the car, replan |
| Rabbit hole, going in (`RabbitHole.AnimateEnterRabbitHole`) | `WaitForEnterSlot`: one Sim holds an enter slot until its walk to it ends; the others sleep 10 ticks a round, blind to cancels | a reservation is broken after 15 sim-min per holder | none for a walking Sim; `doRoute: false` (stations) enters from where the Sim stands |
| Rabbit hole, coming out (`AnimateExitRabbitHole`) | NPCs sleep 30 ticks a round until `kNpcExitFreq` (15 sim-min) has passed since the last Sim left; then `GetExitSlot` (one Sim per exit slot, 15 sim-min) | one NPC per 15 sim-min, no upper bound | `CanSimSkipExitWait`: selectable Sims, school pupils; `rhexitunseen` adds unseen NPCs (docs/613 §2) |
| Subway (`Subway.SubwayPortalComponent`), hover train (`HoverTrainStation`) | no line: lane 0 (in) and lane 1 (out) are one-way, and `GetFreeRoutingLane` hands a lane to every Sim that starts at the same slot; `IsLaneUnobstructed` is always true. In: `AnimateEnterRabbitHole(doRoute: false)` at the lane's slot. Out: `AnimateExitRabbitHole`, so arriving NPC riders stand in the exit pacing above | ride `TimeToDestination` + `kTravelExiting` | the entry is already a fade at the slot |
| Tube elevator (`TubeElevator`, Into the Future), firefighter pole | `SimLine.WaitForTurn` (tube: 3 long, 15 sim-min), then an animation with the object as an actor | 15 sim-min, then the interaction fails | none |
| Time portal | `RouteToObjectRadialRange` 1.5 m, no line | - | - |
| Showtime venues, stadium, school, offices | rabbit holes: the two rows above (school pupils skip the exit pacing) | | |
| Taxi, own car, boat taxi, school bus, carpool [inferred, not read again for this section] | one vehicle per Sim or group; no shared line found in earlier work (docs/642) | | |

### 19.2 What is built

Switches `crowdport` (Sims the player does not control), `crowdporthh` (household and selected Sims too),
`crowdportlog` (one `crowdport:` line per act); tunables `kCrowdPortMin` (3, never under 2), `kCrowdPortWait`
(1 sim-minute, 0-15). Rules in `CrowdPortCore.cs`, game side in `CrowdPort.cs`.

| Kind | Where | What happens |
|---|---|---|
| Elevator | `SimQueue.WaitForTurn` hook (sharelanes' `LdsQueueHook.WaitHook`), doors' own line only | Crowd or long wait, and the skip's own conditions hold (doors open, car free, same direction, no exit reason on the Sim): the wait is answered false with `TimedOut`, exactly what the game's line returns after 15 sim-minutes, so `WaitInLine` runs `TryTeleportSkip` itself. Else the Sim stands in the game's line with the timeout cut to `kCrowdPortWait` (or what is left of it), after which the game tries its skip. |
| Rabbit hole, in | `RabbitHole.WaitForEnterSlot` hook (objshare's), a slot held by another Sim, when `rhshare` does not already walk the Sim there | Our wait (at most `kCrowdPortWait`; a cancel, a free slot or the game's hand-over ends it; the Sim is in `WaitingToEnterSims` meanwhile). On a crowd or at the end of it: fade out, `SetPosition` on the enter slot, fade in (the sequence of the game's elevator skip). No reservation is taken; the game's route to the slot (now zero long), door, walk-in animation, use list, posture and events follow unchanged, and its cleanup finds the tables as with `rhshare`. Holder out of scope or the Sim over 40 m away: the game's wait. |
| Rabbit hole, out | new swap `RabbitHole.AnimateExitRabbitHole` (5 arguments; with the switch off the game's body alone) | An NPC's pacing wait is ours: the game's loop, plus a burst: when `kCrowdPortMin` NPCs wait at one rabbit hole, every one waiting at that moment goes on (the game's body is called with `skipWait`). `GetExitSlot` still gives one Sim per exit slot, so the door paces them. `CanSimSkipExitWait` is asked once, as before. |
| Station | the two rabbit hole rows (a `Subway` or `HoverTrainStation` counts as "station") | Going in by the portal has no line (§19.1). Arriving riders leave with the crowd. |
| Other | the line hook | A crowd in a tube elevator's or firefighter pole's line is counted and logged; the game's line is kept (its animation uses the object as an actor). |

Horses, riders, Sims carrying a child and toddlers keep the game's code everywhere, so a carried child is
never split from its carrier. The scope test is the plain player-Sim test: the experimental `HouseholdToo` flag
does not put household Sims in scope, only `crowdporthh` does.

### 19.3 Limits [inferred unless marked]

- Not run in the game.
- Rabbit hole, in: the brief asked for no door animation. The game has no path that puts a walking Sim inside
  without `AnimateEnterRabbitHole`; its tail (door, walk-in, fade) is kept so every piece of bookkeeping is the
  game's. Seen: the Sim fades where it stands, appears on the slot and walks in, overlapping others there.
- Elevator: the skip needs open doors on the Sim's floor. A car that is elsewhere is waited for as before, with
  the game's skip tried every `kCrowdPortWait` instead of once after 15 sim-minutes. A faked timeout whose skip
  the game then refuses (`OnApproachingPortalObject` false) lets the Sim try the lane without being in the line.
  The game clears the Sim's exit reasons after a refused skip, as it does after its own timeout.
- Rabbit hole, out: a burst resets nothing in the game's clock but its usual stamp, so the next NPC waits 15
  sim-minutes again unless a new crowd forms. Two waiting NPCs keep the game's pacing.
- A household holder with `crowdporthh` off keeps every Sim behind it on the game's wait.
- Tube elevators and firefighter poles are counted only.

### 19.4 Checks (2026-11-22, no game)

- `node tools/selftest/crowdport/run.ts`: 46 checks ok. objshare 29, sharelanes ok.
- Swap audit: one new row (`CpExitHook.ExitHook`, yields, stub remap).
- Repro `crowdport-check` (any save): `CrowdPortCheck run` off -> `verdict: BROKEN`, on -> `verdict: FIXED`,
  `controls ok=True`; `result` = counters 4550-4565 and the last line; `lot` = elevator doors with a line on the
  selected Sim's lot, rabbit holes with reserved enter slots or NPCs in our exit wait.

### 19.5 Run plan

Forced repros, not built as entries; `crowdporthh` and `crowdportlog` on, each off then on:

- Elevator: a high-rise lot, 5 household Sims on the ground floor, all ordered Go Here to an upper floor at
  once. Off: `linewait:` lines for `ElevatorDoors`, Sims stand up to 15 sim-minutes. On: `crowdport: elevator:
  ... skips the line` per Sim from the third on (4550), 4561 while the car is away, no Sim left at the doors.
- Rabbit hole: the same 5 Sims ordered into one rabbit hole (bookstore, Attend Class) at once, `rhshare` off.
  Off: `linewait: ... rhdoor` waits. On: `crowdport: rabbit hole in:` lines (4551), every Sim inside, 4563 for
  slots that came free first. With `rhshare` on as well the Sims walk (4479) and 4551 stays low.
- Subway (Bridgeport): 5 Sims ordered to a far lot so that they route through one station. Expected in both
  arms: no lane wait going in; `station out` lines only when NPC riders arrive together.
- NPC exits: any office tower at closing time with `rhexitunseen` off, camera on the door. Off: 4564 stays 0
  (the hook asks nothing), NPCs come out 15 sim-minutes apart. On: 4564 counts the waits, 4552 the Sims that
  left with a crowd, 4565 those the game's pacing let out.
- In every arm 4556 must stay 0 and no `crowdport: error at` line may appear.

### 19.6 Storms (2026-11-22, Deck)

Route storms s520-s529 with the switch on in half: 3 rabbit-hole-in acts at a busy diner and grocery (`is set on
enter slot ... 2 Sims there, waited 1.3 sim-min`), 7 NPC exit waits ended by the game's own pacing, errors 0.
**Not run in the game as a forced repro yet** (pending): crowded elevators, the exit burst and stations did not occur.
## 20. WooHoo partners and paired socials are snapped onto their spots (`woohoosnap`, `pairsnap`; 2026-11-22, `feat/woohoosnap-1122`, built, ON since 2026-11-29 incl. woohoosnaphh / pairsnaphh (Rodney: household-rule exception), §48)

A player's wish: "WooHoo. If they get to kissing and just can't reach the bed, one of them, or the shower or wherever
they are woohooing, you can teleport them, that's a big issue a lot of times." `WooHooSnap.cs`, rules in
`WooHooSnapCore.cs`. The game's tests (age, relationship, privacy, object in use) are untouched; only the walk is
replaced.

### 20.1 How the game routes the two partners [verified, decompiled `Sims3GameplayObjects`, `Sims3GameplaySystems`, `Sims3StoreObjects`]

The social's callback (`SocialCallback.OnWooHoo` / `OnTryForBaby`) asks the object's own social
(`IWooHooSocialInteraction.PushWooHoo`) or, without one, the nearest bed. Each partner then walks by itself; every
walk ends in `SimRoutingComponent.DoRoute`, and a failed one ends the WooHoo for both (a plain `return false`, the
other side times out after 30 s or sees the missing partner).

| object | starter | partner | after the walk |
|---|---|---|---|
| bed, tent, igloo | `EnterRelaxing`: `RouteToUnusedPart`; then `Beds.WooHoo` (the only `IIsWooHoo`) from the queue | `EnterRelaxing`: `RouteToUnusedPart` | `PartData.IsRoutingSlotObstructed` ends Relax on a closed slot |
| shower, shower tub | `Shower.WooHoo`: ring 1.5-4 m (result unused), then `RouteToSlot` slot 0 | `TakeShower` (`HavingWooHoo`): `RouteToSlotAndCheckInUse`; linked to the starter's | exit waits while slot 0 is obstructed (no time limit) |
| all-in-one bathroom | `WoohooInAllInOneBathroom`: `RouteToSlotAndCheckInUse` slot 1 | `...B`: `RouteToSlot` slot 2 | 30 s wait for the partner |
| wardrobe | `WooHooInWardrobeA`: radius 1.5 m, then a slot 0 route | `WooHooInWardrobeB` goes first: `RouteToSlotAndCheckInUse` slot 0 | each watches the other's interaction |
| leaf pile, hay stack | `WoohooInPileOrStack`: `RouteToSlotListAndCheckInUse` | `...B`: cone 1-2 m, then a slot route | `CanWooHooIn`, 30 s wait |
| sarcophagus, time machine, bot station, box of mystery | `<Object>+WooHoo`: `RouteToSlotAndCheckInUse`; the partner's interaction is made after it | the same class: a slot route that ignores the starter | `ActorsUsingMe` |
| actor trailer, photo booth | `<Object>+WooHoo`: slot 0 | the same class, linked | `HasSpaceFor` |
| elevator | `ElevatorDoors+WooHoo`: ring at the doors, then slot 0 of the car | the same, slot 1 | three 30 s sync waits |
| underwater cave | `WoohooInCave`: slot 0 | the same, after the starter | sync |
| gypsy caravan, resort tower | rabbit hole entry (`RouteNearEntranceAndEnterRabbitHole`) | the same | |
| hot tub, sauna, treehouse, fairy house, hot air balloon | no walk in the WooHoo: both are in the object already (`GetIn` earlier, an ordinary slot route) | | |
| rabbit holes (`WooHooInRabbitHoleWith`) | no walk: both are inside | | |

Paired socials (kiss, hug: `ActionData.SocialJig` other than one-person): §17.1's three steps, then
`SocialInteractionA.VerifyPositionAndAlignment` refuses to play unless the two face each other (dot product -1
within 0.001), stand at the social's distance within 2 mm and at one height within 0.133 m. A social with its own
jig (`ForceCreateJig`) places it with `SocialJigTwoPerson.PlaceJig` and plans `RouteToJigA` / `RouteToJigB` (slot
routes on the jig); a failed plan there ends the social before any walk.

### 20.2 What is built

`woohoosnap`, first step of the `DoRoute` hook's chain (BlockedUse.cs), for a failed plan (no destination, no free
slot, places obstructed, no path, a Sim on the place, the start closed) of a human whose running interaction is a
WooHoo step: a class named `WooHoo` / `Woohoo` / `TryForBaby` (with the class it is nested in), an interaction
linked to one (the shower's `TakeShower`), or a bed's `EnterRelaxing` while a bed WooHoo of the pair waits in a
queue. Sim, partner and object must stand on one lot (not the world lot).

1. Walk up: unless the Sim stands in the object's room within 3 m, the game's "near the object" plan (1-3 m) is
   walked when there is one. With none the Sim is moved from where it stands (another level, a closed room).
2. Snap: onto the nearest wanted slot of the route (parts in use are never wanted), facing as the slot does; the
   route answers "arrived" with that slot. A route without slots (the ring round a shower, wardrobe or elevator):
   onto a free place the game's placement search finds at the route's goal.
3. The Sim is remembered for blockeduse's way out (§10.3 step 4), counted in 4574 when it is used.
4. `GameObject.IsRoutingSlotObstructed` (ShowerShare.cs's hook) answers "free" for a Sim that was let onto a closed
   slot of that object, by this rule or by blockeduse. Before, a bed's Relax ended right after blockeduse's snap
   and a shower's exit would have waited for the closed slot without limit.

`pairsnap`, for paired socials of two humans (no baby, nobody riding, swimming or sitting) within 3 m on one level
(height within 0.133 m):

- a. `SetupTwoPersonSocial` answered false (SocialReach.cs's hook; its talk rule looks first): the partner (the
  hook's own Sim) is put at the social's distance from the starter, or from the end of the starter's walk: the
  first of eight ring places (towards where it stood, then 45, 90, 135 degrees to either side, then behind) with
  no wall between that is routable, else the first without a wall. Both face each other; no routes.
- b. In `DoRoute`: a failed plan or walk of either Sim in such a social: onto its jig slot (within 4 m) when the
  route leads to a jig, else onto a ring place round the other; while the other still walks the Sim only turns.
- c. `SocialJigTwoPerson.PlanRouteToJigA` / `RouteToJigB` answered a failed plan: planned again with "pass through
  objects" and "no slot obstruction test" (walls count); a plan of at most 6 m is kept and walked.

Scope: `woohoosnap` / `pairsnap` = pairs without a Sim the player controls, `...hh` = pairs with one; each alone.
Off = compare mode (4567 / 4577). Counters 4566-4581 (`kCounterSlots` 4582, table in docs/registry.md). Lines with
`woohoosnaplog` / `pairsnaplog`: `woohoosnap: <who> <Sim>, <Interaction> with <Partner> -> <Object> (...): snap <m>
to slot ... | kept, <why>`, `pairsnap: ... the partner snaps ... | snap ... onto the jig slot | planned through
objects | kept, <why>`, `...: snap out from ... to ...`; errors always: `woohoosnap: error at <site>`,
`pairsnap: error at <site>`.

### 20.3 Not built, and why

- Hot tub, sauna, treehouse and fairy house: the walk is an ordinary `GetIn` long before the WooHoo; blockeduse's case.
- Rabbit hole WooHoo: no walk. Hover train WooHoo: a group walk (`RouteOutside` with a follower).
- A social's jig that cannot be placed at all (`PlaceJig` false) and a starter's approach from beyond 5 m.
- Horses and pets (box stall, pet house).

### 20.4 Limits [inferred unless marked]

- A snap is a visible jump, for WooHoo of any length on the lot. The Sim then stands in or behind what closed the slot.
- The partner is read from the interaction's target, its linked interaction or a Sim field; when none is set yet
  (the starter of a sarcophagus WooHoo before the partner's interaction exists) scope is decided by the Sim alone.
- Rule a moves the partner from its own task and sets the starter's facing from there; a starter still walking is
  left to the game's facing step, and the game's alignment test then decides (2 mm).
- A ring place that is not routable leaves the Sim in furniture until its next plan (blockeduse's way out).
- Rule 4 changes blockeduse too (default off): a Sim it let onto a slot is no longer refused at that object.
- `RouteBlocked` gained one step: Sims saved while they walk a "near" or clip route of the hook are reset once at
  the first load with this build (docs/242 §2). Two new swaps (plans only, with stubs).

### 20.5 Checks (2026-11-22, no game) and run plan

- `node tools/selftest/woohoosnap/run.ts`: 56 checks. `WooHooSnapCheck run | result | lot`, `PairSnapCheck run |
  result | lot`. Repros `woohoosnap-check`, `pairsnap-check` (rules, counters, lot lists). Not run.
- Forced repro `woohoosnap-force` (outline): `make_household` two young adult partners (romantic interest set) on an
  empty lot, `build_layout` a room with a double bed in the middle, `bed_setup` closes one side with a fridge on its
  routing slot (as `makebedboth-force`), autonomy off; order WooHoo on the bed. Off: the second Sim's
  `routefail: ... EnterRelaxing`, 4566 and 4567 count. On (`woohoosnap`, `woohoosnaphh`, log): `woohoosnap: ... snap
  ... to slot`, 4569 = 1, both Sims in the bed, the WooHoo plays; afterwards 4574 or blockeduse's "walked out".
  Second arm: the same with a shower whose slot a dresser covers (4570).
- Forced repro `pairsnap-force` (outline): the same household, a room cut by a row of counters with one Sim on each
  side 1.5 m apart (`move_sim`), order Kiss. Off: route-fail balloon, 4576 / 4577. On: `pairsnap: ... the partner
  snaps`, 4579 = 1, the kiss plays, no `kept` line.
- Pass: 4575 = 0 and 4581 = 0, no `error at` line, no Sim left in furniture after its next walk, `applied` shows
  the two jig swaps `ok`, `blockeduse-force` and `showershare-force` unchanged.

## 24. A failed walk to an object's slot list or seats is tried again (`slotretry`; 2026-11-24, `post/slotretry-1124`, built, default off, run §24.4)

### 24.1 Which routes take a list [verified, decompiled `RoutingComponent.cs`, `SimRoutingComponent.cs`, `Sim.cs`, `Sit.cs`, `SittableComponent.cs`, `Sink.cs`, `Fridge.cs`, `TV.cs`]
- `RoutingComponent.RouteToSlot(obj, Slot[], preferred, out index, petFacing, ignore)`: every `Slot[]` overload of
  `Sim.RouteToSlot` and `SimRoutingComponent.RouteToSlotList` / `RouteToSlotListAndCheckInUse` (33 + 82 call sites in
  the decompiled packs) end here. One plan to all slots, `DoRoute`, the chosen index from the plan's slot.
- `SimRoutingComponent.RouteToUnusedPart(parts, preferred, ...)` (15 call sites): seats through
  `SittableComponent` / `MultiSeatObject.RouteToForSitting` (nearby seats of a seating group included), beds
  (`EnterRelaxing`, `EnterSleeping`), sauna, trampoline, sandbox. One plan to the routing slots of every free part
  (`PlanToUnusedPart`, weights 1000 preferred / 500 / 250 taken on the way / 0 in use). EA loops (up to 5) only when
  the walk reached a part someone took meanwhile; a failed plan or walk ends there.
- A failed plan in `SimRoutingComponent.DoRoute` runs `DoRouteFailureBehavior` (balloon, route-fail animation; off
  when `Sim.PlayRouteFailFrequency` is `NeverPlayRouteFail`) and adds `ExitReason.RouteFailed`.
- Not list routes, so not touched: the five interactions with the most route fails in s496-s529 are WatchTV (24,
  `TV.RouteToCone` or a sofa seat through `RouteToForSitting`), PillowFight (27) and PlayTag (17) (jigs: `pairsnap`
  rule c), WashDishes (17, `Sink.RouteToSink` = `RouteToSlotAndCheckInUse` to slot 0, slot 1 for a child) and
  Fridge_Have (9, `Fridge.RouteToOpen` = `PlanToSlot(RoutingSlot_0)`). A single-slot caller animates from that one slot.
- "The nearest identical object" is not built: every caller keeps its own `Target`; `Sit.Run` would take another
  container's part, the other part users (beds, sauna) would not.

### 24.2 What is built
- `slotretry` (`SlotRetry.cs`, `SlotRetryCore.cs`, counters 4602-4609, `SlotRetryCheck`, selftest
  `tools/selftest/slotretry`). Swaps (both with a stub): `RoutingComponent.RouteToSlot` (the `Slot[]` core overload)
  and `SimRoutingComponent.RouteToUnusedPart`.
- The game's try runs with the Sim's route-fail behaviour off (`PlayRouteFailFrequency`, the pattern EA uses itself).
  When it fails, a human Sim (not riding) on its own task gets up to 2 retries if: no exit reason besides
  `RouteFailed` (cancelled or interrupted Sims keep the answer), the object stands, no other Sim uses it (slot lists;
  parts in use are never planned to, as clipwait leaves objects in use alone), and a free slot or part is left.
- The slot or part the failed walk led to is dropped when the Sim walked (at least 0.5 m) and another one is left; a
  plan that failed where the Sim stands is tried again after 15 ticks. Retry 1 is quiet, retry 2 has the Sim's own
  route-fail behaviour, so a case nothing helps ends as in the game (one balloon).
- One switch for every human Sim (the result is a real walk, docs/686 user rule "routing: better, not identical").
  Off = compare mode (`would`). `slotretrylog`: `slotretry: retry N worked | retries failed, the game's answer | would
  retry | kept, <why>: <who> <Sim>, <Interaction> -> <Object> (<n> slots | parts, walked m | plan failed)`.

### 24.3 Limits [inferred]
- A plan that failed for a wall or a closed room fails again; the retry only costs one more plan (async with
  `[RouteAsync]`) and 15 ticks before the game's answer.
- The same object only. Single-slot routes (sinks, fridges, TV slots, toilets) are left as they are.

### 24.4 Run in the game (2026-11-24, Deck, Sunset Valley new game, storm A/B s534 off / s535 on, 5 min each, seed 152) [verified]
- Smoke first (repro `pairsnapjig-force` load r4-rp4, `SlotRetryCheck run`): both swaps applied (`members found=True`),
  rules and controls as the selftest.
- Route fails per interaction (`routefail:` lines, spot probes left out): off 30 (SocialInteractionA 19, TakeShower 3,
  PillowFight 2, GetInCarpool 2, one each PlayOn, Contemplate, GoHome, SocialInteractionB); on 31
  (SocialInteractionA 23, WashDishes 2, Bed_ReadToSleep 2, one each SocialInteractionB, PutAwayLeftovers, CleanSink,
  Bake). Neither storm had a WatchTV or Fridge_Have fail; the s496-s529 top five are single-slot or jig routes
  (§24.1), so slotretry could not change them.
- slotretry cases: off 10 kept (9 with another exit reason, 1 with no free part: Jack Bunch to a loveseat with both
  seats taken), would 0. On 7: 6 kept (5 another exit reason: DisposeOutside, VisitLot at a door, TakeBath, SitAndWait,
  BedMakeBed; 1 no free part), 1 retried: `retries failed, the game's answer: household Ethan Bunch, none -> SofaClub
  (3 parts, 1 free, walked 1.0 m)`. Retries that worked: 0. Errors 0 in both arms; no stuck Sim or odd walk seen.
- Reading: a failed list or part route in a storm almost always ends with an exit reason besides `RouteFailed`, so the
  gate keeps it; the gate is right for cancels, but which reasons these are is not known yet. The kept line now
  names `Sim.ExitReason` (build r4b); run s536 (§24.5) reads them. NOT PROVEN: no retry has worked yet.

### 24.5 Which exit reasons (2026-11-24, s536, slotretry on, build r4b, same storm) [verified]
- 13 cases, 0 retried, errors 0. Kept: 11 with another exit reason (log lines: 20x `HigherPriorityNext`, 2x
  `Finished`), 2 with no free part (both parts of a bed taken). Route fails per interaction: 27 (SocialInteractionA 9,
  PlayCatchSocialInteraction 5, Sit 4, ...).
- Reading: in a storm, a failed slot-list or part route is almost always a walk that was cancelled because the next
  interaction had a higher priority, not a real route failure. Keeping these is right, since a retry would override
  the queued action. The real case (RouteFailed alone, a free slot left) is rare: 1 in 3 storms (§24.4 Ethan Bunch ->
  SofaClub, and the retry failed too). slotretry is harmless but has little to do. It stays default off, NOT PROVEN.

### 20.7 Rule c in the game: Pillow Fight by a bed (2026-11-24, Deck, Sunset Valley new game, repro `readwalk-pairjig-force`, runs r4-rp1 to r4-rp4) [verified]
- Layout: Bo of the active household ringed by eight fridges (`box_in`), Bea 2.3 m away, a single bed by the ring.
  `Sim.PillowFight.CreateAndPlaceJig` puts its two-person jig by the bed nearest the target (`FindGoodLocationNearby`
  from the bed's position), so the jig stands away from the pair.
- Two bugs of rule c, fixed: (1) its reach was the 3 m pair rule, measured to the partner, so a jig by a bed 4.9 m
  away was "too far" (r4-rp1); now the reach is the Sim's distance to the jig, at most the 6 m clip walk
  (`WooHooSnapCore.JigStep`). (2) It planned again with `Route.Replan`, which re-plans the last plan (its
  decompiled body hands `PlanResult.mDestination`, which a failed plan lacks, to the plan callback) [inferred]; in
  r4-rp2 that plan failed, now a fresh `Plan` / `PlanFromPoint`, which succeeded in r4-rp3 and r4-rp4. The keep line names the plan result and length.
- r4-rp3: the plan through objects was 6.9 m (the jig 5.1 m away, kept by the 6 m cap). r4-rp4 (bed by the ring):

| | off (`pairsnap` + `pairsnaphh` off) | on |
|---|---|---|
| Ask To Pillow Fight, Bo boxed in | `routefail: Bo Jig ..., SocialInteractionB target Sim, Plan async FailedBecauseNoPathToDestination blocker Object ... FridgeCheap`; would 1; no fight | `pairsnap: household Bo Jig -> SocialJigTwoPerson with Bea Jig (FailedBecauseNoPathToDestination, jig plan): planned through objects, 2.8 m`; walk through objects 1, kept 0, errors 0; Bo walks out through a fridge and both run `Pillow Fighting` (`Sim+PillowFight` / `SocialInteractionB`) |

- The look: the fight plays on the jig's own slots (the game's slot routes end on them), so no 2 mm alignment step is
  involved; Bo stands outside the ring afterwards. Not run: an NPC pair (`pairsnap` alone), rule b.

## 21. A partner busy with an autonomous action is pulled to the waiting half (`partnerpull`; 2026-11-24, `post/partnerpull-1124`, built, ON since 2026-11-29 with the #785 household exemption (partnerpullhh off), run §21.4, §48)

### 21.1 The wait [verified, decompiled `Sims3GameplayObjects` `Bed.cs`, `Sims3GameplaySystems` `Sim.cs`, `SocialInteraction.cs`, `InteractionInstance.cs`, `InteractionQueue.cs`]
- Bedtime story: `Sim.ReadToSleep.Run` adds the child's `Bed_BeReadToSleep` with `InteractionQueue.Add` (end of the
  queue, the parent's priority). `Bed.Bed_ReadToSleep.Run` (parent) then loops `Simulator.Sleep(0)` until the child's
  head is that half and the child moves into a bed. A child busy with a long autonomous action keeps the parent
  standing until it ends.
- Socials: `SocialInteraction.PushSocialB` adds the `SocialInteractionB` half at the end of the partner's queue and
  cancels only other queued linked interactions of lower priority (`CancelNonBSocialInteractionsFromQueue`). The
  starter then waits in `InteractionInstance.StartSync` (pre-sync loop, `kNumMinToWaitOnPreSync` 15 sim-min) and
  `Sim.WaitForSynchronizationLevelWithSim` (`kNumMinToWaitOnSyncStart` 30 sim-min). `npcbusypartner` (docs/577 §4)
  ends the NPC-only case after the pre-sync. It does not pull the partner.
- `InteractionQueue.PrioritizeInteraction(ii)` is the game's own "do this next" path. It moves `ii` behind the current
  interaction and adds `InterruptionRequested` to the Sim (part of `ExitReason.Default`), so the current interaction
  ends through its own exit. A timed stage with 10 sim-min or less left is refused
  (`kMaxMinutesRemainingNotToAutosolve`). Interruptible tradeoffs get `ShouldReenque`.

### 21.2 What is built
- `partnerpull` (`PartnerPull.cs`, `PartnerPullCore.cs`, counters 4582-4589, `PartnerPullCheck`, selftest
  `tools/selftest/partnerpull`). No swap: a repeating 0.5 sim-minute alarm, started at world load on the
  `UfTpCleanupWorldLoad` ride, looks at every Sim whose current interaction is `Bed_ReadToSleep` or a
  `SocialInteractionA` while the linked half is still queued, not running, on the partner. Past a 1 sim-minute grace
  (about 1 s at speed 1; quicker hand-offs are never touched) it calls `PrioritizeInteraction(half)` on the partner
  and clears `ShouldReenque` on the interrupted head, so the head is cancelled through the game's exit path, not
  queued again.
- Kept, as the game has it: a head the player queued; any player-queued entry between the head and the half (never
  jumped); a head that is not cancellable by the player, must run, is linked to the waiter, or runs while the partner
  is in a posture transition; a head that outranks the half; a refusal by the game (about to finish). Since
  2026-11-24 (after §21.4) these are kept too: a lot trip (any head on a `Lot`, `ITakeSimToWorkLocation`, or a type
  named GoToLot / Visit / Arrive / Travel / GoHome), and a partner in a conversation (any `SocialInteraction` head,
  e.g. Be Chatted To). Both are counted as "busy" (4587).
- Household rule (2026-11-28, maintainer ask on #712): a pull ends the partner's head, and a linked head ends its
  other half too, so the case is kept (4586, line "kept, household or selected Sim") when the partner or the Sim linked
  to the head is `IsPlayerSim` (household, selected or unknown scope). `partnerpullhh` (off) lifts it, the household
  variant on the same code path. The waiter is not acted on and is not checked. Before: one switch for every Sim,
  household included (user-approved). Off = compare mode (would). `partnerpulllog`: one
  line per pull or kept case. The waits are measured in both modes (count, sim-minutes, longest) for the A/B.

### 21.3 Limits [inferred]
- The alarm sees waits of 0.5 sim-min or more. A pull lands 1-1.5 sim-min after the wait began.
- `SocialInteractionA` subclasses (pillow fight, tag) are covered as well: they wait the same way.

### 21.4 Run in the game (2026-11-24, Deck, Sunset Valley new game, storm A/B s532 off / s533 on, 5 min each, seed 152) [verified]
- Off (compare mode): 20-22 waits past the grace, of which 11-12 would be pulled, 7-8 were kept because of a player's
  action or queue, and 2 were kept with a busy head. Waits measured: socials 39, 238.3 sim-min in total (max 45.0,
  the 15 + 30 sim-min timeouts); read to sleep 1, 286.6 sim-min.
- On: 11 socials pulled 1.1-1.3 sim-min after their wait began, 0 refused, 0 errors. Socials 45, 140.7 sim-min in
  total (mean 3.1 against 6.1 off; max 30.1); read to sleep 0 (in this arm the story's waits ended in the
  "Ask for Bedtime Story" social, pulled twice). 7 kept (6 for the player, 1 outranking head).
- What was ended: Do Homework, Browse Web, Read, Play Video Game, Preside Over Royal Court, Wash all dishes, Be
  Chatted To (the partner's other conversation), and Go to Lot twice (an NPC's trip, for a Chat and a Refuse
  Entrance). No player-queued action was ended. Errors, resets and stuck lines are the same as off (stuck 21 vs 26).
- Changed after this run: a partner's lot trip and a partner's running conversation are now kept as busy (§21.2).
  Of the 11 pulls above, 3 (Go to Lot twice, Be Chatted To) would now be kept. Not re-run.

## 23. An idle household Sim starts a new action at once (`queuewake`; 2026-11-24, `post/queuewake-1124`, built, ON since 2026-11-29, run §23.4, §48)

### 23.1 The sleep [verified, decompiled `Sim.DoInteraction`, `Sim.LoopIdle`; docs/684 E1]
With an empty queue, `Sim.DoInteraction` runs `LoopIdle()` and then, with no yield in between, one of three sleeps:
`Sleep(kSimLoopSleepTicksWhenAutonomyDisabled = 20)`, `Sleep(kSimLoopSleepTicksWhenInAutonomyQueue = 10)`, or 2
ticks after adding itself to the autonomy manager's queue. An entry added from another task (the player's click, or
autonomy's pick) waits for that sleep to end. `LoopIdle` itself can yield: its `PostureIdle` reaches
## 29. A line head that holds the turn and is not coming (`linestale`; 2026-11-24, `post/linestale-1128`, built, default off, no stale head seen)
- Rides lineswitch's swap of `SimQueue.WaitForExitReasonOnSim` (§25, `LswExitHook`, on by default since the import) and
  ShareLanes' `LdsQueueHook.WaitHook` (the turn record); no swap of its own. §27-§28 are on the combo branch.
- Works with: facilityplan (§36) and lineswitch (§25) act on the waiter first in the same hook (a waiter they move on
  never reaches this check); slidehang (§37) ends a jungle gym head's `HangOutOn` past EA's `HangOutTimeMax`, which
  linestale counts as fresh (its action runs), so the two never act on one head; fridgeline's retry (`FglRetry`) asks
  the line again before the turn is recorded. Player orders are not redirected: a dropped head's queued action asks
  for the line again when it runs.
- Lead (s543c, Twinbrook, Racket house): Marigold Racket waited 49.1 sim-min in the FridgeCheap line behind Lolly
  Racket (12.3 m away, running `Fridge_EatLeftovers`), Dennis Racket 30.4 sim-min behind Marigold.
- [verified, decompiled SimQueue] The head is `mQueue[0]`, the Sim whose `WaitForTurn` answered true. It has no timeout
  and leaves only through `RemoveFromQueue`: `GameObject.RemoveFromUseList` (`StandardExit`), `InteractionInstance.Cleanup`
  → `RemoveFromLine` (only the action's own Target's line, and only when the Sim is not in that object's use list), and
  explicit calls of some objects (`ServingContainer_CleanUp` for the fridge it used). The waiters time out after the
  object's `kTimeToWaitInLine` (Fridge 15 sim-min), counted from the end of their own first walk to the waiting spot;
  `CutAheadOfLowerPrioritySims` never inserts in front of the head.
- So a head can be stale three ways: its action ended without a removal (another object's line, RemoveFromLine's
  use-list guard), its action was put back in the queue behind another action, or it is still in the use list after its
  action and stands away from the object.
- `linestale` (`LineStale.cs`, `LineStaleCore.cs`, counters 4680-4686, `LineStaleCheck`, no new swap): `LdsQueueHook.WaitHook`
  records each granted turn (the action, the action running then, the object); each waiter's per-minute check
  (`LswExitHook`, LineSwitch.cs's swap of `SimQueue.WaitForExitReasonOnSim`) looks at the head. Fresh while either
  action runs (walking over from any distance, the player's rule) or while it is in the use list within 3 m. After
  `kLineStaleMinutes` (5) not fresh without a break the head leaves the line through EA's `RemoveFromQueue`; a queued
  action asks again when it runs. Scope: NPC heads with `linestale`, household / selected heads also with
  `linestalehh`; `linestalelog` writes one line per case and a "kept, head holds N sim-min and counts as coming" line
  for any head held 10 sim-min. Selftest `tools/selftest/linestale` (16 checks).
- Runs (Deck, new games, seed 152, 5 min storms, s541 all-on list + linestale(+hh)+log; r9a-r9d builds):

| run | world | stale heads (would / dropped) | long line waits (≥ 5 sim-min) and their head |
|---|---|---|---|
| s545a | Bridgeport | 0 / 0 (87 heads watched) | none |
| s545c | Twinbrook | 0 / 0 (92 heads) | Max 25.1 behind Bill (`Fridge_EatLeftovers`, 2.9 m) |
| s547c | Twinbrook | 0 / 0 (80 heads) | Silver 34.1 behind Max: "head holds 34.1 sim-min ... Fridge_EatLeftovers (walking), 5.6 m"; Dennis 24.8 behind Bill (bookshelf, 11.1 m) |
| s548a | Bridgeport | 0 / 0 | Indie Girl holds the FridgeModerate 10.4 sim-min walking from 12.6 m |

- Cause of the lead [verified for s547c, inferred for s543c]: the head is walking over, slowly. Max Racket is an elder
  in `HoldingCanePosture`; the house's fridge is reached over the stair foot (room 25, `routefail strand link` lines for
  the same stairs in s543c). The head's own action runs and routes the whole time, so it is not stale by the player's
  rule (a Sim walking over keeps its turn; EA's first-come order stays). The waiters pass EA's 15-minute timeout because
  that clock starts after their own walk to the waiting spot. Nothing to fix in the line; the slow part is the head's
  walk (cane, stairs), a routing lead, not a line bug.
- How often: storms s532-s543 (14 phase dirs, `linewait:` lines with ≥ 5 sim-min): 53 long waits, 0 whose head was
  doing something else at the start of the wait (the hits of a plain name match are `Bookshelf_GetBook` run inline by
  `Sim_ReadToSleep_GetBook`, `Sit` under `Eat`, and platter lines under the cook's `Fridge_Have`: all heads at work on
  the object). With linestale watching, 0 stale heads in 4 storms (s545a, s545c, s547c, s548a). Built, default off,
  NOT PROVEN (no case to prove it on).

`StateMachineClient.RequestState` (swap-stack audit).

### 23.2 What is built
- `queuewake` (`QueueWake.cs`, `QueueWakeCore.cs`, counters 4596-4601, `QueueWakeCheck`, selftest
  `tools/selftest/queuewake`). Swaps: `Sim.LoopIdle` and `InteractionInstance.OnAddedToQueue` (both stacked, with a
  stub). At the end of `LoopIdle` (after the posture idle) a household or selected Sim with an empty queue, nothing
  running and no transition, on its own task, gets a mark: now + the sleep it is about to take (10 or 20 ticks;
  2-tick sleeps are left alone).
- When the Sim's first entry is added from another task before that deadline, `Simulator.Wake(sim, false)` wakes it.
  Any add drops the mark. After the deadline the Sim is never woken, because the loop may by then sleep somewhere
  else (an animation). NPCs are never marked.
- Off = compare mode, with the ticks it would save. `queuewakelog` writes one line per wake.

### 23.3 Long "wake" means in the actdelay lines (s496-s529, 405 lines) [verified from the lines + decompiled]
- Toilet `UseToilet` (16 lines, mean 345 ms), `FutureSkill+Inspect` (7, 635), `PillowFight` (6, 386): the mean comes
  from 2-4 s outliers (2490, 2295, 4242, 2219 ms). All of them are a Sim that carries a child:
  `InteractionQueue.ProcessOneInteraction` calls `InsertInteractionsToHandleBabiesAndToddlers`, and
  `InsertBabyOrToddlerTransition` inserts a `PostureTransitionProxyInteraction` (put the child down, `MustRun`,
  synced with the child, "sync waits 3") at index 0, ahead of the head. actdelay's "wake" (head to first transition
  or Run) therefore holds the whole put-down. This is EA's childcare rule, not a loop sleep and not a bug. Without
  those lines, wakes on an empty queue are under 60 ms in 100 of 113 lines.
- `Sim+MotiveFail` (6, 585-657 ms, household, "queue" 770-1500 ms first): it queues behind a running
  `ReactionInteraction` and becomes head when that is removed. The ~600 ms that follow fit the removed interaction's
  own exit running on the Sim's task before the loop comes back [inferred, not traced]. That is not the idle sleep
  either.
- Neither is a confirmed bug, so no fix. queuewake only removes the 10/20-tick idle sleep.

### 23.4 Run in the game (2026-11-24, s532 off / s533 on) [verified]
- Off: 40-42 would, 10 ticks each (all in the autonomy-queue sleep), 62-85 adds after the deadline (left alone).
- On: 42 idle loops woken, 420 ticks in all (10 each, about 0.27 s at speed 1 per action), for BedSleep, socials,
  baths, homework, toilets and chores; 113 adds after the deadline, 0 errors. No odd starts were seen.
## 30. A social's stand-and-wait for a spot that cannot be reached without people either (`standwaitsocial`; 2026-11-24, `post/standwaitsocial-1124`, built, ON since 2026-11-29 with standwaitfix (standwaitsocialhh off), PROVEN by storm s549a)
- Numbered as on the combo branch (§21-§29 there: partnerpull, readwalk, queuewake, slotretry, lineswitch, reactoverlay,
  linestale, their PRs pending).
- Lead (s543a, Bridgeport, upper floor, lot 0xF5900033BA9E8C10, room 8): Indie Girl and later Kirby Wise
  (`SocialInteractionB`) stood at 501.9,34.1,1535.5 with their jig goal 0.4 m away; every replan failed in ~27 ms (no
  path, 0 plans), blocker = the starter (Matty Crewe, Katelyn Missoni) 0.1 m away; standwaitfix's people-free passes
  failed too (4 plans); standwait ended by timeout after 20.8 / 21.6 sim-min, then socialreach let them talk.
- Our switches ruled out first: s544a = Bridgeport, seed 152, every managed fix and every native route key off (the
  read-only keys too), log switches only. No social receiver froze (household zero-plan route fails 4 vs 34 in s543a),
  but no receiver was pulled either. The on-arm replays: s545a Kirby Wise froze again (21.6 sim-min, same spot, same
  goal); s546a, s548a: no freeze.
- Mechanism [verified from the logs]: every freeze follows a `partnerpull` pull of a receiver sitting at the computer
  at 502.5,34.1,1535.2 (`Make Inappropriate Forum Post`, `Work Indefinitely`); the starters were 2.6-20 m away at the
  pull (s546a pulled lines now name the partner's posture and the distance), so the starter arrives at its spot by the
  chair while the receiver stands up. The receiver lands 0.2-0.3 m from the starter and its jig spot (placed while it
  sat) is out of reach with or without people. EA's code: the same happens whenever the computer user ends its action
  inside the starter's 15-minute wait; partnerpull makes it frequent. A seat rule in partnerpull (keep a seated partner
  with the starter within 1.2 m) was tried and dropped: the starter is never that close at the pull.
- Fix `standwaitsocial` (`StandWaitSocial.cs`, `StandWaitSocialCore.cs`, counters 4687-4691, `StandWaitSocialCheck`, no
  swap): in standwaitfix's blocked cycle, after `kStandWaitSocialPasses` (2) failed people-free passes of a waiter whose
  running interaction is `SocialInteractionA` / `B`, the cycle handler answers "not elected to exit" and the route fails
  as at the timeout (standwaitlocked's exit). Waits that people alone block (the pass works) are not touched. Needs
  standwaitfix (the passes are its plans). `standwaitsocial` NPCs, `standwaitsocialhh` household and selected Sims.
  standwait lines get a ", social: N failed people-free passes, gave up cycle C" tail. Selftest
  `tools/selftest/standwaitsocial` (7 checks).
- How often: Bridgeport storms with partnerpull: s543a 2 frozen receivers, s545a 1, s546a 0, s548a 0 (Matty Crewe's
  receiver wait at 492.6,34.1,1537.8 ended by standwaitfix's yield after 7.7 sim-min), s549a 1; 0 in s541 / s542 /
  s543b / s543c; 0 long SocialInteractionB stand-waits in ~150 storms without partnerpull (SocialInteractionA waits of
  11-22 sim-min there are EA's starter waits, not this).
- Run s549a (Deck, Bridgeport new game, seed 152, 5 min, build r9d, s541 all-on list + standwaitsocial(+hh)): Kirby
  Wise (selected, `SocialInteractionB`, at 492.6,34.1,1537.8, the second computer of the lot, starter Indie Girl)
  "blocked 5 of 7 cycles, 11.4 sim-min ... social: 2 failed people-free passes, gave up cycle 5"; socialreach then let
  him talk from where he stood (0.1 m). Off (s543a, s545a): the same waits ran 20.8-21.6 sim-min to the timeout. Saved
  about 10 sim-min a case (the passes come every few cycles, so the second failed pass lands at cycle 5). Errors 0.
  Status: built, default off, PROVEN by storm (one case on, three off).

## 25. A Sim in a toilet, sink, shower or bath line takes a free twin object (`lineswitch`; 2026-11-24, `post/lineswitch-1124`, built, default off, run §25.4-§25.5)

### 25.1 The line [verified, decompiled `SimQueue.cs`, `Toilet.cs`, `Sink.cs`, `Shower.cs`, `Bathtub.cs`]
- `SimQueue.WaitForTurn(interaction, target, behavior, exitReasons, timeout)`: the Sim is inserted in the object's
  `mQueue` (`FindNewPlaceInLine`), walks to the head of the line or behind the Sim ahead, then loops `LoopIdle` +
  `WaitForExitReasonOnSim(sim, kCheckPeriodInMinutes = 1, ...)` until it is first, evicted, cancelled or past the timeout
  (then `ObjectInUse` + `TimedOut` and `PlayRouteFail`: balloon with the user's thumbnail).
- EA's only substitution: on the first pass of that loop, with `TryAnotherObjectIfLineExists` or
  `TryAnotherObjectIfNewLineExists` (toilets: `DefaultAllowSubstitution`, `!WasInUse`), `TryReplacementInteraction`
  asks autonomy for the best action of the tradeoff's most positive motive on the lot and pushes it as a continuation
  when its object has no line (`WasInUse = true`, `ExitReason.FailedToStart`, break). It never looks again, so an object
  that frees up later is not used. Sinks (`CutAheadOfLowerPrioritySims`), showers and baths (`DefaultEvict`) never ask.
- Storms s533-s536 (Sunset Valley, the Bunch house has ToiletCheap, ToiletModerate, ToiletExpensive): toilet waits of
  1.9-20.3 sim-min (5 waits), a 17.1 sim-min shower wait, sink waits of 4.0-13.1 sim-min (3).

### 25.2 What is built
- `lineswitch`, `lineswitchhh`, `lineswitchlog` (`LineSwitch.cs`, `LineSwitchCore.cs`, counters 4615-4619 (`kCounterSlots` 4620 on the combo branch, 4660 here),
  `kLineSwitchMinutes` 2, `LineSwitchCheck`, selftest `tools/selftest/lineswitch`, repro `lineswitch-force`).
  Swap: `SimQueue.WaitForExitReasonOnSim` (stub); `LdsQueueHook.WaitHook` (ShareLanes.cs) records the wait.
- From 2 sim-min in the line, each per-minute check looks for an object of the same kind (Toilet, Sink, a shower
  for shower actions, Bathtub) on the lot: not the one waited for, standing, `InUse` false, no user, no line, no Sim
  with it as the target of a running or queued action, the same interaction definition's `Test` passes, and a plan to
  1.5 m of it in its room works (2 plans per check at most). Order: the same room, the same level, the nearest.
- Then EA's own substitution: that definition on the twin pushed as a continuation, `WasInUse`, `FailedToStart`, the
  loop breaks into EA's tail; that tail's route-fail balloon is skipped for this Sim on this tick (`SrfPlayHook`).
- Scope: human Sims, actions they picked themselves (a player's order keeps its object); NPCs with `lineswitch`,
  household and selected Sims also with `lineswitchhh` (a visible change, so its own switch, docs/271 rule).
  Off = compare mode: `would`. Lines: `lineswitch: switched | would switch | kept, <why>: <who> <Sim>, <Interaction>
  <object> -> <twin> (same room | other room, m, waited sim-min)`.

### 25.3 Limits [inferred]
- Lot objects only; a public lot's toilets are covered, rabbit holes and portals are not lines of this kind.
- A player-ordered wait is kept (r5-rp2: Lisa Bunch waited 18.6 sim-min on her own order).

### 25.4 Storm (2026-11-24, Deck, Sunset Valley new game, s537 on, 5 min, seed 152; off arm s532) [verified]
- s537 had no toilet, sink, shower or bath wait (other lines: laptop 9.9, chair 11.2, bookshelf 14.9 and 6.7, workout
  bench 9.1 sim-min), so lineswitch: switched 0, would 0, kept 0, errors 0, swap found. The storms give 0-4 such waits
  each; the forced repro proves it.

### 25.5 Forced repro (repro `lineswitch-force`, Bunch house, runs r5-rp2, r5-rp3) [verified]
- Lisa Bunch uses ToiletCheap (order), Jack Bunch ToiletModerate (order), Judy Bunch picks ToiletCheap as her own
  action (agent `do_interaction` `autonomous: true`, new in this round) and waits in Lisa's line.
- r5-rp3 off: `would switch ... -> ToiletExpensive (other room, 4.1 m, waited 7.1 sim-min)`; Judy waited 9.3 sim-min
  for her turn. On: `switched: household Judy Bunch, UseToilet ToiletCheap -> ToiletExpensive (other room, 8.7 m,
  waited 4.9 sim-min)`; her line wait ended at 5.0 sim-min and she used the other toilet. r5-rp2 on: switched after
  2.0 sim-min, Judy used ToiletExpensive and washed her hands. Errors 0 in both runs, no route-fail balloon, a walk.
- PROVEN by forced repro (toilets). Sinks, showers and baths: same code path, not yet seen in a run.

### 25.6 Partnerpull busy rules and queuewake in s537 (combo branch, on, r5 build; off arm s532; those switches are their own PRs) [verified]
- partnerpull: waits past the grace 24, pulled 9 (read to sleep 1, socials 8), kept: player's action or queue 4, busy
  or outranking head 11 (s533: 1); errors 0. The new busy rules (§21.2) hold: every lot-trip partner (Visit Central
  Park, Visit the Clavell household, Go to Lot x2) and every partner in a conversation (Flatter, Chat, Listen to
  Request x3, Start Water Balloon Fight) was kept; no pull of such a partner.
- queuewake: woken 48 (s533: 42), loop ticks saved 480, left past the deadline 94, errors 0.
- s537 vs s532: route fails 14 (`routefail:` lines); nothing new or odd seen in the lines.

## 26. A busy Sim reacts at once instead of after its action (`reactoverlay`; 2026-11-24, `post/reactoverlay-1124`, built, default off, run §26.4-§26.5)

### 26.1 The late reaction [verified, decompiled `Sim.PlayReaction`, `OverlayComponent.RequestOverlay`, `ReactionInteraction`, `IdleManager.PlayReactionAnimation`]
- `Sim.PlayReaction(..., ReactionSpeed, ...)`: with `Immediate` in the speed, EA plays `OverlayComponent.PlayReaction(type,
  target, yield: false)` (an overlay over the running animation, with look-at and thought balloon) only while the Sim
  idles in a posture (`mIsAlreadyIdling`, not standing idle) or walks a long enough route. Otherwise `NowOrLater` and
  `AfterInteraction` create a `ReactionInteraction` and `InteractionQueue.AddNext` it behind the current action, with a
  `kReactionTimeout` of 60 sim-min. It plays when that action ends (`ReactionInteraction.Run` ->
  `IdleManager.PlayReactionAnimation`, the same overlay component, standing idle only), often long after its cause.
- The overlay asks for body parts (`RequestOverlay` level 6: all, else both arms and head, else head, else face); the
  current clip's SACS events hold parts (`InteractionPartLevelCallback`, `mInteractionPartsUsedFlags`,
  `mAwarenessPartsUsedFlags`). That is EA's own gate for a natural look.
- s537 (combo, off): ReactionInteraction actdelay n=99, mean 170 ms, max 3393 ms; 5 instances over 500 ms (household
  Jack Bunch 1009 and 1029 ms, Ethan Bunch 791 ms, Arlo Bunch 1173 ms; NPC Beau Andrews 3393 ms). r6-rp1 off arm
  (Sunset Valley, the queued ones watched by the compare mode): 8 queued reactions ran after mean 2328 ms, max 6823 ms;
  13 waited past 2 s.

### 26.2 What is built
- `reactoverlay`, `reactoverlayhh`, `reactoverlaylog` (`ReactOverlay.cs`, `ReactOverlayCore.cs`, counters 4670-4679,
  `kCounterSlots` 4680, `kReactOverlayStaleMs` 2000, `ReactOverlayCheck` (`run`, `result`, `force:Sim|Reaction`),
  selftest `tools/selftest/reactoverlay`, repro `reactoverlay-force`).
  Swap: `Sim.PlayReaction` (13 arguments, stub); a 0.1 sim-minute alarm from the world load.
- A `NowOrLater` / `AfterInteraction` reaction (not `ImmediateWithoutOverlay`, not `CriticalWithRoute`, not
  watch-until-exit, not a double balloon) of a human Sim busy with an action, standing or seated (`Sim.StandingPosture`,
  `SittingPosture`, the posture allows reaction overlays), not routing, not in a posture transition, carrying nothing,
  not at a toilet, sink, shower, bath, bed or pool, not in a conversation or a social, with both arms and the head free
  in the current clip and an overlay clip of EA's (`sReactionEnumToStringCache`, `TestReactionAnimation(..., overlay)`):
  EA's Now path runs (before callback, overlay, look-at, balloon, callback), nothing is queued.
- Any other case runs EA's `PlayReaction`; a reaction it queued is watched: at the first safe moment within the stale
  time it is played as the overlay and removed from the queue (`RemoveInteractionByRef`, its `Cleanup` hands the
  callback "played"); one that waited 2000 ms real time is dropped. The queue head (the next or running action) is never
  touched. A Sim with no action keeps EA's way (the queued reaction runs at once).
- Scope: human Sims; NPCs with `reactoverlay`, household and selected Sims also with `reactoverlayhh` (docs/271 rule).
  Off = compare mode: `would overlay`, `would drop`. Lines: `reactoverlay: overlaid now | overlaid from the queue after
  N ms | dropped stale after N ms (<why>) | queued reaction ran after N ms | would ...: <who> <Sim>, <Reaction> during
  <Interaction> (<Posture>)`.

### 26.3 Limits [inferred]
- No turn to face the target (EA's overlay path never turns either; the queued `ReactionInteraction` did).
- A dropped reaction is gone: the Sim does not react to an event it was busy for more than 2 s (EA played it late).
- Socials are kept out after s538 showed Wave overlays over a social's start (`SocialInteractionA/B`, Conversation not yet
  set).

### 26.4 Storm (2026-11-24, Deck, Sunset Valley new game, s538 on, 5 min, seed 152; off arm s537, same switches but reactoverlay) [verified]
- reactoverlay (r6 build): overlaid now 14, from the queue 10, dropped stale 8, queued by EA and watched 31 (of them ran
  11: mean 257 ms, max 1947 ms from the queue to the start), errors 0. EA's way at the call: routing 29, conversation 18,
  arms or head busy 6, posture 4, carrying 3, not a human 3, toilet/bath/bed/pool 1.
- ReactionInteraction actdelay: s537 n=99, mean 170 ms, max 3393 ms, 5 over 500 ms (4 household: 791-1173 ms); s538:
  not in the top 15 any more, 2 over 500 ms (NPC 514 ms, household Ethan Bunch 2522 ms: a reaction at the queue head,
  which the fix never removes).
- Overlays seen: Wave, Surprise, JoyousCrying during WatchTV (seated), Wave during PracticeChess, EatHeldFood, Fridge_Have,
  FoodTray_Prepare, CheckSelfOutInMirror, Mwah during GrabAServing; NPC BadNoise in WaitOutsideRabbitHole, Embarrassed
  during PerformerPerformForTips. Drops: household Waves and Surprise while reading (carrying the book, RelaxingPosture),
  routing, in a vehicle or a conversation.
- Looked wrong: 5 Wave overlays during `SocialInteractionA/B` (the social's start, before the Conversation is set):
  socials are now kept out (r6b build). No pop seen in the lines; the overlay gate is EA's part flags, a clip holding the
  arms keeps EA's way (6 such cases).

### 26.5 Forced repro (repro `reactoverlay-force`, runs r6-rp1 (r6b build), r6-rp2 (r6c)) [verified]
- Bea Jig watches TV (standing, `TV+WatchTV`), `ReactOverlayCheck force:Bea Jig|<Reaction>` calls EA's `PlayReaction`
  with NowOrLater.
- Off: `would overlay`, a ReactionInteraction queued behind Watch TV (`queues`), `would drop after 2036 ms`. The town's
  queued reactions in the off arm ran after mean 2328 ms, max 6823 ms (r6-rp1) and mean 7147 ms, max 43591 ms (r6-rp2).
- On (r6-rp2): Embarrassed and Startled `overlaid now`, nothing queued; the off arm's Startled `dropped stale after
  9152 ms`. Kit (in bed, RelaxingPosture) kept EA's way. Errors 0.
- r6-rp1 found one bug, fixed in r6c: a queued reaction that became safe after the stale time was still played (Startled
  `overlaid from the queue after 9151 ms`); the stale test now comes first.
- PROVEN by forced repro and storm (household and NPCs). Seated overlays seen in s538 only.

## 32. Stairs that never hold a route up, and stairs for one Sim alone (`stairflow`, `stairflowhh`, `stairtimelog`; 2026-11-25, `post/stairflow-1125`, built, default off, forced repro s561: no gain measured)

The goal: stairs, ladders and spiral stairs should not block, delay or strand a route unless the portal is locked, the
same as doors. Also, a single Sim should get onto and off the stairs without a visible stop or turn. `StairFlow.cs`,
rules in `StairFlowCore.cs`, counters 4692-4699 (`kCounterSlots` 4700), check `StairFlowCheck result | run | plan`,
selftest `tools/selftest/stairflow`, repro `stairflow-ladderfp`.

### 32.1 Audit: every way a stair portal can hold a route up [storm logs s532-s560, 46 logs, read-only; decompiled C#]

| Case | What the player sees | Switch (upstream state) | Logs s532-s560 | Gap |
|---|---|---|---|---|
| Lane held from the other end (stairs, ladder: two lanes; one-lane portals) | Sim walks to a spot 0.75-3 m from the stairs and stands there | `sharelanes` (on), `sharelaneshh` (off) | stairs 1 lane wait (s544a, NPC, 1.6 sim-min, an arm with the fixes off); ladder 0; spiral 0 | none for stairs, ladders or spiral stairs. Pool ladders (`PoolLadder`, kind "other"): 7 NPC waits that gave up, 14 sim-min (s550f, s558g, s560b), not covered. Elevators: 1,462 waits, 9,730 sim-min (not stairs) |
| Ladder line (one climber at a time, `Ladder.Line`) | second climber stands on the lane end | `laddershare` (on), `laddersharehh` (off) | no ladder wait line | none |
| Spiral stairs (one lane + `SimQueue` line) | Sim waits for the whole line | `spiralshare` (on), `spiralsharehh` (off) | 0 | none |
| Sims standing on a lane end close the portal (`DestinationPortalLocked` in the stand-and-wait) | Sim stands and replans every cycle | `sharelanes` pass, `ladderfootshoo` (on) / `ladderfootshoohh` (off), `standwaitfix(hh)` | 47 `standwait:` lines; the stair-top ones (Bunch lot, y 52.8, s534/s535/s558g/s560b) say `pass cycle 0 (4 plans)`: the people-free plans fail too, and the strand lines name a privacy situation (toilet, bath) | none: a privacy lock is a lock (`standwaitlocked(hh)` ends those waits early) |
| A lane end closed by a footprint, discourage area or object | `NoPathToDestination` with the lanes free | `strandprobe` (diagnostic, off) | 81 `routefail strand:` lines in 10 runs, all with every lane end free: a bookshelf goal that cannot be reached (Bunch, goal 1217.2,53.9,1188.3 from three levels), a room with no room-graph link (Bunch room 13), fire scenes (Fox, Racket), a privacy lock; none closes a stair | the ladder lead, §32.2: ruled out in the forced repro |
| Stand-and-wait at a stair top or foot | Sim stands 20 sim-min | `standwaitfix(hh)`, `simpass(hh)` (at once near a portal, §8.7) | see above | none |
| Replans with no destination | "Replan FailedBecauseNoDestinationSpecified" | none | 190, e.g. s543c Bill Racket at the top of the stairs to a stove: lanes free, rooms 28>25>4>1 connected; the goal went away | not a stair case |
| `PlanFromPoint` side plans | none (planning only) | none | 18,091 `PlanFromPoint ... DestinationPortalLocked`: all spot probes for NPC placement (`stand-in for a placed NPC`), fires | not a stair case |
| Lane switch: the Sim did not get its planned lane | the game replans the approach (`GetPathToLane`) and replans after the portal (`ContinueAndPopPathAndReplan`) | `sharelanes` makes the planned lane free more often | s561: 0 of 95 stair uses, 7 of 7 ladder uses (ladders always: the slot plan) | small: one async plan after the climb |
| Angle and entry rules | none visible: the approach ends on the lane line | `angleentry`, `angleentryhh` (off) | s561: 95 stair uses, end heading over 30 deg 0, first step over 5 deg 0, offset 0.00 m | none |
| Pets and children | toddlers, puppies and kittens never take stairs (EA: `OnPortalStart` refuses them, they are carried); pets and toddlers never take ladders (portal flags) | none | the pet strands are fire scenes (Fox lot, `ReactToFire`, `PetRunAwayFromFire`) with both stairs free | EA design, no gap |
| A stair walk that never ends | Sim frozen on the stairs | `stairwaitend` (off, docs/612 §2) | none | none |

### 32.2 The ladder lead (docs/670 §29.3 on the combo branch) [verified, forced repro s561, Isla Paradiso new game, Collins, RO set on, `JobYield=1`]

Three cycles: Omar climbs down Colonial Casa's ladder (927.3,61.0,1205.2 top) and stands at its foot, then climbs up
again and stands 2.8 m from the top; Rosemarie stands on level 2. At 0, 3, 6, 10, 15 and 25 s of each climb a
`StairFlowCheck plan` read `Route.IsPointRoutable` at both ends of both ladder lanes and both stair lanes for Rosemarie
(her own route, Sims included), and after each cycle Rosemarie walked to the ground for real.

- Lane ends: `A yes, B yes` on both ladder lanes in all 30 reads, with Omar on the lane end (`fp off routing`), during
  the climb and idle at the foot or on level 2.
- Real walks down after the climbs: 3 of 3 `route ok`, 10.50 / 10.53 / 10.56 s, `plans 3 failed 0`.
- The test plans themselves are void: their goal (936.4,55.0,1206.5) is not routable (`goal NO`), go_here lands 0.7 m
  away. The repro uses 936.2,55.0,1207.1 since.

**Ruled out** for a climber: the ladder's down portal stays open while and after a Sim climbs either way. The
strand of docs/670 §29.3 (combo branch) keeps an unknown cause; it was not seen in s532-s560 (no Collins strand line in 46 logs).

### 32.3 One Sim alone on stairs [verified, decompiled `Sims3.Gameplay.Routing`, `Stairs`; measured s561]

How the game does it: `PortalAnimateThroughAction.DoPortal` walks the approach with `RouteStartFlags.UseStopAnim` unless
the portal is an `IPortalIgnoreStartStopAnim` (horse jumps, houseboats); the walk after a portal gets `UseStartAnim`
while `UseStartAnimWhenExitingPortal` is true (false for horse jumps, the ocean, houseboats); the stair walk
(`Route.StartStairTraversal`) places the Sim at the lane start facing along the lane; `HandleStairsCompleted` wakes the
script task at once (no sleep latency); a replan after the portal only for a lane that was not the planned one.

`stairflow` drops the two flags on straight stairs when the heading is within `kStairFlowDeg` (30) of the lane.
`stairtimelog` writes one line per use. Repro part B: Rosemarie alone, up and down twice per arm, off/on/off/on.

| Item (one Sim, Colonial Casa stairs) | Measured off | Measured on |
|---|---|---|
| approach, start of the portal action to the first step | 0.45 / 1.17 / 0.64 / 2.85 s (0.9-2.5 m) | 0.45 / 1.17 / 0.64 / 2.85-2.88 s, the same |
| heading at the end of the approach, against the lane | 0 deg | 0 deg |
| angle and offset left at the first step (a snap or slide) | 0 deg, 0.00 m | 0 deg, 0.00 m |
| on the stairs (EA's animation) | 3.47 up, 3.60 down | the same |
| heading of the walk after the stairs | 2-11 deg | the same |
| replan after the stairs | none (`ContinueAndPopPath`) | none |
| whole go_here, 4 walks | 10.87, 9.86, 11.47 (+ 1 failed on a door, a goal behind it) / 11.33, 10.87, 9.87, 11.46 s | 11.40, 10.76, 10.03, 11.60 / 11.39, 11.27, 9.96, 11.57 s |

Ranked by visible time: the stair animation itself (3.5-3.6 s, EA's, not changed), the ladder's approach and climb (7.3
s for 1.9 m, the climb animation, plus a replan after every climb), then nothing: the approach already ends on the lane
line facing it, the first step needs no turn and no move, and the flags change no time at all (within 0.03 s per
approach, trip times within the spread). The other 95 stair uses of the session: end heading over 30 deg 0, first step
over 5 deg 0. Spiral stairs: 8 uses, all approached at over 30 deg (their walk is an interaction that turns the Sim).

**Verdict.** No gap for one Sim on straight stairs at this lot: nothing to make smoother without changing the
animation. `stairflow` is kept default off with no gain measured; whether the walk looks different without the stop
and start animation was not checked by eye. `stairtimelog` stays as the measure. Counters in s561: uses 187, without
the stop anim 25 (would 130), without the start anim 23 (would 123), kept 6, errors 0; no script error; `Bin pair restored`.

### 32.4 Checks

- `node tools/selftest/stairflow/run.ts` (13 checks), `build-fixes.ts`, `swap-stack-audit.ts` (two new swaps:
  `FollowRouteAction.PerformRoute` with a stub, it can yield; the getter, no yield), `fix-repro-check.ts`.
- Existing default-off stair switches: `sharelaneshh`, `laddersharehh`, `spiralsharehh`, `angleentry`, `angleentryhh`,
  `simpasshh`, `standwaitfixhh` ran on in every storm s540-s560 (5-30 min, 10 worlds): no `sharelanes: error` line,
  no stair lane wait left, no stair strand. Safe to turn on by those runs; `angleentry` changes nothing measurable at
  Colonial Casa (the approach is already on the lane line).

### 26.6 Age-up kept out (2026-11-24, s542 all-on storm on Isla Paradiso, build r8b) [verified in the lines; fix built, not run in the game]
- s542: `overlaid now: selected Omar Collins, Wave during AgeUpEx (StandingPosture)` twice during his birthday (the
  family's waves). `AgeUpEx` is NRaas Overwatch's `AgeUp`; EA's `AgeUp` swaps the rig and the model mid-way
  (`AnimationUtil.SetRig`, `SimBuilderTask.SwapModel`, decompiled `AgeUp.cs`), so a wave over the spin looked wrong.
- Fix: a Sim whose current action is an `AgeUp` keeps EA's way (new reason "age transition"). The guests' waves during
  `ParticipateInBirthdayCelebration` stay overlays.

## 36. The facility planner: who is in which bathroom until when (`facilityplan`, `facilityquick`, `facilitychain`, `showerpeeplan`, `showerdirty`; 2026-11-25, `post/facilityplan-1125`, built, facilityplan + facilityplanhh ON since 2026-11-29 (with nextplan, §48; the rest off), forced repros s590a-c, storms s590d/e)

User (2026-11-25): "not only checking when the bathroom will be free but when the sims really needs it, or having both
or sending to other bathroom, maybe be more holistic"; "if sims are needy they know what rooms are with sims until when
and go do something else or somewhere else". Kept from the earlier rules: first-come order in a line, no walking
reaction that interrupts the current action, no wait filler or idle animation, no walk-and-talk, EA's childcare carry
walk, and no cut of another Sim's private use except by `facilityquick` (user, same day: "make sims be quicker at
showering when someone is in a rush").

### 36.1 What EA does [verified, decompiled; Motives XML from GameplayData.package]
- Pick: `Autonomy` multiplies each candidate's score by `GameObject.GetInUseAutonomyMultiplier(actor)`: 0.2
  (`kAutonomyMultiplierForObjectSelectionWhenInUse`) while `InUse`, else a route-pending factor, else 1. No object of the
  plumbing namespace overrides it. Autonomy knows "busy now", never "busy until".
- Wait: `SimQueue.WaitForTurn` (docs/686 §25.1): one substitution on the first pass (toilets only), then 1 sim-min
  checks up to the timeout (15 sim-min and more). `privacyroom` (#741) found that `GenericPrivacySituation.
  SimIsInPrivacySituation` counts every OtherSim as in the situation, so autonomy picks objects in a locked room.
- Use lengths: `Toilet.UseToilet`: `Motives.LerpToFill(Bladder, kMaxLengthUseToilet = 30)`: the bladder fills in
  30 sim-min from any start (`AddMotiveDelta((max - value) / 30 * 60)`), the loop ends on EA's exit reasons, then flush,
  seat, `WashHands` pushed as a continuation. `Shower.TakeShower`: `GetShowerTime() = (max - Hygiene) / gain * 60`
  sim-min (public: the planner reads EA's own number), `DuringShower` adds `ExitReason.Finished` at full Hygiene, then
  `EndCommodityUpdates`, `WaitToLeaveShower`, post-shower effects, `StandardExit`. `TakeBath` the same loop shape
  (`DoLoop(ExitReason.Default, DuringBath)`). Sinks: fixed animations, no motive fill to time.
- No shorter-shower variant or duration parameter exists: the `TimedStage` is display only; the length is the motive.
- Privacy: `ToiletSituation`, `ShowerPrivacySituation`, the bath's and the sponge bath's lock the room. `WashHands` and
  `BrushTeeth` start no privacy situation: **a sink-only use does not lock the room** [verified, Sink.cs]; a sink in a
  room someone holds for the toilet or shower is locked by that use.
- Pass-through: `Portal_LockState 0x64F2C0` asks script for every portal the portal search tries (docs/105 §2), and
  `PrivacySituation.OnPortalPathPlan` locks any portal whose `RoomTo` is the private room for an autonomous (or
  below-UserDirected) Sim that may not ignore privacy. So a route **through** a private bathroom is locked too, not only
  one into it: an en-suite or Jack-and-Jill bedroom whose only door is the bathroom's is unreachable (and cannot be left)
  while somebody else uses the toilet or shower. Not changed: opening the lock for a passer makes the user react
  (`ReactToPrivacyIntrusion` -> `TurnToFaceAndAskToLeave`), which ends the private use: a cut the user ruled out. The
  planner counts a locked room's objects as busy until its user is done (36.3), and `facilityquick` ends the use early
  for an urgent Sim held at that door where StandWaitLocked runs (combo branch; not on this branch).
- Pee elsewhere: Island Paradise's `BuffWarmWetsuit.PeeInWetsuit` (`Motives.SetMax(Bladder)` in the sea) is EA's only
  "pee without a toilet" interaction; there is none for showers. Toilet training is the toddler's `PottyChair`; children
  and older use the toilet without a skill, so a child's shower-pee breaks nothing.

### 36.2 EA's motive numbers (base game Motives XML; nothing here is changed)
| Motive | Decay | Bands (buffs) | Urgent / end |
|---|---|---|---|
| Bladder, adult/teen/child (`VariableDecayByMoodlet`) | 13.33 pts/sim-h above -60, 14.5 in -61..-90, 9 in -91..-100 (elder, toddler: 16 above -60; baby 17.8) | HasToPee -61..-90, ReallyHasToPee -91..-100 | Intensity knee at -60 (0.25 -> 0.995): autonomy's "must"; `MotiveDistress` at -100: `Sim.BladderFailure` |
| Hygiene, human (`FixedDecay` 42 h for the bar): 4.76 pts/sim-h; pets 84 h | Grungy -61..-80, Smelly -81..-100, SqueakyClean 81..100 | no accident |
From -60 a bladder accident is 2.1 + 1.1 = 3.2 sim-hours away, so most lines (2-20 sim-min) are not urgent at all; a
Sim at -91 has 1.1 sim-h. The planner reads the live `Motive.Decay` for the current band (it includes EA's trait and
buff multipliers) and EA's band rates below it.

### 36.3 The planner (FacilityPlan.cs, FacilityPlanCore.cs)
State per facility object (toilet, shower, bath, sink; fridge for the pick only): the current use (user, interaction,
start, motive at start: `InteractionInstance.Begin/EndCommodityUpdates`), its busy-until (`GetShowerTime` for a shower,
else `(max - value) / gain-so-far`, else the learned mean length of the kind, prior toilet 30, shower 15, bath 30, sink
2, fridge 2 sim-min), the line ahead (one mean use each), Sims that have the object queued behind their current action
(a chained hand-off), and for a room another Sim holds with privacy, that user's rest. A romantic partner's running
shower counts as free when `showertogether` would let the Sim join. Per Sim: minutes to its urgent level (Bladder -60,
Hygiene -60, Hunger -60) and to a bladder accident, walk time = distance / 1.5 m per sim-min + 1.5 sim-min per floor.
ETA of an object = max(walk, busy + line).
- Pick (`GameObject.GetInUseAutonomyMultiplier`, cached per Sim, kind and tick): an object whose ETA is clearly worse
  than the best of its kind on the lot (3 sim-min and 25 %) scores x0.1; when every one is 8 sim-min or more away and
  the Sim is not urgent, x0.02: autonomy picks another real action now and the facility again once it is predicted free
  (the factor goes back to 1 by itself). An accident that comes before the best ETA anyway: EA's score.
- Wait (each sim-minute of a toilet, shower, bath or sink line, LineSwitch.cs's hook, before lineswitch's rule): move to
  the object with the clearly best ETA (busy or free, other room, other floor; for a toilet line also a free shower with
  `showerpeeplan` when Hygiene is below 70), through EA's own continuation + `FailedToStart` as lineswitch does; else, not
  urgent and 8 sim-min or more to wait: leave the line (something else first, logged "came back" when it returns); else
  wait. An accident before the turn with nothing better: EA's way (the accident stays). Per-Sim cooldown 20 sim-min
  after a move; a failed plan or test leaves that object out of the wait's later checks. Player's orders: kept, unless
  10 sim-min of wait and an identical free object (lineswitch's rule); never deferred.
- `facilityquick` (36.5) and `facilitychain` (36.4) run on the same records.
Scope: `facilityplan` NPCs, `facilityplanhh` household and selected Sims (a visible change: own switch, docs/271).
Off: the waits are compare mode (`would` lines and counters); the pick hook runs only with `facilityplan` or
`facilityplanlog` on (or `showertogether`, for the partner offer).

### 36.4 `facilitychain` / `facilitychainhh`
After a finished toilet use, a Sim whose Hygiene is below 0 or reaches -60 within 2 sim-hours takes a free shower (else
bath) of the same room and level next; after a shower or bath, a due Bladder the same room's free toilet (not when
`showerpee` filled it). EA's `PushAsContinuation` with EA's definitions (UseToilet's own, seen at the first toilet use;
`Shower.TakeShower`, `Bathtub.TakeBath`); EA's `WashHands` continuation, pushed after ours, runs first. Only when nothing
else is queued. The queued use counts in that object's busy-until for the others (36.3), so nobody is sent into the gap.
Which comes first is EA's own pick (the more urgent need wins its score); the chain adds the other one.

### 36.5 `facilityquick` / `facilityquickhh`
A waiter (line check, or StandWaitLocked's privacy-locked cycle) whose need is urgent within 30 sim-min asks the current
user of a shower, bath or toilet to end through EA's own `ExitReason.Finished` (the normal tail: rinse, step out, towel /
flush, seat, wash hands) once the user's motive is at 70 (85 % of the bar, top of EA's neutral band; Hygiene stays far
from Grungy) and the use is 5 sim-min old. Never without an urgent waiter, so a player's shower with nobody in a rush
stays whole. The toilet qualifies: its loop end is the same tail as a full use (the bladder ends at 70 instead of 100).
Scope is the user's (household users need `facilityquickhh`). Logged with the waiter, both motives and the time saved.

### 36.6 Shower-pee and shared showers (`showerpeeplan`, `showerdirty`; ShowerShare.cs)
- `showerpeeplan` / `showerpeeplanhh`: a shower that starts while the Sim has to pee, or will within 2 sim-hours, fills
  the bladder whatever the toilets (base `showerpee` needs no usable toilet). The planner may send a long toilet line's
  Sim to a free shower (36.3). User-approved behaviour change ("if they really need to piss").
- `showerdirty`: a shower that filled the bladder ends at Hygiene 76 (`kPeeHygieneCap`, 88 %), a shared shower at 80
  (`kShareHygieneCap`, 90 %) for both partners: `Motives.SetValue` as the Sim steps out (EA's commodity updates are over
  by then). One switch for both; base `showerpee` and `showertogether` keep their old result with it off.
- Tidy-ups found while there: a shower-pee entry that failed to begin stayed in `sShp` until the next bladder failure and
  blocked every later shower of that Sim (the cool-down had no time check); `ShpToiletOnLot` walked every object of the
  lot per call (now the typed toilet, all-in-one and shower lists).
- Why `showertogether` rarely fires [verified]: it decides only when the second Sim's own Take Shower asks the line
  while the partner showers, and autonomy almost never picks a shower that is in use (score x0.2). The planner's pick
  hook now scores a partner's running shower as free for a Sim showertogether would let in (romantic, both young adult
  or older, not disliked, nobody else in the line): the existing rules, more chances.

### 36.7 Overlap with #738 (`fridgeline`) and #741 (`privacyroom`, `bathroomwait`)
`bathroomwait` sends a waiting household Sim (Bladder at or below -20, all toilets busy) to the nearest toilet that
frees; with `facilityplan` on it uses the planner: waiting starts at -20 or when the urgent level is within 2 sim-hours,
Sims are served most urgent first, the target is the toilet (or with `showerpeeplan` the shower) with the best ETA
including the walk and other floors, and a toilet that some Sim already has queued (not only one bathroomwait sent) is
not free. `fridgeline` stays as it is; the pick hook covers the fridge (a 3-Sim line makes a needy Sim eat or cook
elsewhere first). Details and bugs per branch: §36.9.

### 36.8 Counters, checks, tests
Counters 4740-4779 (registry), `FacilityPlanCheck run|result|reset|household`, selftests `facilityplan` (45) and
`showershare` (+12), repros `facilityplan-rush`, `facilityplan-defer`, `facilityplan-urgent` (Sunset Valley, Bunch house:
three toilets in two rooms, BathtubShowerModern). Swaps: `GameObject.GetInUseAutonomyMultiplier`,
`InteractionInstance.BeginCommodityUpdates`, `InteractionInstance.EndCommodityUpdates` (stubs, swap-stack-audit).
Limits [inferred]: walk speed is a constant, not a route plan (a plan is made before a move only); the fridge has no use
record (busy = users and line); a route through a private room is not costed.

### 36.9 Per branch (#738, #741) [verified by reading and building; not run yet]
- `post/bathroomwait-1125` (#741), fixed on that branch: a toilet with Sims in its line counted as free (the push only
  joined that line); each world load started one more `while (true)` loop beside the old one (loops now end when a
  newer load starts); the switch was read only at world load (now every pass, off clears the waits); errors were
  swallowed (the first three are logged); `privacyroom` / `bathroomwait` were missing from the agent's switch names, so
  `fix-repro-check` failed on the branch. Kept as found: the -20 start, nearest-free choice and household order with the
  planner off.
- `post/fridgeline-1125` (#738): no behaviour change; the three switches were missing from the agent's names
  (`fix-repro-check` failed). The planner's pick hook covers the fridge's busy-until; `fridgelinefill` stays the
  "something useful first" case of a full fridge line.
- `post/facilityplan-1125`: both branches merged plus the planner; with `facilityplan` + `facilityplanhh` on, bathroomwait
  takes the planner's start, order and target (36.7, FacilityPlanBathroomWait.cs). Every PR switch keeps its meaning.

### 36.10 Who stands on a fridge's or sink's slot, and for how long (FacilitySlot.cs probe; s591, s592d) [verified by logs + decompiled]
Probe: `FacilityPlanCheck("slots start|slots|slots reset")` (starts by itself with `facilityplanlog`): every 3 ticks per fridge
and sink of the home lot, the use length, the stand on the routing slot after the use (what the Sim does), and stalls
(a Sim that does not use the object on its slot while another wants it).
- After `Fridge_Have` the user stands on the slot **1.0-1.2 sim-min** (forced repro s591, 11 uses) and **1.6-2.4 sim-min**
  under storm load (s592d, Sunset Valley 20 min: 33 fridge stands, 90 sim-min), "doing nothing, holding" and then
  `FoodTray_Prepare` routing to a counter. No ReactionInteraction, no extra autonomy think and no seat wait: the gap is
  EA's own start of the pushed continuation (queue hand-off, carry posture, `Food.RouteToFreeSurface` with
  `GetClosestObject` + `GetNearestEmptySurfaceSlot` + the route plan), the general queued-to-moving delay of docs/684
  (`actdelay` lines 650-1060 ms) that `queuewake` (§23) shortens for idle Sims. Not a fridge bug; nothing built for it.
- It costs little: stalls s591 off 9 / 8.6 sim-min (max 1.1), clipwait on 8 / 7.8; s592d 6 stalls, 8 sim-min (max 2.4).
  The stand is shorter than the user's clip grace (`kClipGraceMinutes` 2.5), so `clipwait` / `clipwaithh` (which already walk
  into an object's slot through a non-user, `kClipWaitObjectDest` true) never act there, and an earlier clip would break
  the 2-3 s rule. Kept as EA's; `fridgeff` (36.11) removes the wait for unseen Sims instead.
- Sinks: after `WashHands` at a pedestal sink the user stands 5-7.5 sim-min "doing nothing" on the slot before EA's
  `RouteAway` (s592d, 7 stands, 37 sim-min); nobody waited there in the run. WashDishes uses are 8.5-16 sim-min.
- The 10-34 sim-min fridge line heads of the s532-s562 audit (linestale "kept ... counts as coming") were not reproduced:
  forced uses 1-3.4 sim-min, storm `Fridge_Have` 5-6 sim-min (`Fridge_CleanOutBadFood` 10.4). In the one traced case
  (s532-s562 Best household) the head ran other actions (a social, a toilet) during the hold and its `Fridge_Have`
  instance was running when linestale looked, so linestale counted it as coming. EA releases a head's line record at
  `StandardExit` (`RemoveFromUseList`) or at `Cleanup` (`RemoveFromLine`), also for an interrupted action
  (`DeQueue` cleans it up unless `SuspensionRequested`, which only hobby objects set): no EA path that keeps the record
  while another action runs was found [inferred]. Not fixed; the 19 sim-min mean wait of that audit is the line itself
  (EatLeftovers behind EatLeftovers, 5-6 sim-min uses under load plus the walk), which `fridgeff` takes for unseen Sims.
- Also seen in EA's `SimQueue.FindNewPlaceInLine`: the `OrderByProximity` branch compares a distance with a squared
  distance (no fridge, toilet or sink line uses that flag; not fixed).

### 36.11 `fridgeff` / `fridgeffunseen` / `fridgefflog` (FridgeFf.cs; counters 4770-4776)
A Sim whose `Fridge_Have` or `Fridge_EatLeftovers` starts while the fridge is busy (another Sim uses it or heads its line)
and that nobody sees takes its food at once: EA's own steps of the two Run bodies (ingredients used, the item created and
initialised for the recipe, the cooking process to its next step, the item in hand through
`CarrySystem.EnterWhileHolding`, the follow-up pushed as EA pushes it, the cooking skill element, the "Has Made Food" topic,
the leftovers grab's commodity updates), without the walk to the slot, the line and the animations. The Sim stays where it
stands, so it never steps onto a slot in use. Camera: decided once at the start (seen = EA's line); the grab takes no
time, so a camera that arrives later finds the end state. NPCs: `fridgeff`, `TownieUnseen` + the fridge off screen and its
slot away from viewers. Household: `fridgeffunseen` (the player's opt-in, CLAUDE.md household rule lifted for this case
only), not the selected Sim, the Sim and the fridge off screen and both away from the **camera** (target and eye).
Elevskip's household test uses `FarFromViewers`, which counts every active-household Sim as a viewer within 80 m, so for a
household Sim at home it is never true (the Sim is a viewer of itself); FridgeFf uses the camera half only.
Swaps `Fridge_Have.Run`, `Fridge_EatLeftovers.Run` (internal type, by name). Check `FacilityPlanCheck("fridgeff")`;
repro `fridge-line-full` third arm (camera far away).
Results, forced repro `fridge-line-full` s594 (Sunset Valley, Bunch house, 3 Sims click Have at once, 2 rounds per arm,
40 sim-min each) [verified, one run]:

| arm | fridge use sim-min (uses) | post-use stands (sim-min) | stalls on the slot (sim-min, max) | fast grabs | errors |
|---|---|---|---|---|---|
| off | 18.3 (5) | 5 (5.4) | 8 (7.9, 1.1) | - | 0 |
| clipwait + clipwaithh | 20.5 (6) | 6 (6.6) | 8 (7.6, 1.1) | - | 0 |
| fridgeff + fridgeffunseen, camera on a far lot | 10.2 (6) | 2 (0.9) | 0 (0.0) | 4 (Jack, Judy x2), the selected Sim on EA's line | 0 |

The fast-grab Sims went on with EA's `FoodTray_Prepare` -> `CuttingBoard_Prepare` -> clean-up as after a normal grab
(queue snapshots). Side effect: the three Sims now reach the counters together; Judy's `FoodTray_Prepare` replanned 7
times for a counter spot ("FailedBecauseNoDestinationSpecified") in the ff arm. s593 (camera pose off the world) gave 0
fast grabs: the target stayed on the house, so every start was "seen" (the camera rule works as meant).

### 36.12 Planner runs and proof status (s590, s592; one run each)
- s590 (Twinbrook storm 10 min, Sunset Valley repros at 07:00/10:00): no `facilityplan: error`, no script error, Bin pair
  restored every load. Found: the pick's "all late" counted the walk as lateness and lowered free toilets 10 sim-min away
  (x0.02); fixed (36.3: the wait after the walk decides). The 07:00/10:00 repros lost the Sims to work and school.
- s592 (repros at 16:00/17:00/20:00, Sunset Valley storm 20 min, planner all on): errors 0. Rush: off total line wait 0,
  on 4.1 sim-min (one wait), accidents 0 / 0, final Bladder and Hygiene alike; defer and urgent: no planner move was
  needed (one 3.1 sim-min wait). Storm: 372 pick factors, 4 chains, no switch, no defer, 4 bathroom line waits, 61 sim-min.
- Proof status: runs clean, decisions logged; no measured wait gain yet. The Bunch house (three toilets, two
  bath/shower rooms) rarely makes a line; a house with one shared bathroom per floor is the next repro.

## 37. Skip when nobody sees it: rabbit hole slots, bookshelves, twin computers and gym machines, platters; the slide hang-out (`rhskipunseen`, `bookskipunseen`, `lineswitchpc`, `gymtwin`, `servingsharehhunseen`, `slidehang`; 2026-11-25, `post/unseenskip-1125`, built; since the 2026-11-27 import `rhskipunseen`, `bookskipunseen`, `gymtwin` are ON (NPC only; each acted in game s570 with 0 errors), the household opt-ins, `lineswitchpc` (no switch seen) and `slidehang` (fix not proven) stay off; rabbit hole doors PROVEN s570 with rhshare)

`UnseenSkip.cs`, rules in `UnseenSkipCore.cs`, counters 4780-4803 (`kCounterSlots` 4820), check `UnseenSkipCheck result | run`,
selftest `tools/selftest/unseenskip`. The log audit of s532-s562 (`linewait:` lines) ranked the waits: rabbit hole enter slots
780 NPC waits / 3,489 sim-min (College of Business 1,101) and 78 / 303 household; computers and laptops 177 / 806 household
(mostly cancelled long uses), 36 / 139 NPC; bookshelves ~225 household; workout bench and treadmill 20 / 452 NPC; serving
platters and bowls 41 / 220 household.

Camera rule for every part: the view is decided once, at the start of the wait (the Sim and its object off screen, the Sim
away from the camera and from viewers). Seen then: EA's wait, unchanged. No walk is skipped or teleported; the second Sim
never stands on a slot in use; nothing touches motives, skills or saves.

Household rule (CLAUDE.md: household Sims never count as unseen). Each `...hhunseen` switch (`rhskiphhunseen`,
`bookskiphhunseen`, `servingsharehhunseen`) is an explicit player opt-in, default off, that lifts that rule for its own case
only: a household Sim that is not the selected Sim, off screen, with its object off screen and no other household Sim near.
The selected Sim never counts as unseen.

| Switch | Scope | What it does |
| --- | --- | --- |
| `rhskipunseen` / `rhskiphhunseen` | NPC / household opt-in | A Sim whose rabbit hole enter slot is held (any holder; rhshare only walks when the holder is in scope), unseen when it asks, walks to the slot now and goes in: rhshare's walk (§14), no reservation taken. A door portal: the two may clip at the door. |
| `lineswitchpc` | NPC; household with `lineswitchhh` | lineswitch's free-twin rule (§25) for `Computer` (laptops too) and `Bookshelf`: a free, unclaimed, reachable object of the same kind on the lot, same room first. A running use is never shortened. |
| `gymtwin` | NPC only | The same for `WorkoutBench` and `Treadmill`: an NPC that was unseen when its wait began takes the twin at the first check, others after `kLineSwitchMinutes`. A workout is never ended. |
| `bookskipunseen` / `bookskiphhunseen` | NPC / household opt-in | `Bookshelf_ReadSomething.Run` for a Sim that would wait (line or other users): a walk to a free spot 0.6-1.3 m from the shelf's `Route` slot, facing it, then EA's own pick-up (`ChooseBook`, `Read_GetBook`: StandardEntry, take animation, carry, `ReadBook` pushed). No spot: EA's run. |
| `servingsharehhunseen` | household opt-in, with `servingshare` | servingshare (§14) counts an unseen household Sim at an off-screen platter (and unseen household Sims in its line) as in scope. |
| `slidehang` / `slidehanghh` | NPC heads / household heads on an autonomous hang-out | EA bug, below. |

### 37.1 The slide hang-out [verified, decompiled `JungleGym`, `JungleGymSlide`, `SimQueue`, `InteractionInstance`]

`JungleGymSlide.RouteToJungleGymLadder` waits in `mLineToGoUpTheLadder` (`SimQueueBehindSlot`, 4 long, `TimeToWaitInQueue` 20
sim-min). The head keeps its place for the whole interaction: `SimQueue` removes a Sim only in `RemoveFromQueue`, and the
interaction's own call is `InteractionInstance.Cleanup` -> `RemoveFromLine`. `PlayOn` ends its hang-around loop after
`RandomUtil.GetFloat(HangOutTimeMin 10, HangOutTimeMax 20)` sim-min (`PlayOnLoopDelegate` adds `ExitReason.Finished`).
`HangOutOn` runs the same `DoLoop(ExitReason.Default, ...)` with a delegate that only calls `TryGroupTalk`: it never reads
the `HangOut*` tuning that names it, so a child on HangOutOn holds the ladder until something else ends it. Storm logs: Lisa
Bunch (HangOutOn) held the Bunch slide 70-92 sim-min four times while Arlo and Darlene (PlayOn) timed out behind her.
Fix (`slidehang`): the line hook records who took a jungle gym line's turn and when; a waiter's per-minute check (LineSwitch.cs `LswExitHook`) sees a head on
`HangOutOn` that took the turn `HangOutTimeMax` sim-min ago and adds `ExitReason.Finished`, PlayOn's own exit: the head slides
down and leaves through EA's code. Only with a Sim waiting behind it; the selected Sim and player orders keep theirs.

### 37.2 Logging

`linewaitlog` and `lanewaitlog` lines get `view <start>><end>` (seen / unseen, for the Sim and its object). Counters
4800-4803 split line and rhdoor waits by the view at their start (with the log off too, and not capped like the log).

### 37.3 Storm s570 (2026-11-25, Deck, new games from the world file, 30 min, seed 156, s562 setup, pkg r9f-unseen-1125) [verified in logs]

a/d = off (logs only), b/e = NPC (`rhshare servingshare rhskipunseen lineswitchpc gymtwin bookskipunseen slidehang`),
c/f = b + `rhskiphhunseen bookskiphhunseen servingsharehhunseen slidehanghh`. The s562 base list already has `lineswitch`,
`lineswitchhh` and `petfireplan` on in every arm. Totals from the last `unscount:` line (uncapped counters). Bin pair
restored after all six.

| | SU a off | SU b NPC | SU c +hh | SV d off | SV e NPC | SV f +hh |
| --- | --- | --- | --- | --- | --- | --- |
| rhdoor waits / sim-min | 200 / 768.4 | 176 / 0.0 | 261 / 0.0 | 49 / 196.6 | 29 / 0.0 | 39 / 0.0 |
| rhshare walked / rhskipunseen walked | would 200 / would 21 | 176 / 0 | 261 / 0 | would 49 / would 42 | 28 / 1 | 39 / 0 |
| rhdoor waits begun unseen (NPC, logged) | 55 of 150 (228 of 521 sim-min) | | | 48 of 49 | | |
| lineswitchpc switched | would 1 | 0 | 0 | 0 | 0 | 0 |
| gymtwin switched | 0 | 0 | 0 | would 1 | 0 | 2 |
| bookskip acts | seen kept 1 | 0 | 0 | 0 | 0 | 1 (NPC) |
| servingshare lines skipped | would 2 | 2 | 1 | 0 | 1 | 0 |
| slidehang | - | - | - | - | kept 1 (selected head) | - |
| unseenskip / objshare / lineswitch errors | 0 | 0 | 0 | 0 | 0 | 0 |

- Rabbit hole doors: **PROVEN**, every held-slot wait gone (768 and 197 sim-min to 0). rhshare does nearly all of it:
  in these storms every holder was an NPC in scope, so `rhskipunseen` (which adds holders out of scope) acted once.
- `lineswitchpc`: no gain measured (one would in 6 runs; the computer waits left are household Sims in view, no free twin).
- `gymtwin`: acts (2 switches in f, 1 would in d); gym waits are few (10-28 sim-min a run), gain not measurable here.
- `bookskipunseen`: acts (1 in f, EA's pick-up beside the slot, no error); too rare to measure.
- `servingsharehhunseen`: 0 runs (no unseen household Sim at a busy platter); `servingshare` skipped 1-2 lines per run.
- `slidehang`: the Bunch slide case came back in e (Lisa Bunch, HangOutOn, 138 sim-min, Darlene waiting); Lisa was the
  selected Sim, so the rule kept it, as designed. Not proven. Note: the game's tuning has `HangOutTimeMax` = 2 for the
  slide (the C# default 20 is overridden), so PlayOn ends its hang-around after 1-2 sim-min and slidehang ends a
  HangOutOn after 2 sim-min with someone waiting.
- Other line waits (fridge, dishwasher, toilets) differ run to run by up to 2x with the same seed; no switch here acts on
  them. The `C0000005` lines in a, d (off) and the on arms are the known autshadow worker fault, also in s562.

## 33. Elevator waits: the car is elsewhere (`elevskip`, `elevskiphh`, `elevtriplog`; 2026-11-25, `post/elevator-1125`, built, default ON for `elevskip` (NPC only; `elevskiphh`, `elevskiphhunseen` off), PROVEN s562)

`ElevSkip.cs`, rules in `ElevSkipCore.cs`, counters 4700-4710 (`kCounterSlots` 4721), check `ElevSkipCheck result | run`,
selftest `tools/selftest/elevskip`, repro `elevskip-check`. The line step is in `CrowdPort.cs` `CpLineHook`, before
crowdport's own.

### 33.1 Why Sims wait at elevators [verified, decompiled `ElevatorDoors`, `ElevatorInterior`, `PortalComponent.AcquireLaneRouteAction`; storm logs]

Storm logs s532-s560 (48 logs, `lanewait` / `linewait` lines) give these totals, ranked:

| Cause | Waits | Sim-min | Kind |
| --- | --- | --- | --- |
| Car in use on another floor: the doors give no lane (`GetStartSlotsForApproachingSim` answers no slots while `InUseIgnoringWooHoo`), the Sim loops in `WaitInLine` (a quarter sim-minute per ask, 30 sim-min `kElevatorGiveupTime`); lane waits with no holder | 667 NPC (341 gave up, mean 13.4) | 6,647 | capacity: one car per column |
| The same behind a Sim that holds the doors lane (boarding at closed doors sleeps 7 sim-min `kLongEffectsTime` holding it) | 885 NPC | 3,747 | capacity + the parked-car flaw (§34) |
| Line waits (`SimQueue`, crowdport's short timeout) | 783 NPC | 901 | queue around the above |
| Household and selected | 117 | 712 | same causes |

One trip keeps the whole column busy: a boarder joins the use list of every other floor's car object
(`AddElevatorColumnToUseList`), then 7 sim-min of arrive effects when the doors are closed, a 5 sim-min hold for more
riders (`kMinutesToHoldElevator`, renewed by each rider), 7 of leave effects and 7 more on the far floor.
`elevtriplog` in s562a (Bridgeport, off): **400 logged launches (the log cap, §34), 1.08 riders per launch** (368 with one rider, 30 with two,
2 with three), 6.1 sim-min in the car before launch. So the car's 6 slots are almost never used: the riders of one
column rarely board on the same floor within the hold. Not found: a re-queue loop that loses time (`WaitInLine`'s
remove and re-add each quarter minute is EA design and cheap), a long way round (the car hops one floor per portal, ticks
each). EA's own skip (`TryTeleportSkip`) helps only when the car on the Sim's floor is free with open doors.

Real limits: one car, many Sims. Poor logic: the parked-car call (§34), and a hold that waits for riders who are
on other floors and cannot join.

### 33.2 Fix

A Sim the doors refused, whose route rides this column, is set at the outer slot of the doors its ride ends at (EA's
exit spot: `FindGoodLocation` routable, empty tiles first, that room) and the game replans from there: the line answers
"timed out", EA's `WaitInLine` calls `TryTeleportSkip`, our hook places the Sim and answers true, so EA's own
after-skip path runs (`ContinueAndPopPathAndReplan`). The car, its use lists, riders and doors are untouched. An
elevator is a portal: a player's rule allows clipping at portals, no teleport on ordinary walks.

- `elevskip`: unseen NPCs (the Sim and the far doors off screen and away from viewers), at once, no fade.
- `elevskiphh`: household and selected Sims and NPCs in view too, after `kElevSkipHhWait` (1) sim-minutes, with EA's fade.
- `elevskiphhunseen` (default off, acts only with `elevskip` + `elevskiphh`; counter 4721, logged "household, unseen";
  built 2026-11-25, NOT RUN): a household Sim that is not the selected Sim goes at once with no fade, like an unseen
  NPC, when the Sim itself is off screen and away from viewers and the far doors are off screen and away from viewers.
  The project rule is that household Sims never count as unseen; this switch is an explicit player opt-in that lifts
  that rule for elevator skips only (asked for as a performance option). The selected Sim never counts as unseen, and
  a household Sim on screen keeps `elevskiphh`'s wait and fade.
- A Sim set through in the last `kElevSkipRepeatMin` (5) sim-minutes keeps the game's wait; horses, pets, carriers,
  toddlers, WooHoo and the elevator's own interactions keep EA's code.
- `elevtriplog`: one line per car launch (riders, wait in the car) and per Sim set through.

### 33.3 Proof (storm s562, Bridgeport seed 156, s560 setup, 30 min, new game from the world file)

s562a all off, s562b NPC switches on (`elevskip`, `elevparked`, `poolshare`, `elevtriplog`), s562c NPC and household
switches on. Waits in sim-minutes (count / summed wait).

| | s562a off | s562b NPC on | s562c NPC + hh on |
|---|---|---|---|
| elevator waits | 284 / 1338.3 | 205 / 374.8 | 196 / 328.6 |
| NPC lane waits | 193 / 1204.4 | 191 / 307.0 | 188 / 297.6 |
| NPC line waits | 84 / 94.4 | 5 / 5.7 | 0 |
| household lane waits | 6 / 37.4 | 6 / 47.2 | 7 / 28.9 |
| household max wait | 11.5 | 16.5 | 9.3 |
| `elevskip` set through | 0 | 58 (unseen) | 62 (52 unseen, 10 with fade) |
| `elevparked` boardings (log lines, capped, see §34) | 0 | 400 | 400 |
| riders per launch (`elevtriplog`, first logged launches) | 1.08 | 1.05 | 1.03 |
| fix errors | 0 | 0 | 0 |

Elevator wait time down 72% (b) and 75% (c), NPC line waits gone with `elevskip`; household waits stay small (6-7 waits; max 9.3-16.5
sim-min). Riders per launch stay near 1: the fixes cut the wait,
not the column's one-car limit. PROVEN for `elevskip` / `elevskiphh` / `elevparked` (one storm per state, errors 0).

## 34. A car parked on the Sim's floor is called for 7 sim-minutes (`elevparked`, `elevparkedhh`; 2026-11-25, `post/elevator-1125`, built, default ON for `elevparked` (NPC only; `elevparkedhh` off), proven with elevskip s562)

`ElevParked.cs`, rules in `ElevParkedCore.cs`, counters 4711-4715, check `ElevParkedCheck`, selftest
`tools/selftest/elevparked`, repro `elevparked-check`.

[verified, decompiled `ElevatorDoorsPortalComponent.OnApproachingPortalObject`] A boarder at closed doors sleeps
`kLongEffectsTime` (7 sim-min) with the arrive effects, so the car may come from another floor. EA keeps no car
position, and the doors close when the last rider steps out (`IsElevatorEmpty && !IsElevatorRequested`) and 30
sim-min after an empty call. So the next Sim boarding where the car stands waits 7 minutes for it, and every other floor
of the column waits too (crowdport's "doors closed, car free" lines).

Fix: the column (its lowest car) remembers the doors of the car's last stop (a ride ended there, or a boarding there
was its last call). A boarder there at closed doors with the car empty gets EA's own `OpenElevatorDoors` first (door
animation and muzak), so EA's open-doors branch runs: no arrive sleep, the hold as always. A car on another floor, or
any car after a load until its next stop, keeps EA's 7 minutes. `elevparkedhh`: household and selected Sims too.

Proof: see §33.3 (s562b/c).

The 400 in s562b and s562c is not a count of boardings. Counter 4711 (`opened at once`) counts one per boarder whose
doors `elevparked` opened, and `EpkCounters` / `ElevParkedCheck result` report it uncapped; the table row was counted
from `elevparked:` lines in `ts3native.log`, and the native log keeps at most 400 lines per prefix
(`[UserDiag] LinesPerPrefix`, `userdiag.cpp`), then logs `elevparked lines capped at 400`. So s562b and s562c had at
least 400 parked boardings; the counter, not the log, holds the number. The same cap explains s562a's "400 launches"
(§33.1): car launches log under the `elevskip:` prefix, so the riders-per-launch figures come from the first logged
launches only (in b and c the set-through lines share that prefix). The counter code is right; no fix needed. Next
storm: read counters 4708-4711 from `ElevSkipCheck` / `ElevParkedCheck` rather than counting log lines.

## 35. Pool ladders shared in both directions (`poolshare`, `poolsharehh`; 2026-11-25, `post/elevator-1125`, built, default off)

`PoolShare.cs` plus the pool ladder kind in `ShareLanes.cs` / `ShareLanesCore.cs` (sharelanes' search), counters
4716-4720, check `PoolShareCheck result | run | lot`, selftest `tools/selftest/poolshare`, repro `poolshare-check`.

[verified, decompiled `PoolPortalComponent`, `PoolLadder`, `PortalComponent.GetFreeRoutingLane`] A pool ladder has one
lane (outside and inside slot). EA's table shares it with a Sim entering at the same end and refuses one coming the
other way, which waits at a spot. The climb is one state machine per Sim (`PoolLadder.GetStateMachine` acquires it on
the Sim, the ladder is only an actor; EA already runs two at once from the same end), and each climb turns on the
footprint of its own lane end. Storm logs: 7 NPC waits that gave up, 14 sim-min (s550f, s558g, s560b: NPCs routing home
across a pool, a follower behind its leader).

Fix: a pool ladder lane refused only because it is held from the other end is searched again with the game's own steps
(nearest start slot, the pool's extra checks and obstruction test, its fallback lane), as sharelanes does for stairs
and doors; the two Sims may clip at the ladder. The pool's own edge portal and fountains keep EA's table.
`poolsharehh`: household and selected Sims too.

Proof: none. No Sim waited at a pool ladder in s562a-c, so `poolshare`
never ran. NOT PROVEN: needs a forced repro (`poolshare-check`) or a storm on a lot with a busy pool.

### 35.1 Checks (§33-35)

- `node tools/selftest/elevskip/run.ts` (17), `elevparked` (7), `poolshare` (9), `sharelanes` (kind names updated);
  `build-fixes.ts`; `swap-stack-audit.ts` (three new swaps, all yield, stub remap: `TryTeleportSkip`,
  `ElevatorPortalComponent.OnPortalStart`, `ElevatorDoorsPortalComponent.OnApproachingPortalObject`); `fix-repro-check.ts`.
## 38. The next action is picked at once when the queue runs empty (`nextplan`, `nextplanhh`, `nextplanlog`; 2026-11-26, `post/nextplan-1126`, built, nextplan + nextplanhh ON since 2026-11-29 (§48), storm A/B s660)

User (2026-11-26): "we shouldn't notice the sims stopped waiting"; the next plan should be one "that would make more sense
combining with others".

### 38.1 The gap, from earlier runs [measured: actdelay `ActDelayCheck("result")` of s538-s558, 25 storm arms]
actdelay's `pick` bucket is the time a Sim stood with an empty queue until an autonomous pick was in it; its other buckets
run from the queue to the first step. Household Sims (n = 109-829 picks per arm; bins are x2 wide, so values are upper
edges):

| part | p50 ms | p90 ms | notes |
|---|---|---|---|
| queue empty -> autonomous pick queued (`pick`) | 288-480 (one arm 704) | 704-1408 | max 1.2-24 s |
| pick -> loop wakes (`wake`) | 26-36 | 44-72 | queuewake already on |
| posture transitions before Run (`preroute`) | 0-1 | 36-416 | stand up, put a child down |
| route plan (`plan-job`) | 18-44 | 44-120 | worker job; `plan-cpu` 0-1 |

Selected Sim: `pick` p50 208-704, p90 576-3840 ms. Storms run at ~296 sim ticks per real second (37.5 ticks a sim-minute):
288 ms is ~2.3 sim-min, 832 ms ~6.6 sim-min. At game speed 1 (one sim-minute a second) the sim-time parts of the gap last
that many seconds. So the gap is not tiny, and the pick step is 80-90 % of it; route plan and start-up are small.

### 38.2 Why the pick waits [verified, decompiled `Sim.DoInteraction`, `Sim.CanRunAutonomyImmediately`, `AutonomyManager.Simulate`, `Autonomy.RunAutonomy`, `InteractionQueue.InsertInteraction` / `RemoveLowerPriorityInteractions`]
1. Empty queue: `DistressIdle` / `PlayNonDistressIdleIfNecessary` (only queued idles), then `LoopIdle` (posture idle; can yield).
2. The Sim adds itself to `AutonomyManager` at once only if `CanRunAutonomyImmediately` (last action autonomous and
   succeeded; a non-selectable NPC also after a failure), its Service or an active role; else only after
   `kAutonomyDelayNormal` = 5 sim-min since the queue ran empty (2 after a player's cancel, 7 while talking with the active
   Sim, mounted its own). Every household Sim is selectable, so after any player-given action it stands 5 sim-min.
3. `AutonomyManager.Simulate` runs **one** `TryFindBestAction` per frame, alternating the high-LOD and low-LOD queues: a
   household Sim waits behind every high-LOD Sim queued before it, and every other frame goes to a low-LOD NPC.
4. The search (`ScoreInteractionsOnObjects`) can yield; the pick is added (`ConsiderPerformingAutonomousAction` adds only to
   an empty queue) and the Sim's 10-tick loop sleep ends (queuewake, §23).
5. A user-directed add cancels lower-priority autonomous entries in front (`RemoveLowerPriorityInteractions`,
   `HigherPriorityNext`): EA's own rule for "the player's order wins".
EA exposes no "about to end" point for interactions in general (exit animations are inside `Run`), and `RunAutonomy`
returns at once while a head exists unless `OverrideCurrentInteraction` (which means: replace the running one). So the pass
cannot run inside the old action's exit without replacing it; it runs right after it, before any idle.

### 38.3 What is built (NextPlan.cs, NextPlanCore.cs; counters 4940-4959, `kCounterSlots` 4960)
- Once per "queue ran empty" (head removed, `OnRemovedFromQueue` hook), at the start of `LoopIdle` (hook, stacked over
  queuewake's): a Sim that `NextPlanCore.Decide` lets go runs EA's own pass, `Autonomy.TryFindBestAction`, on its own task.
  Same scoring, same probabilities, same `InteractionQueue.Add`; only the moment changes. With a pick in the queue the
  posture idle is skipped (EA's loop never idles with a head). Nothing picked: EA's path (idle, manager queue). No retry.
- Decide: household Sims always (switch `nextplanhh`); NPCs (switch `nextplan`) only in high LOD and at most
  `kNextPlanNpcPerTick` (1) passes per sim tick, so the manager's one-a-frame throttle still bounds NPC search cost. EA's
  delay is kept for the active Sim (the player's window), a Sim talking with it, after a player's cancel, while mounted,
  and for every NPC; a non-active household Sim whose last action was the player's starts its next action at once.
- Household-aware pick: every autonomous add of a Sim claims its target when that is a single-use object (its type keeps
  `GameObject.GetInUseAutonomyMultiplier`: no seat, viewer or group logic of its own). While the claim lives (until the
  entry leaves the queue, or `kNextPlanClaimMinutes` = 5 sim-min), another Sim's search scores the object with EA's own
  route-pending factor (`GetRoutePendingAutonomyMultiplier`, what EA gives an object someone walks to). This closes the
  window between one Sim's pick and its first step, in which EA sees the object free. The facility planner (§36,
  `facilityplan`) scores inside the same search (its own hook on the same method), so busy-until, lines and booked
  hand-offs count there too. Claims: one per Sim, two dictionaries, O(1) per call, a sweep of at most 256 entries at most
  every 40 ticks, cleared at world load.
- No weights change: EA's candidates and scores, plus EA's route-pending factor for a claimed object.
- Scaled by how crowded the house is (user 2026-11-26: "different based on how many sims, utilities etc, so like a more
  relaxed routing on a 8 sim household"; `NextPlanCore.Ratio` / `Level` / `ClaimMinutes` / `ClaimFactor`): per lot, Sims
  (residents, or more when guests are there) per object of the scarcest kind (toilets, showers + baths, sinks, fridges,
  beds at two a bed, fridges at three a fridge (a 2 sim-min grab; with one a fridge every family home read high in s660-s662); a kind with none counts as one), recounted once a sim-hour or when the residents change. Below 2 =
  low (1-2 Sims, or plenty of facilities): claims live 2 sim-min (the pick -> first step window only). Below 4 = mid:
  `kNextPlanClaimMinutes` (5). From 4 = high (8 Sims and 1-2 bathrooms): claims live 10 sim-min and a claimed object gets
  EA's in-use factor (0.2) instead of the route-pending one, so the search takes a second-choice object or one in another
  room or on another floor (the facility planner's ETA rule adds the walk). Both factors are EA's own constants; nothing
  rises above EA's value. Not built: picking earlier than the queue-empty moment (38.2: EA's pass cannot run while a head
  exists without replacing it) and a lookahead window. Clipping and timing rules (§9 and others) are unchanged.
- Player's orders: never overridden (EA's add rules, 38.2 point 5); a pick cancelled that way is counted ("dropped by a
  higher-priority add"). Walks stay walks: the route is the picked interaction's own plan in `Run`. No route pre-plan:
  EA plans from the Sim's position after its exit, and a plan made earlier would start from the wrong spot.
- Probe (both arms): gap "queue empty -> autonomous pick queued" per scope in ms and sim-min, split into the wait before the
  search (EA "at once" class / EA delay class) and the search (`Autonomy.RunAutonomy(bool)` hook); same-target picks
  (claimed by / in use by another Sim); household autonomous actions done per sim-hour and household motive mean/min.
  `NextPlanCheck("run" | "result" | "reset")`, repro `nextplan-check`, selftest `tools/selftest/nextplan`.
- Off = compare mode (`would`; claims tracked, never applied). Swaps (all stacked, with a stub, swap-stack table rows):
  `Sim.LoopIdle`, `GameObject.GetInUseAutonomyMultiplier`, `InteractionInstance.OnAddedToQueue` / `OnRemovedFromQueue`,
  `Autonomy.RunAutonomy(bool)`.

### 38.4 Storm A/B (2026-11-26, Deck, s660 / s661 / s662; s606 setup: merged asi ci-45754579321 + its ini, heap 512, 30 min route storm, seed 156, new game from the world file, camsafe on, camera still) [measured]
Off = nextplan off (compare mode), on = `nextplan nextplanhh nextplanlog`. Household rows (the active household; NextPlanCheck
histograms are x2 bins, values are bin upper edges; actdelay `pick` has finer bins). 30 real minutes = ~240 sim-hours at
storm speed (~8 sim-min per real second). s660a is left out (claims were never made: the single-use test read
`DeclaringType`, which a swap rewrites; fixed and rerun as s661a). In these arms a single fridge made every family home
"high" contention; fridges now count three Sims each (38.3).

| arm | world, household | pick gap ms p50/p90 | sim-min p50/p90 | actdelay pick p50/p90 ms | wait before search ms p50/p90 (EA at once) | delay class sim-min p50 | search ms p50/p90 |
|---|---|---|---|---|---|---|---|
| s661a off | SV, Bunch (6) | 1024 / 2048 | 6.4 / 25.6 | 288 / 832 | 512 / 1024 | 12.8 | 1 / 113 |
| s660b on | SV, Bunch | 256 / 2048 | 1.6 / 12.8 | 72 / 416 | 128 / 128 | 1.6 | 1 / 128 |
| s662b on | SV, Bunch (8-Sim make failed, 38.5) | 256 / 1024 | 1.6 / 12.8 | 72 / 144 | 128 / 256 | 1.6 | 1 / 1 |
| s660c off | SU, Malan Hall (7) | 1024 / 4096 | 6.4 / 25.6 | 416 / 1152 | 1024 / 2048 | 25.6 | 1 / 1 |
| s660d on | SU, Malan Hall | 256 / 2048 | 1.6 / 12.8 | 104 / 704 | 128 / 1024 | 3.2 | 1 / 1 |

- The gap falls about 4x at the median (household p50 6.4 -> 1.6 sim-min; actdelay pick 288-416 -> 72-104 ms) and the
  delay class (after a player's action) from 12.8-25.6 to 1.6-3.2 sim-min. The search itself is ~1 ms at the median; the
  wait was the manager queue and EA's delay. Passes: 1030-1310 per arm, 761-971 queued, 159-220 of them in EA's delay,
  226-339 found nothing (EA's path then), 78-157 dropped by a higher-priority add (EA's rule, mostly the storm's own pushes).
- Pick -> first step (actdelay household): wake 30/44-72, preroute 0-1/176-288, plan-job 26-30/72-104 ms in both arms.
- Same target, household Sims (split counter, SV): off 71 claimed by another Sim + 22 in use (s661a), on 13 + 27 (s662b).
  All Sims (NPC-dominated): SU 1372 + 240 off vs 1316 + 247 on; claimed objects scored down 1250-1860 per on arm.
- Household autonomous actions done per sim-hour: SV 6.9 off vs 6.8 / 7.0 on; SU 7.3 off vs 7.8 on. Household motive mean
  at the end: SV 27.2 vs 23.3 / 24.9, SU 26.7 vs 28.9 (one sample each: noise). No worse needs.
- Errors: nextplan 0 in every arm; ErrorTrap 6-7 and 19 script exception lines in every arm (baseline). Hitch lines
  (`hitchwatch` >= 100 ms): SV 8 off vs 11 / 6 on, SU 19 off vs 25 on: within run-to-run spread, no nextplan frame in them
  [not traced per hitch].

### 38.5 8-Sim household A/B (2026-11-27, Deck, s664a off / s664b on) [measured]
Same storm setup (38.4); at storm start the story household `full-house` (8 Sims: two elders, two adults, a toddler, four
children) is made with the agent's `make_household` (funds 32000, the familyfunds cheat: at CAS funds no affordable lot
fit the crib and beds in s662b / s663b, which then ran on the old household and are left out) and switched to. Both arms
moved into "Shotgun Style - 2br, 1ba": 1 toilet, 1 shower/bath, 2 sinks, 1 fridge, 2 beds, contention ratio 8 (high).

| | off (s664a) | on (s664b) |
|---|---|---|
| household pick gap ms p50 / p90 | 1024 / 2048 | 128 / 2048 |
| sim-min p50 / p90 | 6.4 / 25.6 | 0.8 / 12.8 |
| actdelay household pick p50 / p90 ms (n) | 352 / 960 (2033) | 60 / 480 (2068) |
| delay class (after a player's action) sim-min p50 | 12.8 | 0.8 |
| household same-target picks: claimed by another Sim / in use by another Sim | 110 / 107 | 78 / 101 |
| claimed objects scored down (high level) | would 1410 | 1673 (854) |
| household autonomous actions done per sim-hour | 12.4 | 13.3 |
| household motive mean / min at the end | -0.9 / -100 | 2.7 / -100 |
| errors (nextplan / ErrorTrap / script exception lines) | 0 / 6 / 19 | 0 / 6 / 18 |
| hitch lines >= 100 ms | 9 | 8 |

- The gap falls 8x at the median in the crowded house; two household Sims heading for one claimed object fall by 29 %
  (in-use picks, EA's own 0.2 factor already, stay). The house stays overloaded either way (one toilet for eight: motive
  min -100 in both arms); the on arm finishes 7 % more actions per sim-hour.
- Proof status: storm A/B on two worlds and an 8-Sim house, 0 errors of its own, no hitch rise; one run per arm, so the
  needs and hitch differences are within noise. Not run: a forced repro of a player's queued order against a pre-pick
  (EA's own rule; counted as "dropped by a higher-priority add" 71-157 per on arm, the storm's pushes).

## 39. Seats next to a door or arch, and seats out of reach (`doorseat`, `doorseathh`, `seatreach`, `seatreachhh`, `seatsnap`; 2026-11-27, `feat/doorslot-1127`, built, default ON since the 2026-11-28 import, forced repro s682)

> On this branch (cut from upstream main) the fix, its counters, `DoorSeatCheck` and the selftest are included; the repro's `build_layout` `doors` list / `first` option and the `doorseat-force` entry in `tools/harness/repros.json` live on the combo branch (`feat/taskserve-1117`).

Community report: "objects becoming inaccessible when placed too close to a door/archway ... Even when you place tables
without MoveObjects, not all chairs are usable." Player wish (2026-11-27): "if sims cant reach the table chair they could
just teleport to the interaction maybe like the bed thing ... or walk there clipping through things". `DoorSeat.cs`,
rules in `DoorSeatCore.cs`, the seat path of blockeduse in `BlockedUse.cs` (§10).

### 39.1 How a Sim gets onto a dining chair [verified, decompiled `ChairDining`, `ChairBarStool`, `SittableComponent`, `EatingSurfaceImpl`]

- `ChairDining.RouteToForSitting`: a chair on its own first asks `CanEnableFeetFootprint` (its `ftp_Feet` area switched on,
  `World.TestObjectPlacement`, other Sims allowed); refused = no slot is planned at all and the route answers
  `FailedBecauseNoDestinationSpecified` with the chair as blocker (blockeduse never sees a slot list, so §10 cannot help).
  A chair at a table plans to its two side slots (`RoutingSlot_5`, `_6`), walks, and then asks `CanScootBack` (the
  chair where it stands with `ftp_Center` off): refused = the route-fail shrug at the chair, after a successful walk.
- `ChairBarStool.CanScootBack` tests the stool 0.75 m back; refused = only the front slot, or the shrug.
  `EatingSurfaceImpl` picks a table chair only when `CanGetInAndOut` (= `CanScootBack`) passes.
- Both tests are the build-mode placement test. Buy mode slots a chair only after `HandToolChildAllowPlacementInSlot`
  passes with its `ftp_BackPlacement` (pulled-out) area on. Sofas, loveseats and benches go through
  `SimRoutingComponent.RouteToUnusedPart` (one slot destination per free part) and fail only in the route plan.

### 39.2 What the forced repro shows (s682 rerun6, `phase-20261127-1252`, Deck, Sunset Valley new game) [measured]

Layout (`doorseat-force`, built with `build_layout` and its new `doors` list): a room 11x7, an inner wall with a door,
an arch and a door (diagonal to its table) in it, four 1x1 dining tables (three by the inner-wall openings, one away from
them with trash cans beside its south chair), a sofa beside the front door. `DoorSeatCheck furnish` slots chairs the way
the buy tool does (its buy-mode test first).

- The buy-mode test refused exactly the chair slots that face a door or the arch (the chair would pull out into the
  opening): 1 of 4 slots at the door table and at the arch table (the slot facing the opening), 3 of 4 at the
  trash-can table, 0 of 4 at the diagonal-door table; 11 chairs slotted. Every chair the buy tool accepts passed its seat test, every routing slot planned (`DoorSeatCheck lot`: 13 seats, all
  slots ok, sofa 9 of 9), and the selected Sim sat on every seat: 78 of 78 orders (13 seats, ordered and autonomous,
  three arms); doorseat / seatreach counters 0.
- So a chair placed legally next to a door is usable. The report's case is a chair whose pull-out area reaches into a
  door's keep-clear area although buy mode would refuse that slot: a door or arch built after the chairs, or a table set
  moved there (the door tool and a moved table do not run the chairs' test [inferred]). Rerun7 forces that end state.

Rerun7 (`phase-20261127-1409`, same layout, `furnish all`: the 5 slots buy mode refused are filled too; 18 seats; arms
off / door / full; each seat ordered, and as an autonomous pick in off and full):

| | off | door (`doorseat`, `doorseathh`) | full (+ `seatreach`, `seatreachhh`, `seatsnap`) |
|---|---|---|---|
| orders seated / not seated | 26 / 10 | 15 / 3 | 36 / 0 |
| seats unusable | 5: door chair, arch chair, 3 trash-can chairs | 3 trash-can chairs | 0 |
| how | - | door retry allowed the pull-out 2x | + pull-out allowed (chair clips) 4, snap onto the slot 2 (both faded, no clip route), grace walk 0, clip 0 |
| `routefail:` lines | 2 | 1 | 10 (the snapped chair's plans, then blockeduse's way out) |
| errors | 0 | 0 | 0 |

- Root cause [verified]: `DoorSeatCheck lot` on the forced chairs: the chair at the door and the chair at the arch plan
  both side slots fine (route ok), but their **`CanScootBack` placement test is refused, and passes when only that door
  (or the arch, `DoorSingleCountryArch`) is allowed to intersect**. The Sim walks there and shrugs. Not a routing slot in
  a portal footprint, not a one-slot approach: the chair's pull-out test counts the door's keep-clear area. The
  trash-can chairs are refused by the trash cans (no door passes), the furniture case.
- Sofa beside the front door: 9 of 9 slots plan, usable in every arm (no failure to fix there).
- Storm check s682b (10 min route storm, Sunset Valley, all five switches on): 0 errors, 0 script errors; 13 doorseat
  lines, most `seatreach` allowing a household bar stool's pull-out (the stool's 0.75 m test against other furniture /
  Sims), one dining chair whose door retry did not pass.
- Proof status: forced repro off / on, one run per arm; storm on-only. Not run: an EA-built world house, NPCs at a
  community lot (same code path, switch `doorseat` / `seatreach` without `hh`).

### 39.3 What is built

1. `doorseat` / `doorseathh` (counters 4980-4991): `ChairDining.CanScootBack`, `ChairDining.CanEnableFeetFootprint`
   and `ChairBarStool.CanScootBack` swapped. When the game refuses the test for a Sim (the build-mode and load calls pass
   no Sim and keep the game's answer) and a door stands within 3 m, the test is made again with that door allowed to
   intersect (the chair's own `mAllowIntersectionObject`, the field the game uses for the Sim and the table) and all
   Sims allowed. Passes = the Sim sits; walls, furniture and the table still count.
2. `seatreach` / `seatreachhh` (4995-4999): a seat (dining chair, bar stool, anything with a `Sittable`) the Sim cannot
   reach: (a) a seat test the door retry did not pass is allowed (the chair clips into what refused it); (b) a failed
   plan to a seat's slots goes through blockeduse's rules (§10) even with blockeduse's own switches off: walk up,
   **a grace of 2.5 s and a normal plan again** (the slot may have opened), then the walk through objects ("pass through
   objects", "no slot obstruction test", walls still count, at most 6 m).
3. `seatsnap`: only when no such walk exists, blockeduse's snap onto the nearest wanted slot (4 m), **behind a fade
   (`FadeOut` / `FadeIn`) when the Sim is on screen or near the camera**; without `seatsnap` the seat case keeps the
   game's answer. The way out is blockeduse's (§10.3 step 4).

Scope: the plain switches = Sims the player does not control, the `hh` ones = household and selected Sims (each alone),
humans only. Ordinary walks never come here. Off = compare mode. Check: `DoorSeatCheck run | result | lot | furnish
[all] | sit <i> [auto] | seated`; selftest `tools/selftest/doorseat` (25 checks); repro `doorseat-force` (arms off / door
/ full).

Counters 4980-4999 (`kCounterSlots` 5000): door retry cases / would / allowed scoot / feet / refused, no door near / kept /
exempt / errors / scoot refused / feet refused / snaps faded / lines / check sit orders / seated / not seated / seat cases
/ walked after the grace / clip / snap / seat test allowed.
## 22. The bedtime story's parent walks once (`readwalk`; 2026-11-24, `post/readwalk-1124`, built, ON since the 2026-11-28 import, proven §22.7)

### 22.1 The walk [verified, decompiled `Bed.cs`, `EnterRelaxing.cs`, `BedData.cs`]
`Bed_ReadToSleep.Run`: once the child's head is the story half and its transition targets a bed, the parent walks
to 3-5 m of the bed (`RouteToObjectRadialRange(bed, 3, 5)`, only when farther than 5 m or standing in a routing
slot's footprint). It then loops `LoopIdle` + `Sleep(0)` until `Bed_BeReadToSleep` runs, so it stands while the
child walks and climbs in. Only then does it walk to `part.RoutingSlotForSit` (`RoutingSlot_0` to `_3`, `_1` to `_2`,
`_4` to `_7`, `_5` to `_6`). `EnterRelaxing.Route` picks the part when the child reaches the bed (`mEntryPart`;
`Bed.SetContainedObject` claims it).

### 22.2 What is built
- `readwalk` (`ReadWalk.cs`, `ReadWalkCore.cs`, counters 4590-4595, `ReadWalkCheck`, selftest `tools/selftest/readwalk`).
  Swaps: `Sim.RouteToObjectRadialRange` and `Sim.LoopIdle` (both with a stub; `LoopIdle` is stacked with `queuewake`'s).
  Once the child's part is known (claimed, `EnterRelaxing.mEntryPart`, or the bed's only part), the parent walks
  straight to that part's sit slot. This replaces the 3-5 m walk, or happens from inside the idle loop on the
  parent's own task. EA's last `RouteToSlot` then finds the parent already there.
- The game's path is kept in these cases: the sit slot is within 0.7 m of the child's way (its position to its
  entry slot); the part has no sit slot; or our plan (`DoRouteFail` off, so no balloon) or walk fails. One try per
  story. One switch for every Sim. Off = compare mode. `readwalklog` writes one line per act.

### 22.3 Limits [inferred]
- On a double bed before the child reaches it, the part is unknown, so the 3-5 m walk stays and the early walk
  happens once the child's `EnterRelaxing` has picked its part.

### 22.4 Run in the game (2026-11-24, s532 off / s533 on) [verified]
- One story in the on arm: kept, because the sit slot was on the child's way (Jack Bunch to Arlo Bunch's single bed,
  while the child got in). No walk, no error. Off arm: no case. Not proven yet. Needs a forced story with the
  parent more than 5 m away and the bed's sit side clear of the child's way.

### 22.5 Forced repro (2026-11-24, repro `readwalk-pairjig-force`, runs r4-rp1 to r4-rp4): the story never started [verified]
- A child not in bed never offers "Read to Sleep" on the parent's menu: `Sim_ReadToSleep_PickBook`'s test
  (`SocialTest.TestReadToSleep`, `fromSocialization` false) answers false for a Child unless it already sits in the
  bed, and then `Bed_ReadToSleep` finds it in (EA walks the parent at once, `kKeepChildIn`). Outside the bed the story
  starts only from the socials ("Ask for Bedtime Story" by the child, the parent's social when offered).
- With a single bed, a bookshelf and the Tired moodlet, Kit's "Ask for Bedtime Story" ran at 19:00-23:00 (actdelay
  `SocialInteractionA:Request Bedtime Story`), but no book picker opened (`pending_dialogs` open false, 8 tries) and
  no `Bed_ReadToSleep` followed: readwalk counted nothing in any arm (would 0, kept 0, errors 0). Why the accept did not
  push the picker is not found yet. readwalk stays NOT PROVEN; next try: a parent and child of one family (made by
  `make_household` with a parent link), or the parent's own social in the Friendly menu.

### 22.6 Forced repro, second try (2026-11-24, `readwalk-force`, runs r6-rp1, r6-rp2): the story starts, readwalk keeps it [verified]
- New start: `ReadWalkCheck force:Parent|Child` pushes EA's `Sim.Sim_ReadToSleep_PickBook` as the parent's autonomous pick
  (`EffectivelyAutonomous`: a random book, no picker); its menu test hides it for a child out of bed, its running test
  (`SocialTest.TestReadToSleep(..., running: true)`) does not. It fetches the book (`Sim_ReadToSleep_GetBook`) and runs
  `Bed_ReadToSleep` + `Bed_BeReadToSleep` (r6-rp1: 3 of 3 arms; r6-rp2: 2 of 3, Kit went to sleep on her own once).
- readwalk counted every story: kept 3 (r6-rp1, both Sims from the mailbox) and kept 2 (r6-rp2, Kit 0.8 m beside the
  Left or Right entry slot, Bea 5+ m away), reason "sit slot on the child's way" (the sit slot lies within 0.7 m of
  Kit's way to her entry slot at that single bed); would 0, walked 0, errors 0.
- readwalk stays NOT PROVEN: the trigger works now, the single bed's sit slot is too close to its entry slots for the
  rule to act. Next try (not run, two-load cap): a double bed, the child at the far part, the parent's side open.

### 22.7 Forced repro on a double bed (2026-11-24, `readwalk-double-force`, runs r8-rp1, r8-rp2, build r8b): PROVEN [verified]
- Lot as `readwalk-force`, a double bed (BedDoubleBrass, entry slots Left 1192.3/1182.4, Right 1194.9/1182.4) in place
  of the single bed, Kit beside the Right part (away from Bea, who starts 5+ m off on the Left side). The readwalk line
  now names the sit slot, the child, the entry slot and how far the slot lies off the child's way.
- Off (r8-rp1): `would walk: ... RoutingSlot_2 1194.8/1182.8, child 1194.0/1182.3, entry RoutingSlot_1 1194.0/1182.3,
  0.88 m off the way`. Bea's samples (3 s apart): routing to 1192.4/1185.6 (3.2 m from the sit slot), stopped there,
  routing again, at the sit slot 15 s after the push: EA's stop and second walk.
- On (r8-rp2, two arms): `walked` 2; Bea routed without a stop from 5+ m off to the sit slot in 9 s. The off arm of
  r8-rp2 was `kept, sit slot on the child's way` (Kit's teleport landed on the entry slot, 0.50 m), as the rule asks.
  Errors 0 in both loads.
- r8-rp1's on arms were EA's child-in case (Kit stayed in the bed after the off arm, `setup_sims` said "already there"):
  the repro now moves Kit 4 m away before each later arm.

### 22.8 The story's parent idles on a door's lane end (`readlane` / `readlanehh`, 2026-12-10, `post/portallocked-1209`, built from code, default off, NOT RUN)

**Log (IP soak s2852, fixes off; s2853 on) [verified, logs].** Child Martina Collins stood three times 21.1-21.6 sim-min at
928.1,58.0,1203.8 (hall, room 9) in `transition EnterRelaxing target BedSingleBrass for Bed_BeReadToSleep`: every
stand-and-wait replan `Replan sync FailedBecauseDestinationPortalLocked blocker None`, `lock other: 13 locked cycles, 0
privacy`, `pushed 0`, `pass cycle 0 (5 plans)` (the people-free plans failed too), `end timeout`. routecause names the
blocker each time: `lane ends at the start DoorSingleCountry 0x4FC00534D025B40 0.7 m: L0=clear/Rosemarie`, i.e. Rosemarie
(follower 0x374A005429FBA970) within 0.5 m of the bedroom-side lane end of the bedroom door. Martina's own `PlanFromPoint`
lines in the same waits fail `NoPathToDestination blocker Sim 0x374A005429FBA970 at 927.7,58.0,1202.7` (Rosemarie, the
same spot all 65 sim-min, no route of hers in between; [inferred] she is the reader: the standwait line is cut before the
target Sim's name). The same door was closed to Christopher earlier (line 4177,
`L0=clear/Rosemarie`). s2853's MopPuddle / GussyUp waits at the 9>15 and 13/14 doors are the other shape of §7a (the
waiting Sim itself or a busy Sim on the lane end), not this one.

**Cause [verified, decompiled `Bed.Bed_ReadToSleep.Run`, `Bed_BeReadToSleep.Run`].** The parent loops `LoopIdle` + `Sleep(0)`
until the child's `Bed_BeReadToSleep` runs; before that it moves only when farther than 5 m from the bed
(`RouteToObjectRadialRange(bed, 3, 5)`) or standing on one of the bed's routing slot footprints
(`World.ObjectFootprintContainsPoint`): EA's intent is a parent out of the child's way. A parent that stopped on a door's
lane end (3-5 m from a bed is often just inside the bedroom door) is in the way all the same: the goal step's portal edge
(`0x634500` -> `0x6338A0`, §7a) fails on a standing Sim's footprint, with or without "blocked by people", so the child's
replans answer status 18 with no blocker, `standwaitfix` finds nobody to push (the parent is 1.2 m away, not at the
destination), and the parent never moves (its interaction is no `IBePushedCanCancel`, so the game's push would be refused
anyway, and must not cancel the story). Mutual wait until the timeout fails the child's route; the story starts over.

**Fix (`ReadWalk.cs` `RlTry`, rule `ReadWalkCore.LaneStep`).** In the parent's own idle loop (the `LoopIdle` step readwalk
already has), once per story and only while the child walks to the bed (EA's own condition for that loop): a parent within
0.5 m (the door's `DoAdditionalLaneChecks` radius) of any portal lane end on its floor walks to a free spot of its own room
(the game's push plan rule `SetValidRooms` = its room; petrelax's candidate rings 2-3 m, away from the lane end first,
shared `PetRelaxCore.Candidate` / `PrxLaneEnds`), at least 1 m from every lane end and off the bed's routing slot
footprints, planned with `DoRouteFail` off. The story goes on; nothing is pushed, cancelled or teleported, no lock is
touched, the child's order is not changed. No spot or a failed walk keeps the game's wait. `readlane` covers parents the
player does not control; household and selected parents need `readlanehh` as well. Off = compare mode (`would step off`).
Counters 6020-6025; lines with `readwalklog`; `ReadWalkCheck run|result` carries the rule's controls; selftest
`tools/selftest/readwalk` (15 checks).

**Repro.** A forced repro is not written: the parent's spot is where EA's book fetch and 3-5 m walk leave it, which a
harness cannot pin to a lane end without moving the parent itself (that would test our placement, not the case). Natural
case: the Collins IP soak (s2852 steps) with `readlane`, `readlanehh`, `readwalklog`, `standwaitlog`, `routecauselog`;
must on the ON arm: `readwalk: readlane stepped off: Rosemarie Collins` and no `Bed_BeReadToSleep ... end timeout`
standwait line. Check repro `readlane-check` (controls only).

**Siblings / leads.** Same shape (an idle Sim parked on a lane end while it waits for the Sim it closes the door to): any
`LoopIdle` wait on a partner. Not built: no other case in these logs. s2853 cases where the waiting Sim itself stands on the
lane end (`L0=Martina/self`) belong to `standwaitfix`'s yield/pass (§7a lead).

## 40. Dishes washed at a free kitchen sink, or joined to a wash instead of EA's sink line (`sinkfree`, `sinkfreehh`, `sinkfreelog`; 2026-11-27, `post/sinkfree-1127`, built, `sinkfree` ON since the 2026-11-28 import (`sinkfreehh`, `sinkfreelog` off), storm A/B s693, forced repro s700-s701)

### 40.1 What the household waits on

The household wait census (s691, 8 Sims in the 2-bedroom, 1-bath "Shotgun Style" lot in Sunset Valley, storm
seed 156) put the bathroom sink third with the planned fixes on (s691b: 25.5 sim-min per Sim-day, up from
10.1 with the fixes off), and 17 of those 23 waits were dish cleanup (`ServingContainer_CleanUp`) waiting
behind a Sim brushing its teeth. EA's `ServingContainer_CleanUp.GetBestObjectToWashDishes` takes the closest sink in
the Sim's room, else on the lot, whether it is in use or not (`skipObjectsInUse: false`). `CheckInUseAndRoutable`
only halves an in-use sink's score (`kCleanupScoreModifierForInUse` 0.5, so a busy sink counts as twice as far), so a
bathroom sink a step away beats the kitchen sink, and a busy kitchen sink beats a free one two rooms away.

How EA's dish trip runs (decompiled, verified): eating ends with `EatHeldFood.TryPushCleanup`, which pushes the
plate's `ServingContainer_CleanUp`. Its `DoCleanUp` gathers every dirty plate in the room into one stack (up to
`kMaxDishStackSize` 8, `PickUpAnother`), so EA already merges most trips: in s700 four Sims made 1-3 trips a round.
It then pushes `Sink.WashDishes` as a continuation on the picked sink, so the sink is always game-picked, never a
player order. `WashDishes.Run` calls `Sink.RouteToSink`, which is `Line.WaitForTurn(..., kTimeToWaitInLine 15)`
(EA's `SimQueue`, at most 3) and then `RouteToSlotAndCheckInUse`; then `StandardEntry`, the `TimedStage` of
`WashDishesLengthInMinutes`, EA's `kWashedOneDish` / `kCleanedObject` events and `Destroy` of the stack. The
in-game `WashDishesLengthInMinutes` is 1.0 sim-min (tuning, read in s700), so the washing is short: the wait is the
walk plus EA's line behind the Sim at the sink.

### 40.2 The fix (`SinkFree.cs`, rules in `SinkFreeCore.cs`)

1. **Kitchen sinks first.** EA's pick runs as before, then `SinkFreeCore.Pick` keeps it when it is a free kitchen
   sink, else takes the nearest free kitchen sink, using EA's own tests (not broken, not charred, `CanRouteToSink`)
   and EA's level factor (`kDifferentLevelScore` 0.25). A bathroom sink gets dishes only on a lot with no kitchen
   sink, and the fix never moves dishes from a kitchen sink to a bathroom one. The kitchen test is "a `SinkCounter`
   in a room with no toilet, shower or bathtub": pedestal sinks (for example `SinkPedestalModerate`) derive from
   `Sink`, not `SinkPedestal`, so the first test (`is SinkPedestal`) took them for kitchen sinks (found in s694).
2. **Locked rooms skipped.** A sink in a room locked for privacy (`Lot.RoomLockedByPrivacy`, the same test
   facilityplan and bathroomwait use, so privacyroom's answer when that is on) is skipped while another usable sink
   exists (`SinkFreeCore.PickOpen`). If EA's own pick is locked, the nearest open sink stands in for it. s693 had
   1 `WashDishes` route fail on a locked portal per arm (and 12 / 6 `CleanUp` fails, which are the plate pickups,
   not the sink pick).
3. **Join a wash instead of waiting in EA's line.** At the start of the dish Sim's `WashDishes.Run`, which is where
   `RouteToSink` would put it into `Line.WaitForTurn`, `SinkFreeCore.Join` asks whether it would wait there:
   the washer's stage still runs when it arrives (`TimedStage.TimeRemaining` against its walk,
   `FacilityPlanCore.Travel`), Sims stand in EA's line, another dish Sim ahead would still be washing when it
   arrives, or facilityplan's `FpBusy` (busy-until of the sink, its line and queued users) is past its arrival.
   If not, EA's own line and wash run unchanged. If it would wait and another kitchen sink is not free:
   - **hand-in** (current wash): another Sim washes there now: the dishes join that wash;
   - **merge** (next wash): another Sim with dishes waits in the line or walks there: the dishes join its wash,
     only while its stack plus what already joined plus these fit in EA's `kMaxDishStackSize`;
   - a sink busy with something else (hands, teeth) has no wash to join: EA's line.
   At most `kHandCap` = 3 hand-in dishes per wash, else EA's line.
4. **Put-down.** The Sim walks to the sink for real and sets the dishes down with EA's
   `CarrySystem.PutDownOnNearestSurface` on a counter or table within 2.2 m of the sink (same room and lot, not in
   use). With no such surface the floor by the sink is used only when camsafe's `CsDecide` says nobody sees it (EA's
   `PutDownOnFloor` after a real walk); else EA's line and own wash. No dish is ever left on a seen floor.
5. **Out of sight.** Right after the put-down the dish gets EA's `FadeOut`, a hidden footprint and all interactions
   off (`DisableInteractions(All)`). It looks washed along with the washer's dishes, and nobody can pick it up. The
   joined wash's `TimedStage` grows by 1/16 of EA's wash length per dish (0.06 sim-min in game), at most +20 % in all
   (`SinkFreeCore.ExtraMinutes`). When that wash's `Run` ends with its stage done, each joined dish gets EA's events
   (`kWashedOneDish` per stack item, `kCleanedObject`) and is destroyed, as EA destroys a washed stack. **The
   washed-dish credit goes to the Sim who washes**, who did the work; the Sim who brought the dish gets none.
6. **Stops.** If the joined wash stops while the dish Sim is walking over (or the next wash's stack filled up), the
   dish is shown again (`FadeIn`, interactions on) and EA's `ServingContainer_CleanUp` is pushed on it as the dish
   Sim's continuation: it picks the dishes up again (with any others in the room) and washes them itself; it does not
   try to join again on that trip. A wash that ends early later (cancel, reset, need) shows the dishes again where
   they lie, dirty, for EA's cleanup; a world load does the same for any loose dish still hidden, and a reset washer
   is caught at the next dish trip. Nothing is created, so nothing is lost or duplicated.

The other nearest-sink pick for dishes (`BarTray.CleanUp`) already skips sinks in use. When the switch is off but
`sinkfreelog` is on, the fix only logs and counts what it would do. `sinkfreehh` extends it to household and
selected Sims (off, they count as exempt, so the off arm of a household repro shows exempt, not would). Player
orders are never rerouted: `WashDishes` is only EA's continuation of a cleanup. `SinkFreeCheck("run|result|home|reset")`
(repros `sinkfree-check`, `sinkfree-force`). Selftest `tools/selftest/sinkfree`: pick with every busy mask, open
pick, the join rule, the hand-in cap grid and scope, the merge stack grid, extra time and its cap, end of wash.

### 40.3 Works with

- **nextplan**: claims only autonomous queue picks of single-use targets; sinks are never claimed, so no overlap.
- **facilityplan**: sinkfree reads its `FpBusy` for the wait test and the same privacy test; facilityplan scores
  bathroom visits and never moves dishes, so neither undoes the other.
- **fridgeline, servingshare**: act before eating (fridge line, shared serving); sinkfree acts on the plate after,
  through EA's own cleanup.
- **privacyroom / bathroomwait**: the locked-room skip asks `RoomLockedByPrivacy`, so it follows privacyroom when on;
  sinkfree never enters a locked room to set a dish down (the surface must be in the sink's room).
- **clipwait, doorseat / seatreach**: sinkfree adds no snaps or clips; the walks are EA routes.
- **camsafe**: the floor put-down uses its `CsDecide`; nothing else is hidden from view.

### 40.4 Storm A/B s693 (s691 setup: arm a = planned fixes, arm b = planned fixes + sinkfree + sinkfreehh, v2)

| per Sim-day (Northcott, 7.2 Sim-days each) | s693a | s693b |
|---|---|---|
| sink, bathroom | 2.0 (n=1) | 0 |
| sink, kitchen | 3.6 (n=5) | 5.5 (n=5) |
| all waits | 84.0 | 70.4 |

25 dish trips went through the hook in s693b, 6 with EA's sink busy, no moves to a kitchen sink needed, no hand-ins,
0 errors. The kitchen-sink and total figures rest on five waits per arm and do not separate the arms.

### 40.5 Forced repro `sinkfree-force` (s700, s701)

Household "Basin" (4 Sims, Myrtle Bungalow in Sunset Valley via `make_household` funds, one kitchen counter sink
plus the bathroom sink), all planned fixes on in both arms (facilityplan, facilityquick, facilitychain,
showerpeeplan, nextplan, clipwait, each with its household switch). Hand rounds: Ada takes a plate from a platter,
the others 6 sim-min later, 3 s apart; merge rounds: two at once; one cancel round on the on arm (Ada cancelled
mid-wash, every hidden dish must be shown again).

s700 (v3, join at the start of the trip whenever someone washed):

| | off | on |
|---|---|---|
| `WashDishes` line waits | 5, 35 sim-min | 0 |
| dish trips, mean | 13, 13.0 sim-min | 12, 12.0 sim-min |
| hand-ins | - | 2 (1 washed, 1 washer stopped first) |
| merges | - | 0 |

A handed-in trip took 4.4 sim-min against 9-13 for washing one's own. The other hand-in found the 1-min wash
already over, so the dish was left dirty on the counter; that is why v4 (this version) joins only where EA's line
would make the Sim wait and pushes EA's cleanup back on the dish when the wash stops first.

s701 (v4, this version: join only where EA's line would make the Sim wait; same repro, same house):

| | off | on |
|---|---|---|
| `WashDishes` line waits | 6, 67.1 sim-min | 3, 20.7 sim-min (1 of them cancelled by the round's end) |
| dish trips, mean | 10, 19.0 sim-min | 16, 11.7 sim-min (own washes 14.8) |
| joined the next wash (merge, Sim in EA's line) | - | 5 trips, 7 dishes, 3.2-6.3 sim-min each (mean 4.7) |
| joined dishes washed with EA's events | - | 7 of 7 |
| hand-ins to the Sim washing now | - | 0 (EA's 1-min wash always ended before the next Sim arrived) |
| shown again / taken back with EA's cleanup | - | 0 / 0 (no joined wash stopped during a walk) |
| no counter by the sink while seen: EA's line instead | - | 1 |

Every join fired with one Sim in EA's line ahead (`line 1`, facilityplan's busy 2.0 sim-min) and joined that
Sim's wash; the joined stack grew the wash by 0.06-0.20 sim-min. The off arm counts household Sims as exempt
(`sinkfreehh` off), so it logs no "would" lines. Some rounds had no dish trips in either arm (the Sims did not eat
in the window), so trip counts differ between arms. The cancel round again found no joined dish pending (the Sims
were still eating at the cancel), so the early-stop show-again path rests on s700's washer-stopped case and the
selftest; the CleanUp push-back path was not reached in game.

Immersion (s700, s701): every put-down on a counter, 0 floor put-downs, 0 snaps, 0 clips, nothing odd seen in the
logs (no dish on a floor, no kitchen chore in a bathroom). Bin pair at the s612 baseline before and after each run.

Counters 5000-5019 and 5080-5087 (`kCounterSlots` 5090; 5020-5079 belong to other branches): dish trips / EA's sink
busy / switched / would / no better sink / exempt / errors / EA's sink free / not a sink / lines / to a kitchen sink
/ dishes handed in / hand-in would / capped / handed dishes washed / left down / moved while hidden / washer stopped
first / hidden dishes shown again / dishes merged; merge would / merge stack full / (spare) / merge lost / locked
sink skipped / no surface by the sink / floor put-down, unseen / put-down on screen.
## 41. The household fixes as one system: shared grace, order test, claims and snaps (`HhShared.cs`, `HhSharedCore.cs`; 2026-11-27, design review of §8-§40 and docs/690, built, no switch of its own)

Review of nextplan, facilityplan, fridgeline, privacyroom / bathroomwait, servingshare, clipwait / blockeduse /
standwaitfix, doorseat / seatreach, sinkfree, camsafe and the fridgeshare draft: where two fixes act on the same event,
keep their own claim, grace or fade machinery, could move an action the player ordered, or could look odd on screen.
[verified in the source: hook lists, `ShortcutOn` sites, state tables]

### 41.1 Findings, ranked

1. **Three graces.** clipwait / simpass / petrelax read the tunable `kClipGraceMinutes` (2.5 sim-min), seatreach had its
   own `kSrGraceMs = 2500` real ms, unstuck its own `kGraceMinutes = 2.5`, and a clipwait check helper a literal `2.5f`.
   A player who tunes the grace changed only the first group. **Done:** one accessor, `HhGraceMin()` / `HhGraceMs()`,
   over `kClipGraceMinutes` (`HhSharedCore.kGraceMin` is the default); every read goes through it.
2. **Reservations outside nextplan's table.** nextplan's claim table (§38) is the only "this Sim is about to use that"
   record, but it held only a Sim's next autonomous target (one per Sim, dropped by its next claim). Chairs and puddles
   had none; sinkfree keeps pending hand-ins and facilityplan keeps uses with an ETA in tables of their own (those are
   uses in progress, not reservations, and stay). **Done:** `NextPlanCore.Hold` / `Drop` (a reservation that the Sim's
   next claim does not drop) with `HhHold` / `HhHolder` / `HhHeldByOther` / `HhDrop`; seatclash (§42) and mopclaim (§43)
   use them, so nextplan's pick factor and every fix read one answer.
3. **Snaps faded for seats only.** blockeduse's snap onto a closed slot and its snap back out moved the Sim in view
   with no fade unless the case was a seatreach seat. **Done:** `HhSnapSeen` / `HhSnap`: every blockeduse snap is
   faded out and in when the Sim, the place it leaves or the place it lands on can be seen (camsafe's on-screen answer
   through `UcOnScreen`). A woohoosnap / pairsnap exit keeps its own timing (the pair is animated together).
4. **"Is this the Sim's own pick" written four ways.** facilityplan and lineswitch read `Ia.Autonomous`, clipwait
   `!Autonomous && IsPlayerSim`, bathroomwait and fridgeline their own. All mean the same rule: an action the Sim did
   not pick itself is never moved to another object. **Done:** `HhDirected(ii)` / `HhPlayerOrder(ii)`; facilityplan,
   lineswitch, clipwait, bathroomwait and fridgeline call them.
5. **Scope rule written per fix.** doorseat, sharelanes, unseenskip and lineswitch each have a copy of "base switch =
   NPCs, hh switch = household, both off = would". **Done for new fixes:** `HhSharedCore.Scope`; the older copies give
   the same answers and stay until their files are next touched.
6. **Two fixes on one event, checked, no change needed.** `GameObject.GetInUseAutonomyMultiplier` is swapped by
   facilityplan and nextplan: both only lower the factor and nextplan never goes above the answer it received, so the
   result is the lower of the two, not their product. `StandAndWaitCycleHandler` is swapped by standwaitfix and clipwait:
   standwaitfix acts on blocked cycles, clipwait on elapsed time, and whichever ends the wait first leaves the other
   nothing to do. seatreach runs inside blockeduse's failed-plan step (one walk, one snap).
7. **For the other branches** (not changed here): sinkfree should ask `HhDirected` before a hand-in or a sink switch is
   applied to an ordered "Wash dishes" on a named sink, take an `HhHold` on the sink it picked for the carry, and fade
   through `HhSnap`-style on-screen tests (it already uses EA's fade). fridgeshare should take its "let in" Sims as
   `HhHold`s on the fridge, read the grace from `HhGraceMin()`, use `HhSharedCore.Scope`, ask `HhDirected` for the head
   that keeps its turn, and number its section §44.
8. **Open, not changed:** nextplan treats every object without its own in-use rule as single-use, so a dining table, a
   sofa or a platter with free places is scored as route-pending while one Sim's claim is open. EA's own rule does the
   same once that Sim's route exists, so this only starts a little earlier; a per-part claim would be the better model.

### 41.2 What is unchanged when the switches are off

`HhShared.cs` has no switch and no hook. The grace accessor returns the value the old reads returned (negative or NaN
tunables count as 0, as `ClipWaitCore.Due` already did); the order helpers return the same booleans; `Hold` adds
entries only when a fix that is on calls it; the snap helper runs only inside blockeduse's snap, which needs
blockeduse / seatsnap on. Selftests: `tools/selftest/hhshared` (11 checks), nextplan's hold cases (49 checks).

### 41.3 The player's door locks (2026-11-27)

The player's rule: "If its locked its manually locked, i think we shouldnt mess with that". EA has two separate
mechanisms [verified, decompiled `CommonDoor`, `PrivacySituation`]: the door's own lock (`CommonDoor.tLock`: nobody,
selected Sim, household, pets, owner list, VIP room; asked by the door through `CommonDoor.IsAllowedThrough`), set by
the player, and the automatic privacy situation a Sim gets while it showers, bathes or uses the toilet (a room
restriction plus a portal check for autonomous routes). Audit of the household fixes against the first:

- clipwait / simpass / petrelax switch off `BlockedByPeople` only: Sims and pets, never a door. No bypass.
- blockeduse / seatreach / reachuse / unstuck plan with `PassThroughObjects`: object footprints only; a locked door is
  a portal restriction, the plan still fails there, and `BlockedUseCore.Kind` leaves "portal locked" plans to the game.
  No bypass in the walk. The **snap** picked its slot by distance alone: a slot within 4 m behind a locked door could
  be chosen when the plan failed for furniture. **Fixed:** `HhDoorLockedAgainst` (a room all of whose doors the
  player locked against the Sim) keeps the game's result for a snap into another room.
- doorseat changes the chair's placement test only (the door's keep-clear area), not who may pass the door.
- nextplan, facilityplan, lineswitch, sinkfree, servingshare, fridgeline queue EA's own interactions; their routes ask
  the door as always. sinkfree skips sinks in a privacy-locked room; it should ask `HhDoorLockedAgainst` as well so a
  Sim is not sent to a sink it cannot reach (it would only fail at the door, as in EA's game).
- standwaitlocked ends a wait at a privacy-locked room earlier; it opens nothing.
- reachcache sets doors to `Nobody` for a moment and restores them in the same call (its own measurement; docs/688).
- familybath (§44) changes the privacy situation's rule only and refuses any room the player locked.

## 45. A toilet clean waits while Sims wait for the toilet (`cleandefer`, `cleandeferhh`, `cleandeferlog`; 2026-11-27, `post/cleandefer-1127`, built, default off, storm A/B s703)

[verified, decompiled `Toilet.Clean`; s691 / s693 linewait lines "Clean target ToiletCheap"] Cleaning the toilet is an
ordinary use of it: the cleaner walks to the toilet's slot, takes the toilet (or stands in its line) and other Sims
wait behind the cleaning.

Fix (`CleanDefer.cs`, rules in `CleanDeferCore.cs`): when a Sim's **own pick** to clean a toilet starts
(`Toilet.Clean.Run`, before its walk) and other Sims wait for that toilet, the clean ends at once, quietly: no walk, no
shrug; the Sim's autonomy picks something else and comes back to the cleaning later. Waiting means: in the toilet's
line; the toilet as the target of a queued action; a claim or hold on it in nextplan's table (`HhHolder`, §41); or a
household Sim at home whose bladder is at bathroomwait's level (-20). An ordered clean (the player's click, a maid's
pushed job) is never deferred. A toilet is not deferred for more than 120 sim-min in a row (it would stay dirty in a
house where someone always needs it). Ordering only: no autonomy weight, need or duration is changed.

Scope: `cleandefer` = Sims the player does not control, `cleandeferhh` = household and selected Sims. Off = compare
mode (`would`). Swap: `Toilet.Clean.Run`. Counters 5100-5107. Selftest `tools/selftest/cleandefer` (5 checks).

**Storm s703** (see §44.3 for the set-up; arm b = planned set + familybath + cleandefer): 32 autonomous toilet
cleans started, 31 deferred, 0 errors, 0 capped; in arm a (off) the one clean of the run hit a NullReferenceException in
the waiters count (an empty line is null), caught by the hook and fixed before arm b. 31 of 32 is too many: almost
all waited for "a household Sim with a bladder need at -20", which is nearly always true with 8 Sims and one toilet, so
the toilet would only be cleaned at the 120 sim-min cap. The need now counts from EA's urgent level (-60); **that
change is not run in game**. The toilet line was 23.3 sim-min per Sim-day in a and 17.7 in b (inside the run-to-run
spread, §44.3), so the gain is not proven; what the run shows is that the deferral works and ends quietly.

## 42. Clashes at the dining table: the chair is held from pick to seat, the push wait ends after the grace (`seatclash`, `seatclashhh`, `seatclashlog`; 2026-11-27, `post/seatclash-1127`, built, `seatclash` + `seatclashhh` default ON since the 2026-11-28 import (push-wait part proven), `seatclasharrive` (taken-on-arrival part: holds, repick, early end of a doomed approach; not proven) own switch, default off, forced repros s702a / s702b)

The player's report: "the clashing animations when getting into the table". The wait logs (linewait, standwait,
routefail) do not see these: the Sim walks to a chair, plays the route-fail shrug and gives up.

### 42.1 Why [verified, decompiled `ChairDining.RouteToForSitting`, `SitHereForEating.Run`, `EatingSurfaceImpl`, `GameObject.PushSimsFromFootprint`, `RoutingComponent.PushSimsStatic`]

A walk to a dining chair can end in the shrug three ways (the bar stool has the same steps):

1. **Taken on arrival.** `SitHereForEating.Run` picks its chair with `GetClosestFreeSlotPair` (the nearest chair that
   is not in use), puts the Sim in the chair's use list only while the plate is put down, and takes it out again before
   the walk to the chair. A second Sim that picks in that gap gets the same chair; whoever arrives second finds it in
   use and shrugs.
2. **Push failed.** At the chair the game pushes the Sims standing behind it and waits up to 15 sim-min
   (`kTotalSimMinutesToWaitForSimsToBePushed`). A Sim that cannot be pushed (in a conversation, or its action refuses)
   makes the answer false at once: shrug.
3. **Pull-out refused.** `CanScootBack` is the build-mode placement test with only the sitting Sim allowed; a Sim still
   behind the chair refuses it: shrug. (A door or furniture behind the chair is §39.)

### 42.2 Probe (always counted; lines with `seatclashlog`)

Every `RouteToForSitting` of a dining chair or bar stool with a Sim: the exit (seated / taken on arrival / push failed /
pull-out refused / walk failed or other), the shrugs, each push wait in sim-min, and the time from the chair pick (or
the approach's start) to seated. `SeatClashCheck result` prints them, `reset` clears them.

### 42.3 Fix (`SeatClash.cs`, rules in `SeatClashCore.cs`)

For the Sims the switches cover (`seatclash` = Sims the player does not control, `seatclashhh` = household and selected
Sims, `HhSharedCore.Scope`):

- **a. The pick is held.** The chair `SitHereForEating` picks is a hold in nextplan's claim table (`HhHold`, §41) until
  the Sim sits or its walk fails (or `kNextPlanClaimMinutes`). A pick that lands on a chair another Sim holds or claims
  is made again with EA's own rule over the remaining free chairs; when every free chair is held, the answer is EA's
  "no chair" (the Sim does not walk to the table: no shrug). The table picks the chair in this path, so a chair the
  player clicked is never changed. A Sim that reaches a chair another way (a posture change picks the seat) holds it
  from the start of its approach; an approach to a seat another Sim is already walking to, or sits on, ends before its
  walk (EA's "taken on arrival" without the walk and the shrug: the Sim stands a sim-minute and its action picks again).
- **b. The push wait.** EA's pushes start as before; the Sim then waits until the area behind the chair is clear, at
  most the shared grace (`HhGraceMin`, 2.5 sim-min; no grace when nobody sees it, camsafe). After the grace the chair
  pulls out past the neighbour: a brief partial overlap of chair and legs, no walk through a standing Sim, no snap.
- **c. The pull-out test** after such a grace is asked again with Sims allowed (the chair's own
  `mAllowIntersectionAllSims`, which the game uses for the feet test). Furniture, walls and doors still refuse it.

Works with: nextplan (one claim table: a Sim whose next action sits on a chair also keeps others off it), doorseat /
seatreach (their `CanScootBack` swap runs inside this one and answers first), clipwait (the same grace), camsafe.
EA's events, buffs and the eating itself are untouched: only which chair, and how long the wait.
Off = compare mode: counted (`would`), nothing changed.

Swaps: `ChairDining.RouteToForSitting`, `ChairBarStool.RouteToForSitting` (probe round the game's body),
`ChairDining.CanScootBack`, `GameObject.PushSimsFromFootprint` (only a waiting push at the seat of a running approach
is changed), `EatingSurfaceImpl.GetClosestFreeSlotPair`. Counters 5020-5039. Sofas and benches
(`Sim.RouteToUnusedPart`) are not covered.

### 42.4 Checks

Selftest `tools/selftest/seatclash` (19 checks). Forced repros `seatclash-force` (4-seat `TableDiningBistro`) and
`seatclash-force6` (6-seat `TableDiningMission`): 8 household Sims, a group meal by the counters, all 8 ordered to grab
a serving at once, three rounds per arm; both arms run the planned-on household set of this branch (facilityplan,
facilityquick, facilitychain, showerpeeplan, nextplan, clipwait, doorseat, seatreach, all with hh), arm on adds
`seatclash` + `seatclashhh`.

### 42.5 Forced repro runs s702 (2026-11-27/28, Deck, Sunset Valley new game, 8 household Sims ordered to grab a serving at once, 3 rounds per arm, camera on the lot; both arms with the planned-on set of this branch) [verified in the repro logs]

Counters are per arm (cumulative over its 3 rounds); "household" = the 8 Sims, the totals include townies elsewhere.

| run (table, build) | arm | approaches | seated | taken on arrival | push failed | shrugs | push waits: n, sum, longest (sim-min) | grace ends (on screen) | ended before the walk | errors |
|---|---|---|---|---|---|---|---|---|---|---|
| s702a run 1, 4 seats, holds at the table's pick only | off | 35 | 32 | 2 | 1 | 3 | 1, 15.3, 15.3 | 0 (would 1) | - | 0 |
| | on | 38 | 35 | 3 | 0 | 3 | 23, 5.6, 2.6 | 1 (1) | - | 0 |
| s702a run 2, 4 seats, final build | off | 29 | 25 | 0 | 1 | 1 | 1, 15.2, 15.2 | 0 (would 1) | 0 | 0 |
| | on | 32 | 30 | 2 (household 0) | 0 | 2 (household 0) | 18, 2.7, 0.7 | 0 | 0 | 0 |
| s702b, 6 seats, final build | off | 39 | 34 | 0 | 3 | 3 | 3, 45.5, 15.3 | 0 (would 3) | 0 | 0 |
| | on | 43 | 43 | 0 | 0 | 0 | 25, 10.3, 2.7 | 3 (3) | 2 | 0 |

Pick (or approach start) to seated, sim-min, p50 / p90: run 2 off 1.6 / 8.4, on 3.2 / 12.0; s702b off 1.6 / 7.1, on 6.4 /
8.5 (log bins, upper edges; the on arms seat more Sims, including those that waited out a grace). Snaps 0 in every arm;
on-screen partial clips = the grace ends on screen: 1, 0 and 3.

- **Push wait: PROVEN.** Every off arm had a Sim stand the full 15 sim-min behind a chair and then shrug (5 cases in 3
  runs, 76 sim-min); no on arm had one (0 of 113 approaches), the longest wait was 2.7 sim-min, and 4 approaches ended
  their grace with the chair pulling out past the neighbour.
- **Taken on arrival: NOT proven.** It occurred only in run 1 (off 2, on 3: that build held a chair only at the table's
  pick, and most Sims reach their chair through a posture change). The final build holds the seat from the approach's
  start and ends a doomed approach before its walk; in its two runs no household Sim was taken on arrival in either
  arm (the 2 in run 2 "on" were townies on a community lot), and the early end fired twice. More rounds are needed to
  see it fail in an off arm with this build.
- The pull-out retry with Sims allowed never fired (0): with seatreach on in the set its own test passes first.
## 43. A puddle being mopped is held (`mopclaim`, `mopclaimhh`, `mopclaimlog`; 2026-11-27, `post/mopclaim-1127`, built, `mopclaim` default ON since the 2026-11-28 import (forced repro s702c), `mopclaimhh` / `mopclaimlog` off)

Household wait census s691: a second mopper walks to a puddle another Sim is already mopping and shrugs; about
0.3 sim-min per Sim-day, but a visible "confused Sim" moment.

**Why** [verified, decompiled `Terrain.Mopping.Run` / `MopTile`, `PuddleInteraction.GetClosestPuddle`]: mopping takes
the nearest puddle of the room, walks there, and only then asks `PuddleManager.CanMopPuddle` with Sims counted; the Sim
already mopping that tile refuses it, so the second Sim plays the route-fail shrug and its mopping ends. A puddle is a
floor tile: no use list, no reservation, and EA's hidden "mop the floors" action sends every Sim to the lot's first
puddle.

**Fix** (`MopClaim.cs`, rules in `MopClaimCore.cs`): the tile a mopping Sim takes is a hold in nextplan's claim table
(`HhHold`, key = lot, level, tile; §41). A Sim whose own pick (autonomous) lands on a tile another mopping Sim holds
takes the nearest puddle of the room nobody holds; with none left its mopping ends at once, without a walk or a shrug.
An ordered mop (the player's click on that puddle, a script's push) is never moved: it keeps EA's puddle and takes the
hold over. A hold whose Sim stopped mopping is dropped at the next read. Scope: `mopclaim` = Sims the player does not
control, `mopclaimhh` = household and selected Sims. Off = compare mode (`would`).
Probe (always counted): mop runs, and the runs that ended with a failed walk or EA's shrug.

Swaps: `Terrain.PuddleInteraction.GetClosestPuddle` (no yield), `Terrain.Mopping.Run` (probe after the game's body).
Counters 5060-5072. Selftest `tools/selftest/mopclaim` (10 checks). Forced repro `mopclaim-force`: 4 household Sims,
EA's own autonomous mop queued for all four at once (`MopClaimCheck mop`), rounds with one and with three puddles, off
arm then on arm.

With `mopunreachable` on (its own mop loop and nearest-puddle search replace `Mopping.Run`, so the game's
`GetClosestPuddle` is not asked) the same rule is asked inside that loop (`McSkipMu` / `McTakenMu`): works with
mopunreachable, which skips a blocked puddle only after the walk. Holds are taken only for Sims the switches cover.

**Forced repro s702c** (2026-11-28, Deck, Sunset Valley new game, final build, the planned-on set in both arms; 4
household Sims, EA's autonomous mop queued for all four at once; rounds 1-2 one puddle, rounds 3-4 three puddles; the
camera on the room) [verified in the repro log]:

| arm | mop runs | ended with a failed walk or shrug | pick held by another mopping Sim | took another puddle | ended quietly, none left | holds | snaps, clips | errors |
|---|---|---|---|---|---|---|---|---|
| off | 16 | 9 | - (no holds off) | - | - | 0 | 0 | 0 |
| on (`mopclaim` + `mopclaimhh`) | 14 | 2 | 14 | 4 | 10 | 10 | 0 | 0 |

**PROVEN in the forced repro:** the walk-over-and-shrug ends fell from 9 of 16 to 2 of 14; the Sims that found their
puddle taken took another one (4) or stopped without a walk (10). The 2 left are runs that ended with EA's own failed
walk (not a held puddle). Two earlier runs of this repro showed the off-arm figure (10 of 16, 7 of 16) but 0 picks:
first the pick hook's type test was folded to false by the compiler, then the rule was not asked in mopunreachable's
loop; both are fixed in the build above. Not measured in a storm.

## 44. The bathroom as one system; family may use another fixture in a room with privacy (`familybath`, `familybathhh`, `familybathlog`; 2026-11-27, `post/familybath-1127`, built, `familybath` + `familybathhh` ON since the 2026-11-28 import (Rodney), `familybathlog` off, CHANGES AN EA RULE, storm A/B s703)

### 44.1 Review of the bathroom fixes (facilityplan, facilityquick, facilitychain, showerpeeplan, privacyroom, bathroomwait, lineswitch, standwaitlocked)

Measured (8 Sims, one bathroom, s691 / s693, `hhwait.py`): the toilet line costs 27 sim-min per Sim-day (p50 21, p90
36); a bath or shower holds the room's privacy for a mean of 51-76 sim-min, and for that time the toilet and the sink
are closed to everyone but toddlers and the bather's partner; an autonomous toilet clean takes a turn in the line.

1. **The room, not the fixture, is the unit EA locks.** Every fix so far works inside that rule: privacyroom stops
   autonomy from picking a fixture in the room, bathroomwait waits for the toilet's room to open, facilityplan counts
   every fixture of the room as taken until the privacy use ends. None of them can use the toilet during a bath.
   That is the largest remaining wait and is an EA rule, so it is a switch of its own: familybath (44.2).
2. **Cleaning takes a turn** while Sims queue: cleandefer (§45).
3. **Two "who is sent to which toilet" tables.** bathroomwait keeps its own claim list (30 sim-min) beside nextplan's
   claim table; a Sim sent by bathroomwait is not seen by nextplan's pick or by cleandefer until its action is queued.
   To do: bathroomwait's claim as an `HhHold` (§41). Not changed here (the queued action is seen by both a tick later).
4. **Order tests** in bathroomwait and fridgeline now use `HhDirected` (§41).
5. **Checked, no change:** privacyroom and familybath answer different questions (who is *in* the situation; who may
   *ignore* it) and do not overlap; lineswitch and facilitychain move only autonomous actions; standwaitlocked ends a
   wait at a room with privacy and opens nothing; none of them touches a door lock the player set (§41.3).
6. **Left alone on purpose:** shower and bath lengths, motive rates and autonomy weights (balance, not bugs).

### 44.2 familybath [verified, decompiled `GenericPrivacySituation`, `PrivacySituation`, `Toilet.ToiletSituation`, `Shower` / `Bathtub` privacy situations, `Sim.CanIgnoreNormalPrivacySituationsWith`, `CommonDoor`]

EA has two different things that keep a Sim out of a bathroom:

- **The door's lock**, set by the player on the door (`CommonDoor.tLock`: nobody, selected Sim, household, pets, owner
  list, VIP room), asked by the door itself (`CommonDoor.IsAllowedThrough`). **familybath never changes or bypasses
  it** (the player: "If its locked its manually locked, i think we shouldnt mess with that"). A Sim the door refuses
  waits or goes elsewhere exactly as in EA's game, and a room whose doors the player locked against a Sim is never
  granted (`HhDoorLockedAgainst`; selftest cases for both mechanisms).
- **The automatic privacy situation** a Sim gets while it showers, bathes or uses the toilet: a room restriction, a
  portal check for autonomous routes, and a shoo for Sims inside. Its one rule for exceptions is
  `OtherSimCanIgnorePrivacy`: toddlers and babies, and for these situations the Sim's romantic partner.

familybath adds one more exception to the second: a Sim of the **same household** that comes for a **different
fixture**: the toilet or the sink while someone showers or bathes, the sink while someone uses the toilet (its running
or next action targets that fixture in that room). It keeps a pass for 5 sim-min after its last such ask (it washes
its hands and walks out without being shooed), and the Sim it joined is accepted by the newcomer's own situation (a
toilet user does not shoo the bather out of the tub).

Never: guests, visitors, service Sims (not the household); either Sim Never Nude or Shy (EA's modesty traits); pets;
the same fixture; a second toilet user; WooHoo and every other privacy situation. Everything else is EA's: the Sims
walk in and use EA's animations, nothing is snapped, skipped or clipped, the privacy situation still runs for
everyone else, buffs and events are unchanged.

Scope: `familybath` = households the player does not control, `familybathhh` = the active household. It changes an EA
rule, so no other switch turns it on and it is in no proven set.

Works with: privacyroom (unchanged), bathroomwait (`FbOpenFor` with commit: a toilet in a room held only by a household
member's shower or bath counts as free, and the pushed Sim has its pass before the game's tests), facilityplan
(`FbOpenFor` estimate: such a toilet or sink is not counted as taken), cleandefer, nextplan.

Swap: `GenericPrivacySituation.OtherSimCanIgnorePrivacy` (EA's body folded in, no extra frame with the switches off).
Counters 5090-5099. Selftest `tools/selftest/familybath` (15 checks).

### 44.3 Storm A/B s703 (2026-11-27, Deck, Sunset Valley new game, 25 min, seed 156, the s691 / s693 household: 8 Sims, "Shotgun Style - 2br, 1ba", a group meal every 6 min; test build = the s693 base + §41 + §44 + §45) [verified in logs]

Arm a = the household fixes planned on (facilityplan, facilityquick, facilitychain, showerpeeplan, nextplan, fridgeline,
clipwait, all with hh; bathroomwait, privacyroom). Arm b = a plus `familybath familybathhh cleandefer cleandeferhh`.
Household waits from `hhwait.py` (HH=Northcott), 7.2 Sim-days each:

| | a (planned set) | b (+ familybath, cleandefer) |
|---|---|---|
| toilet line, sim-min per Sim-day (n, p50, p90) | 23.3 (6, 30.7, 41.9) | 17.7 (5, 22.7, 43.5) |
| shower / bath line, per Sim-day (n) | 5.9 (4) | 2.1 (3) |
| household members let into a room with privacy | 0 (would 18) | 11, all on screen |
| the joined Sim accepted by the newcomer's situation | 0 | 86 asks |
| "be shooed to the next room" lines | 16 | 6 |
| first-plan route fails at bathroom fixtures (household) | 34 | 31 |
| EA's rule kept: modest / not family / door locked by the player | 0 / 0 / 0 | 0 / 0 / 0 |
| snaps, clips | 0 | 0 |
| familybath errors, native exception lines | 0, 15 | 0, 16 |
| hitches >= 300 ms | 7 | 7 |
| all household waits, per Sim-day | 48.6 | 72.4 |

Reading: the mechanism works (11 household members used the toilet or the sink during a bath or shower, with EA's
animations, no shoo of the bather, no error) and the bathroom lines are lower, but **the line figures are not proof**:
the same configuration gave 7.9 to 38.0 sim-min per Sim-day of toilet line across s691a/b and s693a/b, so 23.3 vs 17.7
is inside the run-to-run spread (5-6 waits per arm). The total rose because the fridge line was 31.2 per Sim-day in b
against 4.8 in a (4.8 to 23.4 in the four earlier runs); nothing in these two fixes touches the fridge, but one run
cannot rule out an indirect effect (more Sims free at the same time). A third run of each arm would settle both.
A first attempt at arm b ran with the 8-Sim household unselected (the harness's household switch threw) and is not
counted; there the Northcotts, as an NPC household, were let in 7 times with 0 errors. No door on that lot is locked by
the player, so the door-lock rule is covered by the selftest only (not run in game).
The first test build, on the current upstream main, died at world load twice with the s693 asi (an access violation
at address 0, once with none of these switches on); the cause is not established (the combo build with the same hooks
loads). The storm therefore ran on the s693 base; the post branches are built and checked, not loaded in game.

## 46. Two Sims at one fridge, and a waiter at the fridge before a head still walking over (`fridgeshare`, `fridgesharehh`, `fridgesharelog`; 2026-11-27, `post/fridgeshare-1127`, built, `fridgeshare` + `fridgesharehh` ON since the 2026-11-28 import (Rodney; gain not proven, 0 errors in the A/B and the storm), `fridgesharelog` off, household and selected Sims never take the off-screen instant grab (import change: `!IsPlayerSim` at both `FfUnseen` sites), storm A/B s697)

Lead (s691b / s693b, 8-Sim "Pemberton Eight" in a 1-bath house, household fixes on): fridge waits 7-15 sim-min per
Sim-day, p50 10-14 sim-min and several 26-28 sim-min time-outs, for uses of about 2 sim-min. s693b `fridgeline: Leo
Northcott household: quiet soft fail (TimedOut, ObjectInUse), line Marco, users 0`: the head held the fridge 26 sim-min
without using it.

### 46.1 How the fridge serves [verified, decompiled `Fridge`, `SimQueue`, `Fridge_Have`, `Fridge_EatLeftovers`, `Fridge_CleanOutBadFood`, `ServingContainer`]
- `Fridge.RouteToOpen` asks `Fridge.Line` (`WaitForTurn`, `CutAheadOfLowerPrioritySims`, `kTimeToWaitInLine` 15) **before**
  the walk to `RoutingSlot_0`. A Sim that asks while the line is empty is `mQueue[0]` at once and keeps it through its whole
  walk; the head has no timeout and leaves only at `StandardExit` (`RemoveFromUseList` -> `RemoveFromQueue`) or its
  `Cleanup`'s `RemoveFromLine`. A Sim that asks later walks to its line spot 1.2-3 m away and looks at its place once a
  sim-minute. So a head that asked from across the house (5-8 m, an elder, stairs) holds the fridge for the walk while the
  Sim standing at the fridge waits.
- `Fridge_Have.Run` (Prepare, GetRandomSnack through `base.Run`) and `Fridge_EatLeftovers.Run` refuse with `RouteFailed`
  when `Target.InUse` after the walk: one user at a time, though the use itself is a 2 sim-min grab. `ServingContainer_CleanUp`
  puts leftovers away through the same line with no in-use test.
- `Fridge_CleanOutBadFood.Run` carries the trash bag to the can (`TrashPile.PutHeldTrashInCan`) **before** its
  `StandardExit`: it holds the fridge, its line and its impassable region (a 0.2 m strip from the slot to the fridge) for the
  whole walk to the can.
- `Fridge_Have`'s StandardExit frees the line at once; the 1-2.4 sim-min stand on the slot after it (§36.10 on the combo branch) is the start of
  the pushed follow-up, so the next Sim stands behind a Sim that no longer uses the fridge. No EA path keeps a cooking Sim in
  the line [inferred from §36.10 and the decompiled bodies]; the "head that cooks" case is this stand.

### 46.2 What is built (`FridgeShare.cs`, `FridgeShareCore.cs`)
With `fridgeshare` (NPCs) / `fridgesharehh` (household and selected Sims) on, `Fridge_Have` and `Fridge_EatLeftovers` run a
copy of EA's Run (through fridgeff's swaps; fridgeff's unseen grab decides first) whose only changes are the line, the spot
and the in-use test. Ingredients, the cooking process, skill, trait tips, "Has Made Food", commodity updates, EA's state
machine and animations and the pushed follow-up are EA's.
1. **Short uses overlap, two at most** (`Have` family, `EatLeftovers`, putting leftovers away). A long use (clean out bad
   food, anything else) never shares; a Sim never shares past Sims already in the line.
2. **Immersion decides the spot.** Off screen (camsafe's `CsDecide`, else fridgeff's tests: nobody sees the Sim, the fridge,
   the slot or the spot) the second Sim uses the fridge at once from a spot 0.85 m beside the slot (EA's own grab there). On
   screen it walks to that spot, turns to the fridge, waits there and steps onto the slot with a real walk once the user
   is done and the slot is clear: no line spot 1.2-3 m away, no 1 sim-min line check, no standing behind the post-use stand,
   nobody walks through a standing Sim, no snaps. The Sim on the slot that holds the line's turn goes before the Sim beside
   it (no two Sims wait for each other). A Sim whose walk to the slot ends short (somebody went first) waits beside it instead
   of failing. No spot beside the slot (walls, counters): the slot, with clipwait's grace rule.
3. **Head away gives way.** A waiter right behind the head that stands within 3.5 m of the slot, not walking, goes first
   when the head (our copy, walking to the fridge) is still farther than 1.5 m from the slot after the shared grace
   (`kClipGraceMinutes`, 2.5) and farther than the waiter: EA's own `mQueue` order is changed, the head keeps the next place,
   once per turn. A head the player ordered (not autonomous) keeps its turn.
4. **Clean-out releases** the fridge, its line and its impassable region with the bag in hand, before EA's walk to the can.
   A quick grab right behind a clean-out in the line goes first (EA's `mQueue` order, once per pair, never past a player's
   order; counter 5059): an ordering, not an autonomy weight.
6. **Only under contention.** The copy runs for every in-scope use but differs from EA's body only when another Sim uses or
   waits for the fridge. A Sim with the turn and nobody at the fridge walks to the slot as EA does: a Sim that only stands
   near the slot is EA's walk's job (it asks the stander to move); a failed step-in with no user ends as EA's failed walk.
   (s697b without this held the turn beside the slot for 15 sim-min behind standers: 14 time-outs, fixed in fr698d.)
5. Our wait after the walk keeps EA's 15 sim-min time-out; fridgeline's quiet fail applies to it (no balloon with
   `fridgeline(hh)` on).

**Works with**: fridgeff (decides first), fridgeline (its quiet fail and retry stay inside EA's `WaitForTurn`, still called),
nextplan (`NpPick`: a claimed fridge with room for a second short use keeps EA's pick factor; one claim registry), facilityplan
(`FpBusy` asks `FrsRoom` for the fridge: one capacity answer for nextplan, facilityplan and fridgeshare, no third tracker),
clipwait (no-spot fallback), camsafe (at once vs beside), servingshare (platters only), privacyroom / bathroomwait / doorseat
/ seatreach / sinkfree (no overlap: other objects). No double handling: rule 3 moves only heads in our copy (EA's own fridge
actions at the head are left to linestale where built).

**The shared helpers (§41, since the stack on `post/holistic-1127`)**: a Sim let in to share is an `HhHold` in nextplan's
claim table under the fridge's share key (`FridgeShareCore.ShareKey`, the bitwise not of the fridge's id, so nextplan's own
claim on the fridge is untouched), for EA's line time-out (15 sim-min); `sFrsPending` is only the Sim-to-fridge index of
those holds, and it is dropped at the Sim's entry or end. A let-in whose hold ran out (a reset Sim, one that never reached
the fridge) no longer counts as a second user, where before it held that fridge's second place for the session. A full
claim table lets nobody in (EA's line). The head that keeps its turn is asked with `HhDirected` (the one order test) and
`HhSharedCore.Scope` (a head the switches leave to EA, or a non-human one, is exempt); the head's grace is `HhGraceMin`.

Not built: **fetch for two** (one Sim takes two servings and hands one over). EA has no food hand-over between two Sims (the
only "Hand Over Snack" is the imaginary friend's social); the waiter is inside its own `WaitForTurn` loop and the item would
appear in its hand with no animation, which breaks the immersion rule; with rule 2 the waiter already reaches the fridge in
the same minute, so at most one 2 sim-min grab is left to gain.

Counters 5040-5059 (`kCounterSlots` 5060): uses / shared at once / beside / heads gave way / would give way / would share /
exempt / no spot beside / waited at the fridge / timed out / clean-outs released / errors / overlapping uses / stepped in /
capped / kept for a player's order / shared from the line / dish wait / gave way then waited / quick grab before a clean-out. Check `FridgeShareCheck
run|result`, repro `fridgeshare-check`, selftest `tools/selftest/fridgeshare` (52). Swaps: `Fridge_CleanOutBadFood.Run` (new);
rides `Fridge_Have.Run` / `Fridge_EatLeftovers.Run` (FridgeFf.cs) and `SimQueue.WaitForExitReasonOnSim` (LineSwitch.cs).

### 46.3 Limits [inferred unless marked]
- The at-once grab beside the slot plays EA's fridge clip 0.85 m off its slot (the door opens, the hand reaches past the
  door edge); it is used only off screen.
- Rule 3 sees a head only through the waiters' 1 sim-min check: a give-way comes 2.5-3.5 sim-min after the head's turn.
- The given-way head's walk was planned to the slot; it waits in EA's obstacle stand near the slot until the waiter is done,
  or beside the slot when that walk fails.

### 46.4 Storm A/B s697 (Deck, Sunset Valley new game, seed 156, 25 min storm, s693 setup + a fridge rush every 4 min)
Arms: a = planned household fixes + sinkfree(hh); b = a + fridgeshare(hh) (build before the stander fix); d (fr698d) = b
with the stander fix and clean-out ordering. Household fridge waits from `hhwait.py` (linewait), 7.1-7.2 Sim-days each.

| arm | fridge waits | sim-min | per Sim-day | p50 / p90 | line time-outs | fridgeshare |
|---|---|---|---|---|---|---|
| a | 13 | 139.6 | 19.4 | 8.5 / 15.7 | 0 | off: would share 6, would give way 1 |
| b | 21 | 210.3 | 29.6 | 7.2 / 20.5 | 3 (+14 after the walk) | uses 92, beside 12, stepped in 18, gave way 2, timed out 14 |
| d | 11 | 122.7 | 17.0 | 11.7 / 17.6 | 0 | uses 88, beside 7, stepped in 8, waited 4, timed out 0, clean-outs released 4, kept for a player's order 1 |

- b found the stander bug (§46.2 item 6): every post-walk time-out had `users 0`, and each held the line so the Sims behind
  it timed out too. d has none.
- d vs a: -12 % fridge sim-min per Sim-day, no time-outs; within one-run noise, so **not proven** as a gain, proven safe
  (errors 0 in all arms, Bin pair restored in all arms).
- Overlapping uses 0 in every arm: the kitchen was on screen, so every share was the beside-then-step-in form and the
  at-once grab never ran. On-screen snaps 0 and on-screen clips 0 from fridgeshare (it has neither); clipwait's own
  walk-throughs a 16 / b 11 / d 13 (all objects, its own rule).
- The forced repro is the rush (Leo, Hana and Freya sent together every 4 min, player orders): their turns were kept
  (player orders are never moved).

## 47. Sweep5 imports (2026-11-28, `bugfix/dalexlol-sweep5-on-1128`, 14 public PRs by Dalexlol) and the household seat snap rule

Imported with Rodney's OK to switch the main switches ON: #481 gohomespot2, #668 standwaitlocked + standwaitlockedhh, #670 caspropagateoutfits / caspropagateextra / casdefaultskin / elevatorlightrig / optionsnoopapply, #674 barcloseorphan / venueintensity, #675 picnicexit / poolfailmemo / trashoutsidefallback / shuffleboardnpccap / paparazzicooldown / dishpilecap / npcstallend / objfailmemo / socialunlinkend / perfjobmissedlistener / owelevidle / streetparkinglisten (counters moved to 1926-1940), #676 fglnonescan + followerlasttry (followerlasttry for every follower, household and selected included: Rodney 2026-11-28), #677 [SwarmGuard] Enabled=1 Repair=0, #683 PlayerFirst bound, #714 slotretry, #718 DoorGen Service hooks and op 42, #737 stairflow, #749 skateloop, #774 cleandefer + cleandeferhh.
Held OFF: fglnnearspot (#676; the pure check has no in-game verdict; NPC-only exemption kept, Rodney decides), reachcache / reachcachehh / reachcachelog (#747; 3 of 9 launches crashed in the contributor runs), stairflowhh and stairtimelog (#737), castintreset and casoccultlog (#670), slotretrylog, cleandeferlog.
**seatsnaphh (new, ON, Rodney 2026-11-28):** seatreach's snap onto a seat slot for a household, selected or unknown-scope Sim runs only when nobody can see the Sim at BOTH points: where it stands and the seat slot (camsafe's household test: not the selected Sim, off screen, away from the camera). Either point seen: no teleport, the game's own walk. NPCs are unchanged (snap faded when seen). Pure rule `DoorSeatCore.HhSnapOk`, selftest `tools/selftest/doorseat` covers the four visibility combinations; hook `SrHhSnapOk` in DoorSeat.cs, called from blockeduse's snap step. Counters: none (a `seatreach:` log line per decision).

## 48. Rodney's 2026-11-29 decisions: imported Dalexlol fixes ON (`feature/dalexlol-on-1129`)

ON by default since this merge (Instantiator.cs and the tuning XML of build-fixes.ts; logs stay off):
- #659 + #713: `woohoosnap`, `pairsnap`, **`woohoosnaphh`, `pairsnaphh`**. The household switches are an explicit
  exception to the household rule, for these two switches only (Rodney 2026-11-29): the snap is a backup that acts only
  after EA's own route has failed, so a household WooHoo or paired social goes on instead of ending.
- #711: `queuewake`.
- #712 + #785: `partnerpull`, on top of the #785 import (a pull is kept when the partner, or the Sim linked to the
  partner's head, is a household, selected or unknown-scope Sim; counter 4586). `partnerpullhh` stays off.
- #729: `standwaitsocial` and its dependency `standwaitfix` (the passes are standwaitfix's plans).
  `standwaitsocialhh` stays off: the code does not need it.
- #741: `privacyroom`, `bathroomwait`.
- #752: `nextplan`, `nextplanhh`, and the #743 facility planner `facilityplan` + `facilityplanhh` (nextplan's claims and
  the planner share the pick hook; bathroomwait uses the planner only with both on). `facilityquick`, `facilitychain`,
  `showerpeeplan`, `showerdirty` and their household switches stay off.

Static checks [verified]: every dependency is in master (#743 imported 2026-11-27, #785 imported on
`import/dalexlol-785-1129`); no switch reads another's state except standwaitsocial -> standwaitfix and
bathroomwait -> facilityplan(hh); no new counter slots (#785 uses 4586 in its own 4582-4589 block);
`fix-repro-check.ts` ok (1198 switches), `proven-fixes.ts --self-check` ok.

Runs [verified], queue `dalexlol-on-correct-1129` (ts3fixes + ts3agent `dalexlol-on-1129` on the sweep5-1128 native
set, release defaults): `bp-dalexlol-on-bundle` PASS (Baseline-BP 10 min natural play, the 14 switches read back on,
0 script errors, no crash; bathroomwait and privacyroom acted); `sv-dalexlol-on-repros` PASS (Baseline-SV-Spring:
woohoosnap-force snaps at a bed 1 and a shower 2, Beds.WooHoo runs; pairsnap-force placed 2 by snap;
pairsnapjig-force walk through objects 1 and Pillow Fighting runs; errors 0 in every check, 0 script errors).
Results: `docs/data/results/2026-11-29-queue-dalexlol-on-correct-1129.md`.

## 49. A lane wait with no waiting spot fails the whole route (`lanewaitspot`, `lanewaitspothh`; 2026-11-29, `post/lanewaitspot-1129`, built, `lanewaitspot` ON since the 2026-12-03 import, `lanewaitspothh` off)

Found while chasing the off-arm drops of the docs/871 stair trials: (a) a Sim in Wagner's Repose's small landings whose
Go Here was dropped while the one-direction lane was held, and (b) the basement object case, where 7 of 20 up-walks were
dropped with `FailedBecauseNoDestinationSpecified`. Both are the same EA bug.

### 49.1 The bug [verified, decompiled + logs]

- `PortalAction.PerformAction`: when every lane is refused (another Sim holds the lane from the other end), the route is
  interrupted with `PortalComponent.WaitForLaneAndPlantToItRouteInterruptCallback` (elevator doors go another way).
- For every portal but elevator doors the callback queues two route actions:
  1. a `BasicFollowRouteAction` on `PlanToPointRadialRange(null, Sim position, 0.75 m, 3 m, cone away from the portal,
     45 degrees, PreferNearestToRouteDestination, NoPreference, Sim's lot, { Sim's room })`, the walk to a waiting spot;
  2. `AcquireLaneRouteAction`, which asks for the lane every quarter sim-minute for up to 20 sim-minutes.
- The callback never checks the plan in 1. In a room with no free floor 0.75-3 m away in that cone (a small dead-end
  landing, a basement corner next to the stairs) the plan fails with `FailedBecauseNoDestinationSpecified` (candidates
  0/0/0), the walk returns Terminate, `RoutingComponent`'s action loop clears every action and the route fails. The
  order (a player's Go Here too) is dropped while the lane is only busy, and the wait in 2 is never reached; so the Sim
  does not try again when the lane frees up.
- Elevator doors queue 2 alone: the game already has a "wait where you stand" path.
- Logs: in s713 (Wagner's Repose) every one of the 14 Go Here route failures, and in s715 every one of the 7 basement
  object drops, is this plan: `gohere plan: attempt 2, Plan async FailedBecauseNoDestinationSpecified, candidates 0/0/0`
  some 30 ms after a successful attempt 1, with the logged goal equal to the Sim's own position (the radial centre). It is
  not a goal slot, not a destination cleared on route fail and not a portal reservation.

### 49.2 What is built (`LaneWaitSpot.cs`, `LaneWaitSpotCore.cs`)

- After the game's own callback (ShareLanes.cs's `WaitHook`, the one patch on that method), when the waiting-spot walk it
  queued has a failed plan, that walk is taken out of the route's action list. The Sim waits for the lane where it stands
  (the elevator path) and the order goes on when the lane is given, or fails after the game's own 20 sim-minutes.
- Nothing is redirected and nobody is moved: no snap, no clip. A walk whose plan worked is never touched.
- Works with: `sharelanes` / `sharelaneshh` share the lane, so the callback is never reached for Sims they cover; this
  fix only acts where they did not (switch off, exempt Sim, a lane held by an exempt Sim, another portal kind). The lane
  wait timing of `lanewaitlog` (4370-4374) counts these waits too; with `lanewaitlog` on each act is one `lanewaitspot:`
  line. A Sim coming off the portal next to a Sim waiting at the lane end is let through by EA's
  `HandleIntersectionsAtDestination` (and `simpass` / `clipwait` where on).
- Scope: Sims the player does not control; household and selected Sims need `lanewaitspothh`. Off = compare mode.
- Counters 5110-5116 (`fixes-5110`, block 5110-5119; the contributor range is full): failed waiting-spot walks / waited in
  place (on) / would (off) / exempt / of the waits in place: got the lane / gave up / errors. Check: the
  `ShareLanesCheck result` line ends with them. Rule: `LaneWaitSpotCore.Decide`, `tools/selftest/lanewaitspot`.

### 49.3 A/B s716 (Deck, Sunset Valley new game, ts3native ci-46094846892, household Sims, autonomy off)

`stair_trial` (docs/871, agent step on `post/stairstack-1128`). Only log switches early; every arm sets all portal
switches. D = upstream defaults (`sharelanes`, `standwaitfix`, `standwaitlocked` + `standwaitlockedhh` on; `sharelaneshh`,
`simpass(hh)`, `angleentry(hh)`, `standwaitfixhh`, `clipwait(hh)` off). Dfix = D + `lanewaitspot` + `lanewaitspothh`.
Dshh = D + `sharelaneshh`. FULL = the planned-on portal set (all twelve on).

| Case | Arm | Runs | Arrived | Dropped | Reversals | Stand-waits (total) | lanewaitspot |
|---|---|---|---|---|---|---|---|
| Basement object (one Sim down to the bookshelf, one up) | D | 20 | 11 | 9 | 5 | 20 (51.4 s) | would 4 |
| | Dfix | 20 | 20 | 0 | 0 | 20 (79.8 s) | waited in place 10, got the lane 10, gave up 0 |
| | Dshh | 20 | 20 | 0 | 0 | 20 (28.7 s) | not reached |
| Wagner's Repose 4 Sims | D | 40 | 39 | 1 | 0 | 30 (75.9 s) | would 1 |
| | Dfix | 40 | 40 | 0 | 0 | 32 (72.1 s) | waited in place 1, got the lane 1 |
| | Dshh | 40 | 40 | 0 | 0 | 16 (22.9 s) | not reached |
| | FULL | 40 | 40 | 0 | 0 | 10 (16.9 s) | not reached |
| | FULL + fix | 40 | 40 | 0 | 0 | 10 (12.6 s) | not reached |
| Wagner's Repose up+down | D | 20 | 20 | 0 | 0 | 7 (12.4 s) | - |
| | Dfix | 20 | 20 | 0 | 0 | 4 (6.6 s) | - |
| Wagner's Repose 4 Sims, second set (same session, 2 x 40 runs per arm, D and Dfix alternating) | D | 80 | 79 | 1 | 0 | 36 (83.1 s) + 34 (69.4 s) | would +1 in the batch that dropped |
| | Dfix | 80 | 80 | 0 | 0 | 31 (57.0 s) + 43 (118.9 s) | waited in place 1 (last batch) |

Wagner's Repose 4 Sims over all three sets: D 2 of 120 dropped, Dfix 0 of 120; errors 0. After the run the game was closed and the Bin pair restored by hand;
it matched the s612 baseline again.

- The basement D arm also had 5 drops of the Sim walking down and 5 level reversals (-1>0>-1) of the Sim walking up, in
  the trials between the up-walk drops. Logged: the down-walker standing at the flight's top end is pushed by the Sim
  coming up (`PushSimsAtPortalDestRouteInterruptCallback` -> `BePushed`), and `BePushed` finds no spot either
  (`FailedBecauseNoDestinationSpecified` in a loop, `ufloop` restarts). [inferred] Those follow from the state the failed
  up-walk of the trial before left (who stands where when the next trial starts); with the fix none of them happened.
- With the fix the Sim waits out the lane (the basement up-walk took 12-13 sim-min instead of 7-8: EA's one-direction
  lane rule), so stand-wait time can rise; `sharelaneshh` removes the wait itself and is the switch that ends the drops
  in the upstream defaults (the planned-on set has it). On-screen snaps 0 and clips 0 by the fix in every arm; `simpass`
  portal walk-throughs 8 per FULL batch, `clipwait` walk-throughs 0; errors 0.
- The rebuilt basement's 2nd flight sits 1 m further +x than s715's; flight 1, the one the object case uses, is the same.

## 50. Several Sims go in and come out of one rabbit hole door at once (`rhexitshare`, `rhexitsharehh`; 2026-11-30, `post/rhexitshare-1130`, built, `rhexitshare` ON since the 2026-12-03 import (`rhexitsharehh` off), forced repro run s734: off BROKEN / on FIXED, errors 0, §50.5)

A player's wish: several Sims ordered into one rabbit hole (a store, City Hall) go in and come out together through
the same door, not one at a time, and not through more doors. Clipping at the door is fine. Source `RhExitShare.cs`,
rules `RhExitShareCore.cs`, counters 5128-5139 (`kCounterSlots` 5140), check `RhExitShareCheck`, selftest
`tools/selftest/rhexitshare`, repro `rhexitshare-force`.

### 50.1 What serialises a rabbit hole [verified, decompiled `Sims3.Gameplay.Abstracts.RabbitHole`]

| Step | Where | One at a time because | Our switch |
|---|---|---|---|
| In: the walk to the door | `AnimateEnterRabbitHole` -> `WaitForEnterSlot` | one Sim holds an enter slot (`ReservedEnterSlotsPerPerson`) for its whole walk to it; the others sleep 10 ticks a round | `rhshare` (NPCs, ON) / `rhsharehh` (household, off): §14 |
| In: at the door | the Sim's route to the slot | the Sim ahead stands on the slot with its dynamic footprint until it fades out; the next one stand-and-waits a few seconds | `simpass` / `clipwait` (§8, §9) |
| In: door, walk-in | `AnimateDoorOpen` / `AnimateDoorClose`, `PlayWalkOutAnimation` | nothing: the door keeps an open count per door (`mDoorOpenCounts`), so two Sims at one door are the game's own case | - |
| Out: NPC pacing | `AnimateExitRabbitHole` | one NPC per `kNpcExitFreq` (15 sim-min); `CanSimSkipExitWait` = selectable Sims skip it | `crowdport` burst (ON), `rhexitunseen` (§19, docs/613) |
| Out: the exit slot | `GetExitSlot(bool isMounted)` | a slot stays in `ReservedExitSlots` from the ask until the Sim has faded in on it, the door opened, the walk-out animation played and the door closed (the caller's `finally`); with every exit slot held the next Sim, household too, sleeps 30 ticks a round; after 15 sim-min the game clears all reservations | **new: `rhexitshare` / `rhexitsharehh`** |

Rabbit holes are not `PortalComponent` lanes: `sharelanes`, `lineswitch` and `lanewaitspot` never see them; the
enter slot is objshare's hook, and nothing touched the exit slot before. EA design (a deliberate reservation), not a bug.

### 50.2 What is built

- Swap of `RabbitHole.GetExitSlot` (yields, stub `SlotOrig`; the only caller is `AnimateExitRabbitHole`, after the NPC
  pacing). A free exit slot: the game's pick, unchanged. Every exit slot held and the Sim in scope: the Sim takes the held
  slot whose last Sim was given it longest ago, as soon as `kRhExitGap` sim-minutes (default 1, 0-5) have passed since
  then. The slot gets one more `ReservedExitSlots` entry, so each Sim's `finally` removes one and Sims out of scope still
  see the slot held until the last sharer has come out. A slot that comes free during the gap, or 15 sim-minutes of
  waiting (the game's own age), hands the Sim back to the game's code. The fade-in, door, walk-out animation, posture
  and events are the game's: the next Sim fades in on the slot while the one before walks out (a small crowd leaving
  through one door, clipping at the door, no two Sims playing the same frames on one spot).
- Scope: `rhexitshare` = Sims the player does not control; `rhexitsharehh` = household and selected Sims too. The Sim is
  the one whose task runs the exit (unknown = the game's wait). Mounted exits, horses, riders, carriers and toddlers keep
  the game's wait. Nothing is bypassed: the Sim is already inside, so a locked door or rabbit hole never comes into it,
  and no order is redirected.
- Counters (counted with the switches off): 5128 exits asked, 5129 every exit slot held, 5130 / 5131 the game's exit
  slot waits / tenths of sim-min, 5139 the longest, 5132 shared a held slot, 5133 tenths in our gap wait, 5134 would
  (off), 5135 exempt, 5136 horse / rider / carrier / toddler / mounted / unknown, 5137 back to the game's code, 5138
  errors. With `linewaitlog` on, one `rhexitshare:` line per shared exit. `RhExitShareCheck run|result|lot|count`.

### 50.3 Limits [inferred unless marked]

- A Sim that leaves on another Sim's task (a leader taking followers out) is judged by the task's Sim.
- The holder of a slot is not asked: coming out is no route (`SetPosition`, fade, solo animation, dynamic footprint
  off until after it), so a holder's result is not changed by a sharer behind it.
- Going in for household Sims needs `rhsharehh` (§14, off by default); the forced repro turns it on with the exit pair.

### 50.4 Checks and forced repro

- `node tools/selftest/rhexitshare/run.ts`: 19 checks. `build-fixes.ts` builds; `swap-stack-audit` has the new row.
- Repro `rhexitshare-force` (Sunset Valley new game): six household young adults 12 m before City Hall's doors, all
  ordered Tour City Hall at once, then all cancelled at once; off arm (`rhsharehh`, `rhexitshare`, `rhexitsharehh` off),
  then on. Entry and exit times are the repro's `until met after N s` lines.

### 50.5 Run in the game (2026-11-30, Deck, Sunset Valley new game, runner s734, combo `combo/rhexitshare-1130`) [verified]

`rhexitshare-force`, one load, off arm then on arm; PASS, verdict off `BROKEN` / on `FIXED`, controls ok, errors 0,
no new script error. City Hall has 3 exit slots. Times are real seconds at speed x1 (1 s polls) and the sim clock.

| | off | on (`rhsharehh rhexitshare rhexitsharehh`) |
|---|---|---|
| In: all six inside | 24 s, 19 sim-min; door (enter slot) waits 4, 9.6 sim-min | 25 s, 19.9 sim-min; 4 walked to a held slot, door waits 0.0 sim-min |
| Out: all six out, no exit slot held | 7 s, 5.9 sim-min; the game's exit slot waits 3, 7.5 sim-min, longest 2.5 | 5 s, 4.2 sim-min; 3 shared a held exit slot (`rhexitshare: Eve Rabbit household comes out of CityHall by exit slot ... another Sim still uses, waited 0.9 sim-min`), gap waits 3.0 sim-min |

- Going in, rhsharehh removes the door wait, but the time until all six are inside stays the same: from 12 m away
  the walk and the stand at the door (the Sim ahead stands on the slot until it fades out) set it, not the reservation.
- Coming out, no Sim waits for a free slot any more; with 3 exit slots the gain is small (2 s). At a rabbit hole
  with one exit slot the off arm would serialise all six (about 2.5 sim-min each, inferred from the longest wait).
## 51. The shoo before a toilet, shower or bath waits 7 sim-min for a room that is already empty (`privacyshoo`, `privacyshoohh`, `privacyshoolog`)

Branch `post/privacyshoo-1129`, ts3fixes `PrivacyShoo.cs` + `PrivacyShooCore.cs`, all three switches **off** by default.

**EA's room clearing** [verified, decompiled `GenericPrivacySituation.ClearRoom.Init`, Steam 1.67]. When a Sim starts a
toilet, shower or bath with privacy, the situation's first state clears the room on that Sim's script thread. Each round
(up to `kMaxShooAttempts` = 3) it lists the other Sims in the room that may not stay (toddlers and carried Sims may), plays
the shoo, pushes `BeShooedToNextRoom` (priority Privacy, a route 1.5 to 5 m past a door of the room) with an exit callback,
and waits up to `kWaitBetweenShooAttempts` = 7 sim-min. The callback takes a Sim off the list when its pushed interaction
ends; when the list is empty it sets the `StageComplete` exit reason, which ends the wait. After 3 rounds with someone
still listed the state is `FailedToShoo`: an angry reaction, and the toilet or shower is cancelled.

**The bug.** Two kinds of listed Sims get no push and so no callback: a Sim whose running interaction aims at a spot
outside the room (it is heading out), and a Sim that still holds a `BeShooedToNextRoom` for this room from an earlier
round. Both stay on the list until the wait times out. One Sim leaving the bathroom as the next one walks in costs the
newcomer the full 7 sim-min, standing at the toilet with an empty room; a slow shoo route costs a second round of 7.

**The fix.** While `ClearRoom.Init` runs, an alarm every 0.25 sim-min reads the round's list and EA's
`mWaitingForShooedSimsToLeave` flag. During a wait, once no listed Sim is in the shooer's room on the shooer's lot, it sets
`StageComplete` on the shooer, the exit reason EA's own callback sets. EA's next round then finds nobody to shoo and goes
to `Undisturbed`, the result it reached 7 sim-min later. Nobody is moved, pushed or cancelled; Sims still in the room keep
EA's rounds and timeout. Scope (docs/289): `privacyshoo` ends the wait of a shooer the player does not control,
`privacyshoohh` adds household and selected shooers (`HouseholdExempt`).

**Log.** `privacyshoolog` (switch on or off) writes one `privacyshoo:` line per room clearing: the shooer, rounds,
sim-min until the outcome state, sim-min the room was clear while the wait still ran (with the fix off: EA's waste), waits
ended by the fix, and the first list with what each Sim was doing. Two waits less than one tick apart count as one round
(log only).

**Not done.** Sims walking into a bathroom whose toilet another Sim is walking to: the privacy situation starts only when
that Sim reaches the object, so there is nothing to lock before then. The `list:` field (what the shooed Sims were doing)
shows how often that happens, before a fix is written.

Checks: `node tools/selftest/privacyshoo/run.ts` (the watch: waste measured with the fix off, one end per wait, a new round
detected when EA consumes our `StageComplete`, a returning Sim resets the clear time, scope). In game: pending, party A/B
on Baseline-BP (`party-small-house-normal`), `privacyshoolog` on in both arms.
