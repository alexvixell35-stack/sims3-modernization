# 812. Unseen NPCs' plans that fail on a lot (not on a trip): five interactions, `unseenlotobj`, boatroutenull sites

2026-12-12, branch `fix/unseenlotfail-1212` (from test/combo-1211j 82f7116fd). Source: the last 60 soak runs
(`phase-*/ts3native-full.log`, `routefail job:` lines with the seen tag), decompiled Sims3GameplaySystems / Objects.
§2 and §4 built from code, default off, **not yet run in game**. Managed only (ts3fixes); no native change.

## 1. The five interactions [measured: 60 runs; causes verified in decompiled code unless marked]

| Interaction > target | failed plans | result | plan time, total | per follower (max) | real cost |
|---|---|---|---|---|---|
| ServingContainerGroup_GrabAServing > Plate (BowlL) | 430 (424 unseen) | 16, 415 of them `cut (UnseenFallback)` at 150-220 ms | 85 s | 17 (7 in one run), 149 Sims | **yes**: 2-3 cut plans per attempt, NPC never eats |
| PetStartle > Lot / WorldLot | 368 unseen | 10 (289), 16 (47), 18 (32) | 0.6 s | 9 | no |
| EmptyTrash > TrashcanIndoorModernHouseboat | 197 unseen | 10 (193) | 0.8 s | 112, 75 (2 Sims) | stuck Sim, not the plan (§3) |
| GoToVirtualHomeInternal > Lot | 221 unseen | 10 (192), 16 (29, cut at 200 ms) | 3.4 s | 8, 200 Sims | no (EA fades the Sim) |
| GetMailEx > Mailbox | 130 unseen | 10 (125) | 1.1 s | 71, 54 (the same 2 Sims) | stuck Sim, not the plan (§3) |

**GrabAServing.** `ServingContainerGroup.RunBodyForGrabAServing`: with a `SimLine` (buffets) it plans
`PlanToPointRadialRange(Target.Position, CarryRouteToObjectRadius, 2 m)` and calls `DoRoute` **without reading the
result**, waits its turn, then plans again to the surface slot (`SurfaceSlot.RouteToSurfaceSlot`). For an unseen NPC each
of those plans is marked by phase A (docs/202 §3.1) and cut at the unseen deadline: the log shows per attempt one cut line
route, RouteBackoff's same-request retry cut again (`routefail retry ... request same, backoff level 1, failed`), then the
slot route cut. The cut answer is "no path"; the unseen fallback's recovery (docs/202 §3.10, `unseenfbghost` on by default)
was built for trips: the far tier holds the Sim (16 sim-min, `hold: ... [ServingContainerGroup_GrabAServing] start`) and
places it at a hand-off point 8-15 m before the goal on outdoor ground or at the lot's entry point, i.e. away from the
buffet; the plain teleport refuses an object position (`IsPointRoutable` false inside a footprint). The goal is reachable
in most cases [inferred: 0 door asks, the lot is the Sim's own, docs/652 §4's 0404 retries with a 500 ms deadline succeeded
29 of 30], the plan is just longer than the unseen deadline on resort and party lots. `objfailmemo` (per Sim and object,
2 attempts in 2 sim-h) logged no block for it: buffets hold several Plate servings and attempts are spread out.
Cost: ~600 ms of route worker time per attempt, the Sim's task waits on it, a hold, and no meal.

**PetStartle.** Lightning (`SeasonsManager`, `MeteorShower`, `Terrain`: `PetStartleBehavior.CheckForStartle(lot,
StartleType.Lightning)`) passes the **lot** as the startling object; a coward/panic startle then plans its flee ring
5-15 m round `Lot.Position` in a 90 degree cone toward the pet (`Sim.PetStartle.Run`), which is the lot's origin (the world
origin for WorldLot), so the ring usually has no destination (10). EA bug of intent (flee from a point that is not the
strike), but the plan costs ~0-2 ms, `PetStartle.Run` returns true either way, EA's cooldown bounds it (no retry loop) and
the pet is unseen. Not fixed: a fix would add a flee walk nobody sees. The PortalLocked (18) part is `petstartleskip`'s
(docs/656 §8.1).

**GoToVirtualHomeInternal.** `Run` plans `RouteToLot(VirtualLotHome)` (or `RouteInsideShell`); on failure EA fades the
Sim out and destroys it (`FadeOut(yield, destroyObject: true)`), its intended end for a Sim that cannot get home. 192 of the
221 fail in 0 ms (no destination for that lot, docs/783 §2 has the `vhomenodest:` diagnostic); 29 are 200 ms cuts
(~0.1 s per run). No stuck Sim and no retry: the Sim is gone. Skipping the walk would keep the Sim alive instead of
destroying it (more Sims to simulate), so EA's outcome stays; `vhomefadewalk` (docs/783) covers the seen case.

**EmptyTrash and GetMailEx: one stranded houseboat household.** 183 + 129 of the 327 lines are two followers of the Dregg
household on the *Atlantis* houseboat (Isla Paradiso). Every plan of theirs fails with 10 in 0 ms, whatever the target
(`EmptyTrash`, `GetMailEx`, `SocialInteractionA/B` > Sim; `FollowerMeetUpAtPoint` 16), while `unstuck: npc Cara Dregg at
230.5,39.4,2059.5 (... last FailedBecauseNoDestinationSpecified): kept, it can walk 3 m away` and `owidlehome: Cara Dregg,
idle at home on Atlantis room 3` repeat. The plans cost nothing (0-2 ms); the Sim is stuck at home for the whole run, and
autonomy re-picks the next object every so often (spread out: `objfailmemo`'s 2-in-2-sim-h window never fills). Why every
goal of a Sim on that houseboat has no destination is not in the logs [open]: the houseboat's state (docked or not), the
lot's routing and the object positions against the hidden lot and the display position are not printed. Lead in §3.

## 2. `unseenlotobj` (slots 9640-9650, built, default off, NOT RUN)

Switch `unseenlotobj`, tuning `kUnseenLotObj` (default False; armed only when True at load, from `ApplyTuned`). Code
`mods/ts3fixes/src/UnseenLotObj.cs`, rules `UnseenLotObjCore.cs`, room walk `HiddenRoom.cs HrWalkTo` (HrWalkOut is now
`HrWalkTo` with the outside test; same answers). No swap of its own: `UfPlanBody`'s cut branch (`UnseenFallback.cs`) asks
`UloPlace` before `UfCutRecover`.

**Rule.** At a cut of an own-task `Route.Plan` (kind 0) of an NPC nobody can see (`UfWhy` 0, `TownieUnseen`), when the
running interaction's target is a plain object (not a Sim, Terrain or Lot) on the lot the Sim stands on, the plan's goal
lies within 3 m of it and the Sim stands 3 m or more from the goal: EA's `GlobalFunctions.FindGoodLocationNearbyOnLevel(sim,
object level, Routable | TemporaryPlacement)` from the object's position gives a spot; the spot must be on the lot, within
3 m of the object, in the object's room (or outside when the object is), not a tomb or hidden room, not a pool, not under
another Sim, out of view, and reachable from the Sim's room on his own door rights: the room walk `HrWalkTo` with EA's
`IsAllowedThrough(from, to, sim)` (player locks, hidden rooms, one-way doors) forward from his room, or backward from the
spot's room out when he stands outside; outside to outside, any outdoor gate (a door with outside rooms on both sides) that
refuses him closes it. Indoors while the lot has a privacy situation (`Lot.HasPrivacySituation`) is refused. The case is
asked again right before the move. Then `PlaceSim` there (dynamic footprint off, the shortcut log line, `UfTpNote` so the
load cleanup knows the spot) and the same route is planned once more with the unseen mark (`PlanBackoff`), as `UfTeleport`
does; EA's interaction goes on with that answer (the buffet: the line route succeeds from 1-3 m, `WaitForTurn`, a short slot
route). Anything refused: the unseen fallback's recovery runs as before.

**Never:** household, selected or unknown-scope Sims (`IsPlayerSim` first), pets and Sims carrying a child, the active
household's lot, a lot or spot in view (`UfLotSeen`, `UfGoalUnseen`), a moving houseboat, an apartment shell, a goal away
from the object (another errand), a Sim already near it. Loop guard: one placement per Sim per 10 sim-min; a spot search
next to an object that found nothing is not repeated for 60 sim-min (EA's placement search is a native search on the sim
thread). These are the approved unseen-NPC skip-walk (2026-12-11: "may arrive at an off-screen destination ... after one
failed plan"); no walk is shortened in view and no lock or privacy is passed.

**Works with.** `unseenfbghost` / `unseenfbteleport`: asked after it (a refused case keeps their path). `objfailmemo`: a
placed Sim's plan succeeds, so nothing is recorded; a refused one fails as before and is recorded as before.
`unseenskipwalk`: trips only (targets are lots), never the same case. `strandrefail` (`SrfPlan`) runs only on uncut plans.

**Results differ from EA**: an unseen NPC's buffet or other on-lot object errand completes where EA's plan (under our
deadline) failed; the walk across the lot is skipped.

Counters (`kSlot` 9640): 9640 cases, 9641 placed, 9642 plan from the spot succeeded, 9643 failed, 9644 refused as seen
(the Sim, its lot or the spot; pets and carriers), 9645 not a case (lot, goal or distance), 9646 loop guard or no-spot
memo, 9647 no spot, 9648 bad spot (off lot, far, other room, hidden, pool, Sim), 9649 closed (lock, gate, privacy, unknown
walk), 9650 errors. Agent `patches` read-back `unseenlotobj_*`. Log, capped at 200: `unseenlotobj: <Sim> npc, <interaction> on
<object type> at <lot>, cut plan, placed X m on, Y m from the object`.

Check: `TS3_CSC=~/.local/bin/ts3-csc node tools/selftest/unseenlotobj/run.ts` (45 rule cases, wiring by source text, 32 hand
mutants); harness check `UnseenLotObjCheck`. Repro: EXEMPT (`fix-repro-check.ts`): the case needs an unseen NPC on an
unseen lot whose plan our deadline cuts; a forced repro in view cannot show it, and forcing a cut changes the case. Judged
by counters 9640-9650 in the held soak `lotfail1212-npc-<world>` (§5).

### 2.1 Failed replans cost routing-lock time (combo-1211m all-ip, 2026-12-12; memo built, NOT RUN)

The first soak with the fix on (combo1211m-all-ip, Isla Paradiso, one 42 min load) had 21 `lock918` frames >= 250 ms against 9
(base), 3 (all-i) and 14 (all-k). Every one of them waits behind a route-worker job (`holder route worker`), and the waits are
230-240 ms: a plan run to the unseen fallback's cap (`capped (UnseenFallback)`, 220-224 ms plus tail). 12 of the 21 frames sit
on capped `RouteToWeddingArchSlot` plans: seven NPC weddings at the Sparkling Sands arch, whose slots EA itself cannot plan to
(blockeduse later snaps the Sims 0.4 m with "no plan through objects"). The other frames are the usual mix (foreign kind 3 jobs,
buffet plates) seen in base and all-k; all-i had few capped unseen plans (6 against 63 in all-k), so its 3 is the low outlier,
not a level k broke.

`unseenlotobj` took 14 of those wedding Sims (18 placements in all; replan ok 3, failed 15). Each failed replan is one more
plan cut at the cap, the routing lock held ~240 ms, on top of EA's own next attempt (also cut) and the snap. Placing the Sim
cannot help when the goal is blocked from next to the object, so the fix now memoises the object after a failed replan as it
does after an empty spot search (60 sim-minutes, `sUloNoSpot`), and from the second failed replan in a row
(`UnseenLotObjCore.kFailLong`) for 24 sim-hours; a replan that succeeds clears the count (`UloReplanNote`). A memoised case
gets the fallback's own recovery, as with the switch off. On the m log this would have left 2-4 of the 15 failed replans
(the partner of each couple is skipped by the short memo, later weddings by the long one). Selftest: 53 checks, 37/37 mutants.
No counter added (memo hits count in 9646 as before).

## 3. Leads (not built)

- **Stranded houseboat NPCs** (EmptyTrash / GetMailEx rows): a diagnostic is the next step, not a fix: for an NPC whose
  plans to 3 different targets all end 10 (no destination) from one spot, print the lot (houseboat, `IsDocked`,
  `CurrentStatus`), the Sim's position against the lot's position and `World.GetWorldToHouseboatDisplayPosition`, and one
  target's slot positions. `strandrefail` counts only NoPath (16) and would not see it.
- **objfailmemo and EmptyTrash**: `ObjFailMemo.OfmOwnedElsewhere` leaves every EmptyTrash failure to
  `trashoutsidefallback`, but that fix records only failures inside its forced `DisposeOutside` call (`TofPlan`), so
  EmptyTrash's own `RouteToCan` failure is recorded by neither. Low cost today (the Atlantis case above); a fix would let
  objfailmemo record EmptyTrash when trashoutsidefallback is not watching the Sim.
- **GrabAServing, seen Sims**: EA's ignored line-route result (`Actor.DoRoute(route)` then `WaitForTurn` anyway) is EA's
  design for a line spot that is only an approach; not changed.

## 4. boatroutenull: the other boat `CreateRoute()` sites (slots 9652-9653, built, NOT RUN)

Under the existing switch `boatroutenull` (docs/385 §1; hooks go in only with `kBoatRouteNull` on at load,
`ApplyBoatRouteNull2`). [verified, decompiled]

- `Helm.GoCruising.Run` (the helm's map-view cruise for a houseboat): `houseboat.CreateRoute().IsPointRoutable(hit)`, then
  `Houseboat.RouteToRadialRange`, which plans with `CreateRoute()` again after `LeavePort` and `WaitForSafeToRoute` (both
  yield). A houseboat with no RoutingComponent gets EA's own "no houseboat" answer (false) at entry; a
  NullReferenceException out of the body while it is gone returns false. Hook `BrnCruiseHook` (the class is private: patched
  through `GetNestedType`). Counter 9652.
- `PositionBoatForAttack.Run` (the kraken pushes it on a boat's driver): `Target.CreateRoute().SetOption2(EndAsBoat)` then
  `PlanToSlot`; the same answers (EA's failed-plan false; the failure callback `KrakenHelper.AttackFailed` ends the attack).
  Hook `BrnKrakenHook`. Counter 9653.
- `Terrain.ModifyRouteForSpecies` (follower placement): its `boat.CreateRoute()` branch is dead code: the method returns at
  `if (boat != null || ...)` before it, and `boat` is never set again. No site.

Shared body `BrnRun` (BoatRouteNullCore.Entry / Swallow, other exceptions rethrown). Check: `node
tools/selftest/boatroutenull/run.ts` (rules + the sites' wiring). Swap rows in `docs/data/swap-stack-audit.csv`.

## 5. Jobs (held, `~/dev/ts3-runs/spool-hold/`)

`lotfail1212-npc-{ip,sv,bp}`: the combo-1211j npc arm (its switches, ini, steps and must lines) with this branch's package
built `--on` the npc list + `kUnseenLotObj`; mustLog its settings line; counters 9640-9653 read. Compare with
`combo1211j-npc-<world>`: `routefail job: ServingContainerGroup_GrabAServing` lines (unseen) should drop, 9641/9642 grow,
no new stuck or hold lines for those Sims. IP first (the resort and party buffets).
