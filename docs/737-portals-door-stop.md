# 737: Door and stair smoothness leads (doorstop, doorseatopen, stairreset repro, frontroomonce)

2026-12-07. Decompiled code (ilspycmd output), existing logs, game runs s2480 and s2481. Branch `post/portals-1207`
(based on `post/reachprop-1206` for ReachDoor.cs, with `post/stairstop-1205` merged: doorstop shares its rule).
Counters 8140-8159 (`kCounterSlots` 8160). Agent changes on `post/portals-agent-1207` (on top of `post/staircombo-1205`).

## 1. doorstop / doorstophh: the door sibling of stairstop (docs/697)

**Cause [verified, decompiled RoutingComponent / PortalRouteThroughAction / PortalTraversalAction / SimSteeringAdaptor].**
A door, arch or gate is a `RouteThroughPortalObject`. Its route has two parts: the `PortalPath` runs as
`PortalRouteThroughAction` (the walk to the door's lane start; `OnApproachingPortalObject` opens the door), then the
`PortalTraversalPath` runs as `PortalTraversalAction` (through the opening, with `AvoidanceEnabled = false`, so no
obstacle event fires there). During the first walk the obstacle wait stays on. EA turns only the destination wait off,
and only for a non-preferred lane, so Sims at the door insert `ObstacleEncounteredRouteInterruptAction`. That kill
becomes an emergency stop (`PortalRouteThroughAction.Kill`), and DoPortal answers Continue. Then
`CancelApproachingPortalObject` closes the door again and `PortalAction.PerformAction` frees the lane. The wait runs
with its cycle-0 replan disallowed, because the previous action is a PortalAction, and the walk starts over. This is
the same shape as the stair stop. The stair rule's semgrep sibling hit at `PortalRouteThroughAction` (docs/697 §4)
is this case.

**Log ranking.** The existing logs (routefail, standwait, lanewait, stairtime) have no line for this stop. The
obstacle interrupt is not a plan failure, and the stand-and-wait lines carry no portal kind. So the old logs cannot
rank it. The new seen counters do: in s2480's off arms, 141 door-approach obstacle events had only Sims in the way
near the door, and 16 of them ended in a door stop (11 by household Sims). For comparison, docs/697 §2 counts 293
stair stops over 24 loads.

**Fix.** The fix lives in `StairStop.cs` and uses the shared obstacle hook (`ShareLanes.cs` `SpsSteerHook.ObstHook`),
so it adds no new swap. `StpWalkKind` tells a stair lane approach from a door lane approach. Both use one rule,
`StairStopCore.Decide`. When only Sims (toddler or older, not the walker's followers) are in the way, and the walker
or one of them is within `kClipPortalNear` of a portal lane, the game's own `StartIgnoringObstacles(kSimPassMinutes)`
timer starts. Clipping at doors is allowed at once. An object in the way, or a walker that is not near the lane,
keeps EA's wait. Locks are untouched: a lock acts in the plan and in the lane lock, never at this event. After the
game's handler, `StpDoorAfter` counts each door stop it queued. Order: stairstop / doorstop first, then petrelax,
then simpass. When doorstop passes a Sim, simpass is not asked.

Counters: 8140 events, 8141 passed, 8142 would, 8143 exempt, 8144 kept: object, 8145 kept: not near, 8146 door
stops, 8147 household stops, 8148 stops after a pass (must stay 0), 8149 errors. Check: `DoorStopCheck run|result`.

**s2480 (IslaParadiso, Collins front door, `stair_force door_trial`, four household Sims both ways; arms off/on/on/off;
package with kDoorStop on at load; counters cumulative over the load).** The idle phase before firing 1 ran with the
package default on and passed 11.

| firing | events | passed | would | kept: not near | door stops (household) |
|---|---|---|---|---|---|
| 1 off | 63 | 11 | 51 | 0 | 4 (3) |
| 2 on | +0 | +0 | +0 | +0 | +0 |
| 3 on | +13 | +9 | +0 | +4 | +1 (+1) |
| 4 off | +90 | +0 | +90 | +0 | +12 (+7) |

Stops after a pass: 0. Errors: 0. Snaps: 0. In firing 2 no Sim met another at the door. The one stop in an on
firing came from an event kept because no Sim was near the lane (EA's wait by design). **PROVEN:** off arms show 16
door stops, and on arms pass 9 approaches with no stop after a pass.

## 2. doorseatopen: DoorSeat finds doors by Position (docs/686 §39)

`DsDoorsNear` takes the doors whose `Position` lies within `kDsReach` (3 m) of the refused chair. A door's Position
is not its opening. s2416 found it 1.1 m off. In the logs, refusals by `DoorDoubleContemporaryArch3x1` reach 2.99 m
(130 lines at 2.99 m, 152 at 2.62 m), and a 1-tile arch reaches 2.92 m, all at the edge of the reach. A chair at
the far end of a wide door can therefore be missed. It then falls to seatreach's "no door near: allowed, the chair
clips" path instead of doorseat's retest, which lets the door through while walls and furniture still count.
DoorSeat's choice among the doors it does find is not position-based (`FirstPass` keeps the first door whose retest
passes alone), so that part is right.

**Fix (switch `doorseatopen`, default off; doorseat itself is ON and proven, so it is left as it was).** Doors whose
opening (ReachDoor.cs `RaDoorOpening`, from the routing slots) lies within `kDsReach` are added. The query radius
grows by 3 m. Doors found by Position are never dropped. The placement retest still decides. Off counts them
(would). Counters 8150 added, 8151 would, 8152 allowed by such a door, 8153 errors. `DoorSeatCheck open` lists, for
the selected Sim's lot, the seat/door pairs found only by the opening, with the game's seat test for each.

**s2480.** On the Collins lot there are 4 such pairs: a dining chair 3.61 m from a `DoorFrenchArch2x1` Position but
2.55 m from its opening, and two chairs and a bath beside the single door. Every seat test there passed. So no
refused chair depended on it, and the fix's counters show "found 2, allowed 0". Proof status: **built, runs clean in
game, effect not shown** (it needs a refused chair at the far end of a wide door).

**s2540-s2546 (12-09, real refused seats in three worlds).** `DoorSeatCheck open world` (new, read-only) runs the game's
seat test for every seat with a door found only by its opening, on every lot. `open go` and `open sit` then order the
selected Sim onto the first refused seat on an unoccupied lot or the Sim's own lot (the Landgraabs for Sunset Valley). Arms
were ABBA, with doorseat and doorseathh on in both.
- Refused pairs: Sunset Valley 1 of 168 (Landgraab Estate, a dining chair 3.68 m from a `DoorFrenchTwoTile` Position and
  2.97 m from its opening). Twinbrook 2 of 149 (bar stools). Bridgeport 2 of 150 (a bar stool and a dining chair).
- Ordered seats: Landgraab chair (s2542 off, s2546 x4), Twinbrook Fire Department stool (s2543 x4), Bridgeport Prosper Room
  stool (s2544 x2).
  - Off: `scoot refused (no door near)`, would +1.
  - On: the door was added (`found by their opening only` +1), but the retest with that door allowed was still refused
    (`a door allowed still refused`, allowed by such a door 0).
- So the door is not what refuses these seats. **Not proven: no real seat depends on the fix.** Errors 0.
- Lead: in every firing of both arms, seatreach's fallback answered `allowed, the chair clips`, yet the ordered Sim was
  NOT SEATED 45-60 s later (16 of 16). That is seatreach's side, not doorseatopen.

**frontroomonce, more worlds (s2540, s2543, s2544).** Lots whose picked door changes:
- Sunset Valley: 0 of 51. It walks 1 room twice, and 1 score differs.
- Twinbrook: 0 of 59.
- Bridgeport: 0 of 67.
- With Isla Paradiso (0 of 66), no lot in four worlds changes its pick. The live method matched in every room in both arms.
  **Bug verified, no effect in the shipped worlds: not proven.**

Sibling rule `tools/static/door-position-near.semgrep.yml` (door Position distance inside a door loop) found, outside
DoorSeat, only these:
- EA's `SimRoutingComponent` route-fail door pick, the locked door nearest the Sim. It only chooses which door the
  shrug is about. Lead, not changed.
- The front-door mailbox distance in `Lot.GetFrontDoor`, which is EA's intended measure.

## 3. stairreset repro (#955, docs/876)

**Why s2677 never fired [verified in its result].** The `gone` op waited for the Sim's script `Position` to come
within 0.8 m of the run. During the native stair walk that Position stays at the lane start: "nearest 0.97 m from the
run", and the Sim arrived below within the 45 s. The forced Sim did walk the flight; the op never saw it. Fix (agent,
`post/portals-agent-1207`): the Sim counts as on the flight when its current route action is that flight's
`PortalAnimateThroughAction` with `AnimationStarted`.

**Basement.** `stair_force place` on level -1 has never placed a flight (0 of about 30 tries in the spool results:
"the stair tool placed no flight"). Only `dig` works, and the s2431 sprinkler job used only that. Since the cause
was the detection, the rebuilt repro keeps the above-ground reference flight on the Collins lot. A basement flight
adds nothing to the stairreset path, which reads only whether the stairs object still exists.

**s2481 (IslaParadiso, Collins flight, staircombo fixes package with stairreset, new agent; arms off/on/on/off).**

- Firing 1 (off): the gone op saw Rosemarie in the stair walk ("on the flight ... (in the stair walk), destroyed"). Ten
  seconds later she was "STILL ON THE RUN". stairreset counted `reset: would` 161 times: one per sim-minute tick on
  her stuck wait, which is the household hang #955 describes.
- Firing 2 (on): at the first tick with the switch on, `reset: waits ended` went 0 -> 1 (EA's failsafe reset), and
  `would` stayed at 161 for the rest of the load. Errors 0. Snaps 0.
- After the deletion, the op's `restore` could not place the flight again ("the stair tool placed no flight"). The
  later firings' `find` took another flight 10 m away that the upstairs Sims could not reach, so they had no case.

**PROVEN** with one case: off left a household Sim stuck on deleted stairs, and on ended that wait. Camera part: not
shown. Leads: `restore` needs the stair tool to place on the cleared tiles (same "placed no flight" as the basement
place op).

## 4. frontroomonce / frontroomoncehh: ValidateRoomForFrontDoor counts a room twice (lead docs/698 §3)

**Bug [verified, decompiled].** The room walk checks the visited table before a push but writes it on the pop. A
room linked from two rooms still on the stack is pushed twice. Its size is summed twice, it counts as two connected
rooms, and its links are pushed again. EA's intent is clear from the table check itself: each room once.

**Fix (default off; the swap of `Lot.ValidateRoomForFrontDoor` installs only when on at load).** Rooms are marked when
pushed (`FrontRoomCore.Walk`, `once`). Everything else is as the game does it: outside and room 0, the bathroom test,
the game's own `kFrontRoom*` tunables. The player's household lot needs `frontroomoncehh`. The hook stays off the
AutShadow worker. Counters 8154-8159. `FrontRoomCheck world` scores every lot both ways, read-only. It also calls the
game's method, which off must equal the game-way replica and on must equal the once score.

**s2480 (IslaParadiso).** 66 lots with doors and 94 door rooms. The game walks 3 rooms twice, 1 room score differs,
and **0 lots change their picked front door**. The live method matched in 94/94 rooms both off (replica) and on
(hook). The hook answered 215 natural calls with 0 errors, and none of them was a double walk. Proof status: **bug
verified, hook verified in game, no wrong front door found in IslaParadiso**. The switch stays off; other worlds
(small starter homes with a mailbox) are where it could change a pick.

Sibling scan `tools/static/visit-on-pop.py` over all decompiled gameplay code and mods/: only this method has the
shape. semgrep's C# parser misses Lot.cs, hence the script.

## 5. Proof runs

- s2480: see §1, §2, §4. Verdict PASS, errors 0, snaps 0.
- s2481: stairreset, see §3. Verdict PASS, errors 0, snaps 0.
