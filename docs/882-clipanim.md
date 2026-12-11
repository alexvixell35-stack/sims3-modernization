# 882. clipanim: more object animations played when the walk to their slot fails

2026-12-11, branch `fix/clipanim-1211` off `test/combo-1211`. Built from code and logs, default off, **not yet run in game**.
Ledger §955. Switches `clipanim` / `clipanimhh`, counters 9300-9319 (`kCounterSlots` 9320).

A player's wish: many interactions fail or stall because the Sim must stand exactly on an object's routing slot (or on a
ring round its target) before the animation plays. When that walk has no plan, play the animation anyway: from a free
place nearby, or by clipping or snapping onto the slot after the grace.

## 1. What already covers this (not redone)

Every failed plan of a Sim already passes one place: the hook on `SimRoutingComponent.DoRoute` (`BlockedUse.cs`,
`BuRouteHook.RouteBlocked`). Its rules, in order:

| Rule | Covers | State |
|---|---|---|
| woohoosnap / pairsnap | partner routes | built |
| blockeduse (+hh) | any slot route closed by objects: walk up, walk through objects, snap up to 4 m, **no grace** | NPC on, household off |
| seatreach | seats | built |
| reachuse (+hh) | chores done from within reach (fire, puddle, small things, plants), chores at their own slot | NPC on |
| reachuse2 (+hh) = ReachAssist | kitchen, food, carry: grace, repaired goal, clip walk, near spot, snap | NPC on |
| viewlenient (+hh) | contemplate, view, watch | NPC on |
| socialreach, socialjigclip | socials | on / built |
| unstuck | boxed-in Sims | on |

Elsewhere: fireclip, puddlereach, tendclip, choreclip (ClipEngine), fridgeshare, the standwait lane family, portalcell,
exitwaitclip / exitpushclip. So the engine and the choke point exist; what was missing is a rule for plain object
animations that follows the movement rules (grace first, short snap, never inside furniture) and may be turned on for
the household without turning on all of blockedusehh.

## 2. Ranking (step 1)

`tools/static/clipanim-rank.py` over 1,311 distinct `ts3native-full.log` (phase-*, 2026-11-15..12-11, with the combo runs
phase-20261211-1213 and -1255). hh = household `routefail:` lines (the log writes them for household Sims only), jobs =
failed route jobs of any Sim (`routefail job:`). Travel (GoHere, GoHome, GoToLot, VisitLot, VisitCommunityLot,
FollowerMeetUpAtPoint, rabbit holes, posture transitions with no interaction), pets and the pool family are left out:
they have no animation place to clip to and belong to the strand / lane / pool families
(notes/trouble-rank-1211, rows 3, 4, 6, 9, 12-14). Many runs are forced repros (fire, puddles: inflated).

| # | Interaction | hh | jobs | Top results | Route form | Covered by |
|---|---|---|---|---|---|---|
| 1 | ReactToFire | 8,921 | 12,626 | portal locked 4,966, no dest 3,408 | ring | fireclip (on) |
| 2 | SocialInteractionB | 6,382 | 4,098 | no path 5,079 (blocker object 4,159) | social | socialreach (on), socialjigclip |
| 3 | MopPuddle | 5,212 | 1,403 | no path 2,385, no dest 1,507 | point | puddlereach (on), reachuse |
| 4 | SocialInteractionA | 4,696 | 2,087 | no path 2,380, portal locked 1,691 | social | socialreach, standwaitsocial (on) |
| 5 | ReactionInteraction | 4,570 | 140 | portal locked 4,519 | ring | none: a locked door, kept by rule |
| 6 | **UseToilet** | 4,204 | 1,604 | no path 1,815, no dest 1,396, portal locked 985 | slot | NPC: blockeduse; household: **clipanim** |
| 7 | ServingContainer_CleanUp | 3,726 | 2,889 | portal locked 3,036 (lane end) | carry | choreclip, reachuse2 |
| 8 | Extinguish | 2,320 | 3,056 | no dest 2,028 | ring | fireclip, reachuse |
| 9 | AutonomousSplashInPuddle | 1,741 | 1,681 | no dest 1,667 | point | puddlereach |
| 10 | WashDishes | 1,304 | 338 | no dest 821 | slot | reachuse (chore) |
| 11 | Fridge_Have | 1,280 | 633 | no path 885 | slot, pre-planned | fridgeshare, reachuse2 |
| 12 | **TakeBath** | 1,158 | 340 | no path 522, no dest 372 | slot | NPC: blockeduse; household: **clipanim** |
| 13 | PillowFight | 1,120 | 408 | no path 888 | social | reachplay (other branch) |
| 14 | ServingContainerGroup_GrabAServing | 1,027 | 2,486 | no path 607 | slot | reachuse2 |
| 15 | Bed_ReadToSleep | 906 | 509 | no path 456, no dest 413 | ring + slot | none: its target is the child (a Sim); lead, §7 |

Next, uncovered and built here: **TakeShower** 521 / 178, **BrushTeeth** 494 / 79, **ComeAndSee** 452 / 103,
**Bookshelf_ReadSomething** 410 / 169, **CheckSelfOutInMirror** 136 / 56, **AdmireSelf** 111 / 21, and **Vomit** 27 / 446
(the toilet's slot again). Covered ones in between: Fridge_EatLeftovers 1,078 (reachuse2), ParticipateInBirthdayCelebration
1,068 and Scare 748 (reachmore), GetInCarpool 900 (carpoolmisshh), Contemplate 810 and WatchTV 615 (viewlenient),
PutAwayLeftovers 528, Book_PutAway 412, UseDishwasher 453 (reachuse2), Clean 525 (reachuse).

What the logs do not say: how many of the failed slot plans had a slot that was itself free. The fix acts only on those
(§4); "no path" (the slot exists, the way does not) is the likely share, "no destination" may be either.

## 3. Static review: how they walk, and the choke point (step 2)

`tools/static/route-reach` (Roslyn, the route calls of every interaction's `Run` with form and what a false answer does)
and `tools/static/clipanim-routes.astgrep.yml` (388 slot routes and 158 ring routes answered with `return false`, 107
object helpers that return a slot route):

- `Toilet.UseToilet.Run`: `PlanToSlot(Target, RoutingSlot_0)` + `DoRoute`, or `RouteToSlotAndCheckInUse`, twice (before
  and after the toilet situation starts); false ends the interaction. `Toilet.Vomit`, `AllInOneBathroom.Vomit`,
  `UberToilet.UseToilet`: the same slot call.
- `Bathtub.TakeBath.Run`: `RouteToSlot`. `Shower.TakeShower` (also `ShowerOutdoor`, `ShowerPublic_Dance`):
  `RouteToSlotAndCheckInUse` / `RouteToSlot`.
- `Sink.BrushTeeth` -> `Sink.RouteToSink` -> `RouteToSlotAndCheckInUse`. `Mirror.Route` / `VanityDresser.Route` ->
  `RouteToSlotAndCheckInUse(RoutingSlot_0)`. `Bookshelf_ReadSomething.Run`: `RouteToSlot`.
- `ComeAndSeeComponent.ComeAndSee.Run`: `PlanToPointRadialRange(Target.Position, min, max, ..., Target's room)` +
  `DoRoute`, false ends it.
- None of them answers its failed plan before `DoRoute` (the PREPLAN rows of route-reach list 36 methods that do: the
  fridge, `Stereo.DanceSolo`'s dancing jig, magic wand casts, ...; those never reach the hook and are not on the list).

So the shared choke point is the existing one: `SimRoutingComponent.DoRoute` -> `BuRouteHook.RouteBlocked`, with the two
places where ReachAssist already asks "is this failed plan one of my tasks": `RaSlotCase` (slot routes, from `BuBegin`)
and `RaPointCase` (point routes, from `RouteReach2`). clipanim is one more ReachAssist task (`ClipAnimCore.kTaskAnim`)
with an allow list; no new hook, no new engine.

Allow list (`ClipAnimCore`): slot acts `+UseToilet|`, `+Vomit|`, `+TakeBath|`, `+TakeShower|`, `+BrushTeeth|`,
`|Bookshelf_ReadSomething|`, `+CheckSelfOutInMirror|`, `+AdmireSelf|`; point act `+ComeAndSee|`. Never: a Sim as target,
a crib / high chair / playpen / stroller / baby swing as target, an act whose name holds Crib, Toddler, Baby or Child.
A slot act counts only on a slot plan to its own target's slots, a point act only on a point plan at its target.

## 4. What the fix does

Only after the act's own plan failed (in `DoRoute`, or a replan during the walk with no exit reason), with a result of
no destination / no unobstructed slot / points obstructed / no path, no Sim as blocker. "Portal locked" and an aborted
plan keep the game's answer: no player-set lock and no privacy situation is ever passed.

Slot acts (blockeduse's steps with ReachAssist's order):
1. walk up: a normal walk to 1-3 m from the object in its room, unless the Sim is there (no plan = out of reach, kept);
2. the grace: the Sim stands its grace (`HhGraceMs(sim)`: 2.5 s; an NPC 1 s with `npcclipgrace`), then the game's plan again;
   a plan that now succeeds is walked normally;
3. clip: the plan again with "pass through objects" (walls and portals count), at most 6 m, kept only when it ends
   on a wanted slot that EA's own slot test (`GameObject.IsRoutingSlotObstructed`, Sims counted) calls free, no crib;
4. snap: onto the nearest such free slot, at most 2 m, same level, **in the room the Sim stands in**, faded when it can
   be seen; afterwards blockeduse's "out" rule puts a Sim that cannot walk off back where it came from;
5. otherwise the game's answer (balloon), and the case cools down 30 sim-min.

Point act (ComeAndSee; ReachAssist's steps): grace; the plan with slot obstruction and near-goal footprints ignored;
the walk through objects (6 m at most); the nearest free place 0.7-2.5 m from the target on its level with no wall
between (not for a player's order); a snap of 1.5 m at most in the Sim's room. Every end place must pass
`Route.IsPointRoutable` and `Route.GetObstructionAtPoint` (EA's Go Here test and the test of its destination-obstructed
interrupt), lie in no crib and hold no Sim.

A cancel during the grace ends the rule (nothing is planned or moved after it). Humans only. Off = compare mode: the
cases are counted (`would`), nothing is done.

Scope: `clipanim` = Sims the player does not control; `clipanimhh` = household and selected Sims and acts only with
`clipanim`. A player's order is in scope (the route really failed; the walk through objects or the snap is better than
EA's failure) but is never done from a near spot.

No hook of its own: the rule rides blockeduse's `DoRoute` hook, which `ApplyBlockedUse` installs in every build, and
reads its switches at run time. With both switches off the only cost is one name test per failed plan.

## 5. Pre-mortem (pre-mortem table)

| What could go wrong | Guard | How a run shows it |
|---|---|---|
| EA's slot test calls a slot under a fridge free: the Sim ends in the fridge | repro `clipanim-covered` is the control for exactly this; if it clips, add a footprint query to the strict test before any soak | `clip walks` or `snaps` > 0 on its on arms |
| The slot test calls every boxed-in slot obstructed: the fix never acts | counters split: `slots refused` against `clip walks` / `snaps` | repro `clipanim-boxed` on arms: refused up, clips 0 |
| The Sim is put on a slot it cannot leave | blockeduse's exit rule (`BuRemember`: walked out / snap out), unchanged | `walked out` / `snap out` in BlockedUseCheck after `go_here` |
| With clipanim on, NPCs' toilet / bath cases get the grace and the 2 m / own-room snap instead of blockeduse's 4 m | intended (the movement rules); listed under §6 | soak: blockeduse `snap in` falls, clipanim `kept` rises |
| A walk through objects to a toilet in a room whose door is privacy-locked | such a plan fails "portal locked" (not a case); PassThroughObjects does not pass portals; the snap stays in the Sim's room | none expected; `routefail` lines with PortalLocked stay |
| The grace sleeps on the Sim's own thread, inside DoRoute | as reachuse2 (shipped on): 10 ms sleeps, exit reasons and destruction end it | `walk stopped`, no script error |
| Retry loop of an autonomous Sim | ReachAssist's 30 sim-min cooldown per Sim and goal, blockeduse's per Sim and object | `cooling` |
| ComeAndSee from 2.5 m looks at a wall | the stand test needs the level and no wall between | watch once |
| Name match takes a class it should not | names are exact nested names between `+` and bar; mutants "longer name", "unranked act" are killed | self-check |

## 6. Where results differ from EA's (user-approved: better, not equal)

- With the switch on, an allow-listed animation plays where EA shows the route-fail balloon: the Sim walks through
  furniture for the last stretch (after its grace), or is moved up to 2 m inside its room (faded when seen).
- ComeAndSee may be done from 0.7-2.5 m instead of EA's ring.
- NPC toilet, bath, shower, sink, bookshelf and mirror cases leave blockeduse's plain rule for this stricter one while
  `clipanim` is on: a grace first, no snap across a room border or past 2 m, no end on a covered slot. Some cases
  blockeduse resolved (a slot under an object) now keep EA's answer.
- Off (default): nothing changes; only the `would` counters move.

## 7. Not built, leads

- Bed_ReadToSleep (906 hh): the route is to the bed side of a sleeping child; the target is a Sim, the place is next to a
  bed with a child in it. Needs its own look (never end on a Sim).
- "Would take a long detour": not built. A walk that has a plan is an ordinary walk and never teleports.
- Pre-planned routes (36 PREPLAN methods; `Stereo.DanceSolo` 285 hh via its dancing jig): the failed plan never reaches
  DoRoute. Each needs a hand-over like reachuse2's `Fridge.RouteToOpen`; DanceSolo is the only one with weight.
- Showers "at once" (the standing rule allows clipping at showers without a grace): kept under the grace here, one rule
  for the whole list.
- A Sim standing on the slot (MopPuddle 1,065, birthday 240): seatclash / exitclip / reachuse cover their own cases;
  nothing here ends on a Sim.

## 8. Checks and held jobs

- `tools/selftest/clipanim` (63 checks, 49 hand mutants of ClipAnimCore and ReachAssistCore, all killed): allow list and never list, route form, policy,
  scope, step order, strict end tests, snap room rule, order rule, end-slot match, grace with `npcclipgrace`.
- `ClipAnimCheck run|result` in game (rules with controls, counters).
- Repros (repros.json, UNVERIFIED, never run): `clipanim-boxed` (a toilet whose free slot three stoves box in; arms off,
  on, on, off) and `clipanim-covered` (the verified blockeduse-force layout as the control of the strict test).
- Held soak pair, Isla Paradiso, combo1211b format: `clipanim1211-off-ip` / `clipanim1211-on-ip`.

Counters: 9300 cases, 9301 slot routes in scope, 9302 point routes, 9303 would (off), 9304 exempt (household without
`clipanimhh`), 9305 cooling, 9306 walked after the grace, 9307 goal repaired, 9308 clip walks, 9309 near spots, 9310 snaps
faded, 9311 snaps unseen, 9312 kept, 9313 strict: slots refused, 9314 strict: clip ends refused, 9315 strict: snaps
refused, 9316 a player's order, 9317 near spots not taken for an order, 9318 walk stopped, 9319 errors.
