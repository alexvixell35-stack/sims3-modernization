# 642. reachprop: the doorway fix propagated (`reachdoor`, `reachdoorhh`, `reachprop`, `reachprophh`, fireclip via ReachAssist)

Status: built, default off. Fire part run in game (§5); the rest built from code, not yet run in game. Stacked on
post/reachmore-1206 (docs/624, PR #997) and post/fireclip-1206 (docs/629, PR #992). Counters 8040-8059.

Tags: **[verified]** = read in the decompiled code, a log or a game run; **[inferred]** = reasoning, not yet confirmed.

## 1. What was proven, and its shape

docs/624 (s2410-s2418, PASS s2418) [verified]: ReachAssist's near step tried the planner's one nearest place. Every ring
place round a Sim in a closet was "behind a wall", because `World.WallExistsBetweenPoints` counts the closet's open door
as a wall. The fix: the doorway places come first; the opening comes from the door's routing slots (not its Position);
the outward direction runs from the goal through the door (not along the door's forward vector); no ray crosses the door
(legs stop 0.3 m short of the wall line); a door locked against the Sim stays a wall.

The four shapes looked for (ripgrep over `mods/`, the Roslyn rule of §3 over the decompiled code):
1. a wall or line-of-sight test that counts a door as a wall (`RuWall` = `WallExistsBetweenPoints(.., LightBlocking)`);
2. "one nearest place, then stop" (`PlanToPointRadialRange(.., PreferNearestToRouteDestination, ..)` once, no ring);
3. the door's forward vector used as the outward direction;
4. a door seen as its Position rather than its opening.

## 2. Ours: where it was propagated

The shared parts live in `ReachDoor.cs` (game side) and `ReachAssistCore.cs` (game-independent, offline self-check):
`RaOpenings` / `RaDoorOpening` (openings from the routing slots, shape 3 and 4), `RaThroughDoor` / `RaWallOpen` (a line
through an opening not locked against the Sim, legs clear: shape 1), `RaPlacesPlan` (doorway places, then ring places:
shape 2), `ReachAssistCore.Sight` (the switch rule), `ReachPolicy.NearFirst` / `ReachPolicy.PlaceOk`.

| site | shape | before | now |
|---|---|---|---|
| ReachAssist near step (`RaNearRing`) | 1-4 | the s2418 fix, inline | the shared helpers; the planner's first place also tested door-aware |
| fireclip `FcpPlaceOk` (FireClip.cs) | 1 | `RuWall(at, tile)`: the doorway side of a burning room refused | `RaWallOpen` with the tile room's openings |
| fireclip `FrPlan` / `FrSpots` / steps (FireReach.cs) | 2 | one radial goal, then its own 12-angle ring, then clip | `FrAssist`: ReachAssist with policy kTaskFire (NearFirst: doorway before a clip walk; PlaceOk: in EA's reach, not a burning tile, room lock); FrSnap kept |
| fireclip `FcpPickTile` | 1 | the doorway plan refused by the wall test | door-aware (per tile openings) |
| reachuse `RuStand` / `RuNearPlan` (ReachUse.cs) | 1, 2 | `RuWall`; two planner passes, then stop | `RdWall` and `RdNearPlaces` behind reachdoor / reachdoorhh |
| viewlenient `VlStand` (ViewLenient.cs) | 1 | `RuWall(at, eye)` | `RdWall` behind reachdoor |
| socialreach `SrStand` / `SrNearPlan` (SocialReach.cs) | 1, 2 | `RuWall`; RuNearPlan | `RdWall`, RuNearPlan's fallback, behind reachdoor |

Reviewed, not changed: `WooHooSnap.PrsSpot` (a pair's spot round the partner: the pair stands together, a place across a
door line would split them); `RouteFailLog` (log only); `clipwait`, `StairFlow`, `SeatClash` (no wall test between a place
and a goal, no radial near plan: lanes, slots, seats); `FcrRepair` (ReactToFire: a panicking Sim walks near the fire, no
stand test, its 0-6 m plan already uses any room). Leads in ON / proven fixes (not changed without a run): `DoorSeat`
(seatreach / doorseat, ON) finds the doors near a chair by the door's Position (shape 4: s2416 measured the Position 1.1 m
from the opening centre), so a door whose opening is near but Position past kDsReach is not tried; its log helper DsLocal
uses the door's forward (shape 3, log only). `BlockedUse` walk-up (`kBuNearMin..Max`, one radial goal any room, then the
clip steps): shape 2, but its next steps clip or snap to the slot, so no Sim stays stuck there.

reachdoor switch rule: the proven fixes (reachuse, viewlenient, socialreach NPC variants) do not change while reachdoor
is off; their wall test then counts `would` (8041) when a line runs through an opening. reachdoorhh covers household and
selected Sims (needs reachdoor). fireclip's own parts change with fireclip (not proven before this, docs/629 §5).

## 3. EA's code: the ROOMGOAL rule and its ranking

`tools/static/route-reach` rule ROOMGOAL (Roslyn, every method of the decompiled gameplay assemblies, 8,134 files, 0 parse
errors): a route goal limited to one room (a room-list argument) or to a ring (a literal or `*Min*` minimum > 0), with no
later goal in the same method that drops both. 179 hits: 104 with no fallback at all, 22 whose only fallback is limited
the same way. Ranked by the `routefail` lines of every run log under the run folder (646,534 lines, interaction and
result; raw lines, log copies counted, so read the order, not the totals):

| hit | limit | routefail lines | no destination | logs | what happens on failure |
|---|---|---:|---:|---:|---|
| GoHome.TryPlanToPostBox | room | 70,820 | 13,827 | 1,938 | outdoor mailbox: not this shape (no door) |
| FireSource.ReactToFire.PlanToNearestFire | room+ring | 25,469 | 2,951 | 76 | fireclip FcrPlanHook (any room, no clip) |
| VisitLot.Run | ring | 23,612 | 19,847 | 1,262 | lot arrival, outdoors: not this shape |
| ReactionInteraction.Run | room | 9,406 | 93 | 136 | the Sim reacts where it stands (no stuck) |
| Watch (performer, fireworks, board breaker, sculptor) | room+ring | 2,757 | 241 | 431 | viewlenient (reachdoor now) |
| Terrain.Contemplate | room+ring | 1,964 | 1,952 | 228 | viewlenient |
| Bed.Bed_ReadToSleep | ring | 1,866 | 913 | 512 | a ring 3-5 m off the bed (route away), not this shape |
| ChildUtils.PutDownChild | ring | 1,616 | 0 | 221 | fire-escape ring round the fire centroid; no destination 0 |
| ParticipateInBirthdayCelebration | room+ring | 1,351 | 531 | 100 | reachmore (docs/624) |
| **ComeAndSeeComponent.ComeAndSee** | room | 1,047 | 112 | 327 | `DoRoute` false: the interaction ends. **Built: reachprop** |
| ScenarioSituation.RouteToSim | room | 527 | 239 | 183 | lead (situation scripted walk to a Sim) |
| PerformanceCareer.WatchPerformForTips | room+ring | 510 | 79 | 99 | viewlenient kind |
| LightGameObject.FrugalTurnOff | room+ring | 205 | 8 | 110 | lead (light switch from the doorway) |
| Extinguish (Fire.PlanRouteToExtinguish) | room | 1,840 | 340 | 24 | fireclip, now through ReachAssist |

Built: **kTaskComeSee** (ReachAssistCore.Task `+ComeAndSee|`, not a Sim target, not carrying). EA plans 0.5-2 m round the
object in its room only (`kRouteRange`) and ends the interaction when the walk fails. Policy: the grace, the goal repair,
the doorway and ring places 0.5-3 m (one tile past EA's ring), never a clip walk, never a snap: the Sim looks from the
doorway. Switches reachprop / reachprophh, through blockeduse's DoRoute rules (RouteReach2), as reachmore's rings.

## 4. Leads (not built)

Census leads (raw routefail lines / no destination / logs): PillowFight 3,060 / 318 / 941, PlayTagInteraction
2,033 / 88 / 607, PlayCatchInteraction 988 / 31 / 395, PlayCatchSocialInteraction 910 / 82 / 185, DanceSolo 695 / 37 / 230,
household PutDownChild 1,616 / 0 / 221, PutCarriedChildInCrib 143 / 46 / 41. None is a ROOMGOAL hit: the play and
pillow-fight walks go to a Sim (a moving partner; ReachAssistCore.Task keeps Sim targets and "Play" out), DanceSolo goes
to a stereo's dance spot, PutDownChild's failures are not "no destination" (a Sim or a path in the way), and the crib is a
slot route. Rule kept: never clip into a crib or onto a Sim (`ReachPropCheck` and the offline check test both).
ROOMGOAL leads: ScenarioSituation.RouteToSim, FrugalTurnOff, DeathReaction (72), NPCAnimal CheckOutObject (78), WaitTables
(73), ScratchObject (80); 0-30 lines: the rest of rr.tsv (DigSite, Relic.Analyze, VampireHunt, ...). The rule's output TSV
stays outside git (it quotes EA names).

## 5. Proof status and repro

- Offline: `node tools/selftest/reachassist/run.ts` (102 checks, 16 new: Sight rule, fire doorway places, a locked
  burning room, come-and-see policy, Sim and crib targets kept); `node tools/selftest/fireclip/run.ts` (30).
- In game: repro `reachprop-fire` (repros.json): the smallest bedroom fully on fire (doorway tiles and the tile beyond the
  door too), fire department called, arms off, on, on, off. Case check (in the repro note): every EA fallback (two
  extinguish plans, RemoveFire's tile loop, ReactToFire's two plans, RouteCloseToFire) stays in the tile's room; s2702
  showed fireclip giving up there ("no place in reach", 2 of 3 cases). Run s2420: see the PR for the verdict.
- reachdoor (reachuse / viewlenient / socialreach) and reachprop (come and see): built from code, not yet run in game.
- Fire doorway path (`from a doorway`): s2424/s2426 (2x2 room): fireclip through ReachAssist 1, its near walk found a
  normal place in the room (from a doorway 0). s2502 (post/reachplay-1206, repro `reachplay-siblings`: the fire in a
  one-tile closet, its only free places outside the door, the tile beyond the door burning): off arm no case (4 fires put
  out by Sims normally: once the tile beyond the door is out, EA's second plan with the tile ignored reaches the closet);
  the on arms stopped at a dialog that locked the speed. Not proven. Lead: a blocker that stays (furniture on the tile
  beyond the door instead of fire), so EA's second plan keeps failing.
- `ReachPropCheck run|result` (agent reflect_call): the rules with controls, the counters.

Counters [8040-8059]: doors counted as openings / would / exempt / near plans to doorway or ring places / of them doorway /
would / per site reachuse, viewlenient, socialreach, fireclip / fire from a doorway / fireclip through ReachAssist /
come-and-see cases / errors; 8054-8059 spare.
