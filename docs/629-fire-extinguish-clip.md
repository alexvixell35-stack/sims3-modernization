# 629: A burning room nobody can put out (`fireclip` / `firecliphh`)

2026-12-06 (UTC). Static: EA code read in a local decompile (not committed), a player's log of the fire and run logs. Two
switches built, default off, **built from code, not yet run in game**. Follows docs/985 (fire, second pass, PR #937:
`fireputout`, `firebrave`, `firefalsefail`, `firegonetile`, `firewatchlist`) and docs/686 §12 (`reachuse`); none of that
is redone here.

Tags: **[verified]** = read in the decompiled code or a log file; **[inferred]** = reasoning, not yet confirmed.

## 1. The report and the logs

A player's screenshot: a house fire in two bedrooms at one end of a one-storey house; the firefighter stands by his truck
and never puts it out, the Sims stand on the lawn and the sidewalk. "It was just errors."

The player's own log of that fire [verified, counted]: 306 failed put-out plans (`Extinguish target Fire`) of 5 household
Sims, every one `Plan async FailedBecauseNoDestinationSpecified blocker None`, job line `nodes 0 in 0 plans`, the Sims
16-20 m from the goal; the goals differ per tile. `ReactToFire target FireSource` plans fail the same way (a few
`NoPathToDestination` with an object blocker). The log has no firefighter line. No script error with a fire frame is in
that log, in ~/dev/ts3-runs or in the test prefix's ScriptError files: the "errors" are these failures and the "can't
reach" notices, not exceptions.

`reachuse` was on in that game, `reachusehh` off; so every household plan stayed EA's.

## 2. Root cause

[verified, decompiled] `Fire.PlanRouteToExtinguish`: `PlanToPointRadialRange(tile, 0.5, 2.5 m, PreferNearest,
TowardsObject, lot, { the tile's room })` with `UseMostDirectPath` and `CheckForFootprintsNearGoals`; on failure once more
0-2.5 m with that one tile ignored. Planner status 6 (`NoDestinationSpecified`) is set before any search when no goal
survives the goal filters (docs/11 Q1). In a burning bedroom every goal 0.5-2.5 m from a tile, inside the room, lies on
another burning tile or under a bed or dresser [inferred: fire tiles hold footprints, `Fire.Destroy` marks the room for a
route update; the log's empty goal lists match]. So the plan has no goal, for every tile of the room.

[verified] `ExtinguishBase.RemoveFire` tries the target tile, then every tile of the lot by distance, each with that plan;
none succeeds, so it returns false with no walk. For the fire department (`FirefighterSituation.ExtinguishFire`) that is
a failure: `HangAroundThenExtinguish` walks 1-5 m near the tile (any room; from the street it often cannot either),
Embarrassed, the "can't reach" notice, `mFailedAttemptsToReachBurningObject++`; at 6 the lot is marked "unreachable fires
left", the firefighters leave and the lot's fires are removed. A household Sim's put-out just ends; autonomy pushes it
again (the 306 lines).

`reachuse` (NPCs) answers each failed plan with a normal plan to a place within 4 m, no wall between, from the Sim's own
lot only (docs/686 §12). In a fully burning room every such place is in the room, and a firefighter at his truck stands on
the street lot: reachuse keeps EA's answer.

## 3. Fix (`FireClip.cs`, `FireClipCore.cs`, counters 7960-7973)

One hook on `ExtinguishBase.RemoveFire` (EA's body runs first and unchanged). reachuse's plan hook on
`Fire.PlanRouteToExtinguish` (`RuFireHook`, always installed) counts each plan's answer for the running RemoveFire and
hands over the plan this fix chose, once. When EA's RemoveFire returned false and no plan to any tile succeeded (or one
did and the walk stopped farther than reach), with no exit reason on the Sim and no burning Sim waiting for help
(`FireClipCore.IsCase`; an exit reason only from the fire's own reaction push does not count, see below):

0. **The tile, from the door inward** (`FcpPickTile`). [verified] EA picks tiles by straight-line distance
   (`GlobalFunctions.GetClosestObject`, `GetDistanceToObject`) and tries each with its in-room plan, so the order is not
   what fails: the room filter is. With the room's entry on fire, the only places in reach of the door tile are on the
   doorway side, in the next room, and the filter drops them. Here tiles go by straight distance too (the Sim's level
   first), and the first one with a **normal** plan to a place in reach from any room wins: the tile at the door, sprayed
   from the doorway side through the door (clipping into the frame or the fire is fine; no wall between, `RuWall`). As
   that tile goes out its cells free up; EA's own plans then reach the next tiles from inside, or the next fallback picks
   the next door-side tile, so the room is cleared from the door inward, one tile at a time, each with EA's put-out and
   time. Windows: not touched; EA's `Windows.PlanRouteToExtinguish` already plans a cone on either side of the window.
1. a normal walk to the nearest place the game can route to, up to 10 m from that tile (onto the lot, to the room's door
   or outside wall);
2. the grace (`kClipGraceMinutes`, ~2.5 s), counted from the failed plan; the walk counts toward it;
3. a normal plan to a place in EA's reach (2.5 m) of the tile, the tile's room first, then any room: on the tile's level,
   not on a burning tile (a Sim on a spreading tile catches fire; only career firefighters in uniform are spared), no wall
   between;
4. the same in the tile's room with furniture and fire footprints ignored (`PassThroughObjects`, goal footprint check
   off): the Sim walks through objects to its spot. No `PassThroughWalls`: walls and doors stay as the planner has them,
   a door the player locked stays locked [inferred: the planner's portal lock test is not tied to these options];
5. the same in any room;
6. last resort, only when no walk worked (the tile walled in): a snap of at most 1.5 m toward the tile onto a place in
   reach, never through a wall, never into a room the player locked, faded when it can be seen; a household Sim only when
   it is unseen at both points (as `seatsnaphh`);
7. else EA's failure, and that Sim leaves that tile to the game for 10 sim-minutes.

Player locks: when the player locked the tile's room against the Sim (`HhDoorLockedAgainst`), only places inside the room
count, so nobody sprays through that door.

Steps 1-6 sit behind one function, `FireReachResolve` with a `FireReachPolicy` (`FireReach.cs`): a **thin adapter**. The
shared mechanism for "a Sim cannot reach its spot" is ReachAssist (reachuse2's branch: goal repair with footprints
ignored, clip walk, near spot, short faded snap, clean give-up; one grace, shared counters, player-order and lock rules).
Its API was not published when this was built; once it lands, `FireReachResolve` calls it with the fire policy (reach =
EA's `kMaxExtinguishDistance`, clipping into fire and furniture allowed, never onto a burning tile, no wall between, snap
<= 1.5 m, household snap only unseen, the locked-room rule) and the local steps go.

Then EA's own RemoveFire runs once more with that tile and plan: EA walks it and plays its put-out (Enter, `Low` /
`Extinguish`, the timed loop of `Fire.TimeToExtinguish`, `ExtinguishFire`, the put-out event); every next tile of the
run goes through EA's planning again (from inside the room most of them now route). Nothing is tuned. At most 20
fallbacks per put-out interaction.

**The fire's reaction push is not an exit reason** (2026-12-10, built from code, not yet run in game). s2805: Ben's
ordered put-out failed every plan but the case test refused it, because `FireSource.FireReaction` queues a hidden
`ReactToFire` (InteractionPriorityLevel.Fire) on every Sim in range and that left `HigherPriorityNext` on his put-out.
[verified, decompiled] `ShouldReactToFire` skips a Sim only when a ReactToFire (or a window put-out) is already queued,
not when it is putting the fire out; `FireExit` removes the queued ReactToFire with `CancelInteractionByType`. EA's intent
for a Sim ordered (or pushed by ReactToFire) to put the fire out is the put-out; the reaction exists to start one.
`FireClipCore.FireReactOnly`: the only exit reason is `HigherPriorityNext`, the put-out was cancelled for nothing else,
and every queued interaction that outranks it is a ReactToFire for a fire on the put-out's lot. Then the case goes on;
on (the Sim's switch), those ReactToFire entries leave the queue as `FireExit` removes them, the put-out's cancel mark
and `HigherPriorityNext` are cleared, and the reach steps run (their stop test, `FcpMustStop`, does the same when a new
push lands during the walk or the grace). A player's cancel (`UserCanceled`), a script cancel, a burning Sim, or any
other outranking interaction keeps the game's end. Off: only counted. Counters [8980] react-only exits seen at a case
test, [8981] released (on).

Scope: `fireclip` = Sims the player does not control (the fire department, NPC helpers), `firecliphh` = household and
selected Sims; each stands alone. Off: counted as "would" (the hook is in only when one of the two is True in the package).
Counters: [7960] cases, [7961] would, [7962] exempt (other scope, cap, cooling, no tile), [7963] near walks,
[7964] normal place, [7965] clip walks in the room, [7966] clip walks any room, [7967] clip walks seen on screen,
[7968] snaps, [7969] snaps faded, [7970] gave up, [7971] put out after the fallback, [7972] errors, [7973] walks stopped
short, [7974] put out from the doorway side, [7975] advances into the room (EA's own plan worked in the same put-out after a fallback), [7976] rooms cleared (with the tiles per room in the check line), [7977-7979] ReactToFire plans repaired / would / kept. Check: `FireClipCheck run` (rules, handles, live swap), `FireClipCheck result`; agent read-back `fireclip_*`.

### 3a. ReactToFire

[verified, decompiled] `FireSource.ReactToFire.PlanToNearestFire` plans 1.5-3 m from the nearest tile in that tile's room,
then 0-3 m with that tile ignored, same room (also on every room change, `RoomReplan`). With the room's entry on fire it gets
no goal; `DoHumanReactions` then neither pushes the put-out (`TryToExtinguishFire`) nor plays the panic: the Sim stands and
the fire pushes ReactToFire again (the player's `ReactToFire ... NoDestinationSpecified` lines). So a Brave or household Sim
never even starts a put-out. Fix (`FcrPlanHook`, same switches): after EA's plans fail, the same ring in any room (the
doorway side), else the nearest place within 6 m; a normal plan, no clipping (a panicking Sim never walks through a burning
room); a room locked by the player keeps EA's answer for a Sim inside another room.

Works with: `reachuse` (its plan hook is the hand-over point; its 4 m place stays first for NPCs), `firefalsefail`
(docs/985; a tile gone during the walk is not "can't reach"), `firegonetile` (no spraying of a tile gone during the walk),
`blockeduse` (its DoRoute hook sees these plans as succeeded and leaves them).

## 4. Siblings

Rule `tools/static/sib-fireclip/room-goal-no-fallback.yml` (ast-grep: a radial-range plan whose goals are limited to one
room): 116 EA sites, 8 in our mods. Read: the fire ones.

| Site | Verdict |
|---|---|
| `Fire.PlanRouteToExtinguish` (Fire.cs) | fixed here |
| `FireSource.ReactToFire.PlanToNearestFire` | same shape, seen in the player's log: fixed here (§3a), without clipping |
| `Windows.PlanRouteToExtinguish` | not the shape: a cone on either side of the window, any room |
| `Sim.ExtinguishSim` | not the shape: `RouteToDynamicObjectRadius`, no room limit |
| `Terrain` mopping (`MopPuddle`, 29 `NoDestinationSpecified` in the 12-06 morning logs), `MopBurnt` | same shape; `reachuse` / `mopunreachable` (NPCs) and docs/277 cover them; household Sims keep EA's (leads) |
| `UseToilet` `NoDestinationSpecified` (stairadj, 12-06) | not the shape: a routing-slot plan (all slots covered); `blockeduse`'s case (household: `blockedusehh`) |

The other 100+ sites (posture, social, object components) are leads, not read one by one.

Script-error leads in this path, not built: `ExtinguishBase.RemoveFire` calls `closestObject.CanExtinguish()` on the
answer of `GlobalFunctions.GetClosestObject`, which is null when no distance is below `float.MaxValue` [inferred: needs a
NaN distance; never seen]; `HangAroundThenExtinguish.Init` reads the `as RouteCloseToFire` result with no null test
(docs/985 lead 5: `ForceSituationSpecificInteraction` never returns null [verified]).

## 5. Proof status and repro

docs/642 (#1003) routed FireReach through ReachAssist (policy kTaskFire, doorway openings, no any-room clip). Those
FireReach.cs / FireClip.cs hunks were cut at the v0.3.5 release merge (2026-12-12: changed shipped v0.3.4 behaviour without
its own proof; s2426 partial): fireclip runs exactly the v0.3.4 path below. The kTaskFire code in ReachAssist / ReachDoor stays, unused.

Built from code, not yet run in game. Offline: `node tools/selftest/fireclip/run.ts` (30 rule checks). Agent step
`start_room_fire {max, radius, call, force, doors, outside, clear, status}` (StoryHandlers.cs), built after the player's
case (a detonation on an upstairs double bed set two rooms on fire; five household Sims stood outside 16-20 m off and every
Extinguish plan failed with NoDestinationSpecified): the next bedroom (round robin over rooms with a bed) set on fire tile
by tile (`Fire.CreateFire`), doorway tiles first, the fire department called as a smoke detector calls it. `force`: tiles
EA's spread test refuses (burned before, a non-burning object) burn too (`FireManager.CreateFire` + `BurstIntoFlame`).
`doors`: the tile beyond each of the room's doors burns too. `outside`: the household's Sims stand by the mailbox first.
The reply checks itself (room tiles burning of room tiles, doorway tiles burning, why tiles stayed unlit); `status` gives
fires burning, put out by Sims (`kFirefighterPutOutFire`), burned out. s2700/s2701 lit only 9-10 of 26 tiles of one room
and Sims reached the fires normally. s2702 showed why: the game allows 10 fires on a lot at once (`force` got null from
FireManager.CreateFire past 10; the player's log also shows exactly 10 fire tiles), so a large room never fills. `pick:
"smallest"` takes the bed room with the fewest tiles and lights doorway tiles, then a cluster round the bed. s2702 also
showed a firefighter giving up with no clip walk: the game's radial plan picks one goal nearest the tile, and with the
tiles round it burning that goal is on fire, which the fire policy refuses. FrPlan now tries places round the tile one by
one (in reach, on its level, not burning, no wall to it; nearest the Sim first, at most 8 plans) when the game's pick is
refused, for the normal and the clip steps. `clear` puts the lot's fires out between firings. EA RC job bp-onsw-fire-clip-earc1211r1 (2026-12-11) was hollow the same way: `pick: "smallest"` still took a 48-tile upstairs bedroom, 10 tiles burned, 0 doorway tiles found, fireclip cases/would/near walks 0 in both arms. `pick: "fits"` (since then the repro's pick) takes the largest indoor room of 2..`fit` (10) tiles so the cap burns all of it; `status` reports `room_full`, and the repro's until-steps fail fast (room not full or no case in 240 s = hollow). Repro `fire-clip` (repros.json) and
spool jobs s2700 to s2703-fireclip-force (ABBA off/on/on/off, ~13 min,
package built `--on kFireClip,kFireClipHh`). To read: off `cases` > 0 with `would` = cases; on `clip walks` or `normal
place` > 0, `put out after` > 0, errors 0, snaps rare and counted. `fireclip-extinguish` household arms (fireclip on,
firecliphh off then on, Ben ordered, no fire department): off `react-only exit` > 0 with exempt rising; on `released` > 0
and `put out after` rising.
