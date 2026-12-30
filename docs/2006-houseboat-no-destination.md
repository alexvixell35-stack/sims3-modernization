# 2006. Stranded houseboat NPCs: every plan ends with no destination (`houseboatnodest`, logging only)

2026-12-12, fork branch `fix/houseboatnodest-1212` (was docs/846 there). Follows the unseen on-lot failure survey (docs/2005 §1 / §3 in the unseenlotobj PR, the Dregg rows).
Built from code, default off, **not yet run in game**. Managed only (ts3fixes); no native change, no hook of its own.

## 1. The case [measured: 60 soak runs, Isla Paradiso]

The two Dregg Sims (Cara, Edward) live on the *Atlantis* houseboat. About 330 of their plans in 60 runs end with
`FailedBecauseNoDestinationSpecified` (result 10) in 0-2 ms, whatever the goal: `EmptyTrash > TrashcanIndoorModernHouseboat`,
`GetMailEx > Mailbox`, `SocialInteractionA/B > Sim` (`FollowerMeetUpAtPoint` ends 16). The `routefail job:` lines say
`nodes 0 in 0 plans`: the native planner never ran a search, so the route had no destination left before it started.
At the same time `unstuck: npc Cara Dregg at 230.5,39.4,2059.5 (... last FailedBecauseNoDestinationSpecified): kept, it can
walk 3 m away`, i.e. a radial plan round the Sim's own spot succeeds, and `owidlehome: Cara Dregg, idle at home on Atlantis
room 3` repeats. Edward leaves on trips and comes back to the same spot (231.5,39.4,2061.5); Cara stays all run.
z = 2059 lies past the terrain: houseboat lots are hidden lots off the terrain (`GameObject.ValidRoamingPathPoint` lets
houseboat-lot points pass the terrain-extents test; `World.GetWorldToHouseboatDisplayPosition` maps them onto the boat on
the water) [verified, decompiled].

## 2. What the code says, and what is still open

[verified, decompiled SimRoutingComponent.PostPlanRouteCallback -> CheckAndUpdateForHouseboats] After every Sim or boat plan
EA compares `World.GetLotLocation` of the plan start and of the destination. Same lot: nothing more. Different lots and one
of them a houseboat lot: the plan is rewritten into an exit or entry (gangway when Docked, ladder, or boat), guarded by
`Houseboat.sHouseboatStackDepth` (skip past 10) and `Houseboat.RegisterHouseboatRoute`; EA raises and lowers the depth with no
`finally`, so a throw inside one rewrite would leave it raised for the rest of the session.

The cause is not in the logs. The candidates and the field of the dump that settles each:

| candidate | read in the dump |
|---|---|
| Sim off the boat's routable deck, or `LotCurrent` stale (the spot's lot is another lot or the world lot) | `lot current` vs `lot at the spot ... (STALE)`; `spot routable` |
| routing context wrong for the Sim (start point not routable for its own route) | `start ... NOT routable`; `routing owner OTHER` |
| houseboat lot not attached / not parented after load | `native houseboat lot NO`, `parented NO`, `native parent`, `its lot ... (NOT this lot)`, `houseboat NONE` |
| goal off the hidden lot (object at the display position, in an inventory or not in world) | goal line: `lot at the spot`, `NOT in world`, `parent`, `RoutingSlot_0 ... NOT routable`, distance |
| EA's houseboat rewrite stuck | `route depth` > 10 |

## 3. `houseboatnodest` (HouseboatNoDest.cs, HouseboatNoDestCore.cs; slots 119204-119211)

Logging only: moves nothing, plans nothing, changes no result. Called from `RouteFailLog.RflPlan` (after every plan the plan
hooks see); with the switch off a non-10 result costs one dictionary count test. A Sim whose plans from one spot (1 m flat,
0.5 m height) end with 10 three times in a row for two or more goals (route `DestObj`, else the interaction target, else the
goal's 1 m cell) gets three lines, then a 6 sim-hour cooldown; any other plan result or a move clears its count. Cap: 4
dumps a minute, 60 a session. Lines (prefix `houseboatnodest: <Sim> 0x<id> npc|household|selected, <interaction> > <goal type>, `):

1. plans in a row and goals, spot, level, room; `lot current` and `lot at the spot` (room, level; `STALE` when they differ);
   routing owner; the failed route: handle, plan start and whether it is routable for that route, the Sim's spot routable,
   goal point, its lot, room, level and routability, gangway state, water / as-boat options, objects ignored, dest obj, seen.
2. (when the current or the goal lot is a houseboat lot) `lot 0x.. <name> (houseboat): native houseboat lot, parented, native
   parent, spot display, route depth; houseboat <type> <id>, at, status, its lot, gangway, jig`.
3. (when there is a goal object) its position, in world, its `LotCurrent`, the lot / room / level at its point, routable,
   `RoutingSlot_0` and routable, parent, distance.

Counters: [119204] no-destination plans looked at, [119205] dumps, [119206] of them on a houseboat lot, [119207] lot at the spot not
`LotCurrent`, [119208] plan start not routable, [119209] goal not routable, [119210] dumps dropped by the cap, [119211] errors. Agent
names `houseboatnodest_*`. Offline self-check: `node tools/selftest/houseboatnodest/run.ts` (15 checks, 7 hand mutants;
local-only, csc).

Not a fix: once the dump names the cause, the fix follows the gangway rescue's model (docs/853 §3, default off, NPC only).
No walk teleport: the only allowed placement stays the approved unseen-NPC skip-walk.

## 4. Job

`hbnodest1212-ip`: the combo-1211k npc arm on Isla Paradiso (same switches, steps, native, inis) with the package built
`--on` the combo-npc list `+ kHouseboatNoDest` from this branch; agent package from this branch. Must: a `settings on` line
with `kHouseboatNoDest`; counter 119204 > 0 and 119205 > 0 (the Dreggs are stuck in every IP run of the last 60). Read the
`houseboatnodest:` lines for Cara / Edward Dregg against §2's table.

## 5. First run (hbnodest1212-ip, 2026-12-12 02:33-03:14, PASS) [measured: 1 load]

The Dregg case did not come back: there were no no-destination plans for the Dreggs, no `unstuck` line, and Cara left on a
VisitCommunityLot trip. In this load the household has three members (Charlie Dregg too), idle in rooms 0 and 5, not
room 3. So the stuck state depends on the save the earlier runs loaded [inferred]. 28 dumps for other Sims. Rubisel
Ichtaca's (Fantasea) shows the houseboat line reads correctly: native houseboat lot yes, parented yes, Docked, gangway and
jig present, route depth 0. Every dump showed the plan start as `Infinity`: a failed Plan leaves no plan start, so the
field now prints `unset` and is not counted in 9658 (fixed after the run). The next step is a run on the save the earlier
IP soaks used, where the Dreggs were stuck.

## 6. Soak runs with the switch on (combo-1211m, 2026-12-12) [measured: one load per arm]

In the combo-1211m soaks (`houseboatnodest` on in both arms, one load each): Isla Paradiso 420 / 462 no-destination plans
looked at, 21 / 35 dumps, 0 of them on a houseboat lot, 0 errors; Sunset Valley 588 / 609 plans, 49 / 50 dumps, 0 on a
houseboat, 0 errors. The Dregg state did not come back in these loads either, so the open question of §2 stays open.
Logging only: nothing in these runs depends on it.
