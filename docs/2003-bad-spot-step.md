# 2003. badspotstep: interactions that pick a spot in a doorway or by a stair end

2026-12-12, branch `fix/badspot-1212` (on `test/combo-1211n`), built from code, default off, **not run in game**.
Code: `mods/ts3fixes/src/BadSpotStep.cs`, rules `BadSpotStepCore.cs`, selftest `tools/selftest/badspotstep` (18/18 hand
mutants caught), repro `badspotstep-force` (UNVERIFIED), counters 9790-9809 (`fixes-9790`), ledger §679.

doorstopstep (docs/704 §9) steps a Sim out of a doorway a cut walk left it in, before a cell phone call or an idle. This doc
extends the same rule to every place where an interaction itself picks a spot that holds a portal, ranked by how often the
spot is seen holding a door in the logs.

## 1. Sweep and ranking

Source: the lane-holder lines of 177 soak logs 2026-12-10 .. 12 (combo-1211 runs, `ts3native-full.log` of each phase dir;
lanewait "held then by", laneidlenudge / laneholderpush "on a lane end", laneplanclip "holders", doorstopstep "in the portal
of"), one episode per log, holder and interaction: 802 episodes (door 300, stairs 15, other portal kinds 234 of the lanewait
ones that name it). Script: kept in the agent scratchpad, not committed (reads logs). The two player logs of 12-12 have no
holder lines (those logs were off there): 11 and 70 portal-locked plans, almost all from a shower clean-up and the fire job's
work-location walk, none placement-shaped.

| # | Holder interaction (episodes) | Where the spot is chosen (decompiled, file:line) | Lands on a lane end? | Here |
|---|---|---|---|---|
| 1 | SocialInteractionB 80, SocialInteractionA 52 | `SocialInteraction.SetupTwoPersonSocial` (SocialInteraction.cs:1007): the partner stays where it stands when `Route.IsOkToIdleAtCurrentLocation` (1009) answers Ok; that native test reads no lane (docs/704 I-678-2). The pair is placed round the partner | yes: a partner who walked into a doorway keeps the talk there | **social** |
| 2 | MopPuddle 99 | `Terrain.Mopping.RouteToPuddle` (Terrain.cs:6823): RadialRangeDestination 1 m round the puddle, the puddle's room | yes: a puddle by a door (shower, toilet) puts the ring on the lane end | **radial** |
| 3 | none 90 | `Sim.LoopIdle` with no interaction: stays where the last walk ended | yes | **idle** |
| 4 | ReactionInteraction 14 | `ReactionInteraction` (ReactionInteraction.cs:355): PlanToPointRadialRange 3-6 m, target's room | yes | **radial** |
| 5 | ComeAndSee 11 | `ComeAndSeeComponent` (ComeAndSeeComponent.cs:290): radial 0.5-2 m | yes | **radial** |
| 6 | ParticipateInBirthdayCelebration 5 | ParticipateInBirthdayCelebration.cs:65: radial range round the celebrant | yes | **radial** |
| 7 | fire watchers (ReactToFire in the laneplanclip lines of the fire runs) | `ReactToFire.PlanToNearestFire` (FireSource.cs:527 / 531): radial 1.5-3 m then 0-3 m, the fire's room | yes | **radial** |
| 8 | phone: Answer 4, StreamVideo 4 | `PhoneCell.RouteToPhone` (PhoneCell.cs:841, `return true`), called by Phone place / answer (Phone.cs:12449, 12500) | yes | **phone** (calls and answers; apps such as StreamVideo do not pass it: lead) |
| 9 | standing TV, window view | `TV` RouteToCone (TV.cs:172), Windows.GetRouteToCone (Windows.cs:720): radial in a cone | yes | **radial** (spots kept inside the cone; a cone angle past 2 pi, as Windows' 45, keeps the game's end) |
| - | every `RoutingComponent.RouteToObjectRadialRange` / `RouteToPointRadius` / `RouteToPointRadialRange` user (RoutingComponent.cs:1291, 1395, 1402; 148 + 55 + 23 + 35 call sites) | RadialRangeDestination, no exclusion field (SimIFace RadialRangeDestination) | yes | **radial** (one site for all) |
| left out | lot travel and car pools (GoHome 51, VisitCommunityLot 22, GetInCarpool 20, GoOutside 6, ...) | walking or waiting to leave: routing, not placement | - | nearportalclip (routing) |
| left out | object slot users (toilets 25, fridges 32, bar Tend 16, sinks, baths, workout ...) | the object's own routing slots | the player's build | none (an object by a door) |
| left out | PlayTag 10, PlayCatch 5, PillowFight 4 | their own jigs (`SocialJigTwoPerson` placed by the social subclass) | possibly | lead |
| left out | FollowerMeetUpAtPoint 14, Go Here | the player's point (and its followers round it) | by the player | never moved |
| left out | group talk (`Sim.RouteToGroupTalk` Sim.cs:799, SocialInteraction.cs:1236 FGL) | FGL StayInRoom round the group | possibly | lead (FGL has no lane test either) |
| left out | Tablet (Tablet.cs:2089), landline `Phone.MoveToSafePositionBeforeCall` (Phone.cs:1776) | `IsOkToIdleAtCurrentLocation` | rare (no soak episodes) | lead |

## 2. The shared spot test

`BssBad(p)`: portals within 4 m of p (doors, `NonAnimatedDoor` arches, gates; `IStairs`: straight and spiral stairs); for a
door lane, doorstopstep's `InPortal` (0.5 m of the segment between the lane's ends, same floor); for stairs, 0.75 m of either
lane end on that end's floor (`BadSpotStepCore.StairEndBad`). The stair queue logic is not touched (the step and the ring
spot only choose where a Sim stands).

## 3. Sites (tuning `kBadSpotStepSites`, default `radial social phone idle`)

- **radial**: blockeduse's `Route.AddDestination` swap notes a route's destinations (one radial, nothing else); its DoRoute
  hook, a plan that succeeded, before the walk and before alibiwalk's cut: when the plan's end is a bad spot, the ring
  (`RingRadius`: a radius only is that ring, a range its middle, 0.6 of the outer edge from 0; under 0.5 m left alone) is
  searched from the game's end outward (+-30 .. 180 degrees) for a spot on the same lot, inside the destination's cone, not a
  bad spot, no Sim within 0.5 m, no crib, routable, within 4 m of the game's end. The route's destinations become that point
  (facing the centre when the game asked to face it) and it is planned again; at most 2 plans; when none plans off a bad spot
  the game's destination is put back and planned again. One end point instead of another: no extra walk. A walk that follows
  a moving target (MakeDynamicObjectAdjustments) is left alone. Results differ from EA (another ring spot), by design.
- **social**: socialreach's `SetupTwoPersonSocial` swap (installed in every package), before the game's body, on the partner's
  task: the partner on a bad spot steps off (doorstopstep's walk, `DssPlan`); the game then places the pair from there.
- **phone**: doorstopstep's `PhoneCell.RouteToPhone` swap, made when either switch is on at load: after doorstopstep's own
  marked step, any caller on a bad spot steps off. A player's call still runs, from beside the door.
- **idle**: `LoopIdleHook`, after doorstopstep: a Sim with no interaction on a bad spot steps off; looked at once a sim-minute.

A step site that found no free spot is not looked at again for 30 sim-min while the Sim stays within 0.15 m of that spot
(`NoSpotHold`; the first forced run showed an NPC by an outer door re-planning 4 spots every sim-minute).

Step walk: `DssPlan` (doorstopstep): a free spot just beyond the lane's ends (0.8-1.25 m out, 0.75 m from every lane end,
no Sim, no crib), the door's two rooms, 2 m at most; for a stair end only beyond that end. A real walk, never a teleport.
Not moved: a spot the player chose (Go Here, a meet-up point), household and selected Sims without `badspotstephh`; for the
step sites also a Sim walking, in a privacy situation, not standing, or that stepped in the last 5 sim-min. A player's
order is never redirected: its target stays, it only starts beside the door (counted apart).

## 4. Works with

doorstopstep (its marked Sims step first in the same two hooks; a Sim it moved is off the bad spot), laneidlenudge /
laneholderpush / laneplanclip / standwaitlane (they answer an 18 already met; this keeps the spot clear before),
socialreach (its rule runs after the game's placement failed; this runs before the game's body), alibiwalk (cuts after the
new end is planned), nearportalclip (routing through portals; nothing shared). Off at load: no swap of its own, one static
test per site. On at load and set off later: compare mode ("would" counted, nobody moved).

## 5. Counters 9790-9809

9790 ring end moved, 9791 ring end kept (no free ring spot planned), 9792 / 9793 / 9794 stepped at a social / phone use /
idle, 9795 would (off), 9796 kept (rules), 9797 exempt (household), 9798 no spot, 9799 walk stopped on the bad spot,
9800 player's orders, 9801 household, 9802 stair-end cases, 9803 door cases, 9804 census samples, 9805 census Sims on a bad
spot, 9806 plans, 9807 player's spot, 9808 spare, 9809 errors. Check: `BadSpotStepCheck` (`result`, `census`, `sample`,
`where:Name`; TEST-ONLY aids `place:`, `social:`, `call:`, `mop:`, `sites:`).

Census (the soak measure, read only, same in both arms): `sample` counts every standing, non-walking Sim on a lot that is on
a bad spot now; `census` reports samples, sim-hours spanned, mean per sample, distinct Sim-portal pairs per sim-hour and the
top interactions.

## 6. Proof status and what is unverified

First forced run 2026-12-12 (`badspot1212force`, Sunset Valley): VOID at the off half's phone case. The off half was off
(log: "off: would step off: Ben Badspot ... at idle" and "... at phone"); the first result line is the load-time read (NPCs
of the world on bad spots: ring end moved 12, idle 3, no spot 17). The place aid had set Ben on the door's own spot (a lane
slot at the door's position), where EA's `Phone.Call.MoveToSafePositionBeforeCall` (Phone.cs:1784, `IsOkToIdleAtCurrentLocation`
not Ok -> `Wander` in the room) moved him itself after `RouteToPhone`, and the step after the call checked his position.
Fixed: place sets him 0.2 m beyond the lane end away from the door's spot (beside the door, not in its frame); each case
checks the spot before the use and reads Ben's own outcome (`did:`) after it; one site at a time, each case placed afresh.
EA's own wander covers a caller standing in the door frame for CallChat; the phone site covers the lane-end spots that test
misses and the other uses that pass RouteToPhone.

Second forced run 2026-12-12 (at 924e63e5e): VOID at the off half's first case (idle): the placed Sim was kept as "not
standing" (the rule read `Posture is StandingPosture` only; the run's natural play still counted stepped at an idle 6).
Fixed: a step site acts on a Sim on its feet (`BssOnFeet`): standing, or EA's socializing posture, which allows routing and
pops itself back to standing at its next idle (`Sim.SocializingPosture.Idle`; EA's own social code treats the two alike).
The census uses the same test. The repro checks "on feet yes" (with the posture named) 3 s after place before each case,
`did:` keeps every outcome since the last place (a later "kept" no longer hides the case's own one), and place clears the
Sim's 5 sim-min cooldown so one case's step cannot block the next case.

Third forced run 2026-12-12: PASS for idle, phone and social in both halves (off: would; on: stepped off; the social's
partner was in the socializing posture in the off half); counters ring end moved 15, stepped social 1 / phone 1 / idle 4,
errors 0. The radial case did not show: `did:` empty for Ana in both halves. The aid had put the puddle on the lane end
itself; `Terrain.RouteToPuddle` asks for a 1 m ring round it in the puddle's room, so no ring point lies on the lane end
she stood on, and a ring end that is fine leaves no line. Fixed in the aid: the puddle goes 1 m further out along the lane
(same room, not a bad spot), so the ring passes through her lane end, the nearest ring point to her; `did:` now also
records "ring end fine" (no log line), and the repro checks that MopPuddle walked (setup) and that its end was on the lane
end (hollow when EA picks another ring point).

Fourth forced run 2026-12-12: the off half proved all four sites (radial: "off: would move the ring end" for the mop Sim,
EA's end 1191.7,49.1,1188.6 on the lane end of a 1 m ring). VOID at the on half's first case (idle): the step walk ended
where it started, 0.6 m short of its spot, four times (each after the 5 sim-min cooldown). Cause: the off half's mop Sim
was still mopping at EA's ring end, 0.2 m from the placed Sim on the same lane end, and blocked his walk; the planned spot
itself was fine (0.75 m beyond the lane end). The rule then retried every cooldown. Fixed in the rule: a walk that ends on
the bad spot again starts the same 30 sim-min hold as "no spot" (`BssHold`); a step plan whose candidate or planned end is
a bad spot, or whose end is under 0.3 m from the Sim (`kMinStep`, a walk in place), is skipped (`DssPlan(..., offBad)`).
Fixed in the repro: `unmop:` after the radial case cancels the mop, removes the puddle and sets the mop Sim 3.5 m away.


Built from code, compiled, selftest passes; nothing run in game. Unverified: that the native planner honours a
PointDestination's facing like a radial's; that `SetupTwoPersonSocial` always runs on the partner's task (checked in code
before any walk: off task, nothing happens); the ring re-plan cost in crowds (at most 2 extra plans, only when the end is
bad); the off arm of the repro showing each case (the radial case is natural: HOLLOW when EA's ring end misses the lane).
Jobs: `spool-hold/badspot1212{off,on}` (Isla Paradiso, the combo-1211n all-ip soak plus the forced repro and census).
