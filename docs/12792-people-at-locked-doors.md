# 12792. People at a locked door (2027-01-02)

Status: proven in game on 2 January 2027 (run multi-29f, Sunset Valley), off and on. Sources `mods/ts3fixes/src/PeopleDoors.cs` and `PeopleDoorsChecks.cs`, two lines in `RouteBackoff.cs`. No tuning changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `peopledoorlist` | on | 126160 searches of people that lose the list (off) / 126161 that keep it (on) / 126162 errors / 126163 failed walks that kept their doors / 126164 repeats of townspeople left without |

## What is wrong

A person whose way ends at a locked door should walk up to that door and react there. The game notes every door that refuses the Sim while it searches the way (`LockedDoorsDuringPlan`) and then picks the door from that list (`SimRoutingComponent.DoRouteFailureBehavior`): first one that leads into the room of the goal, else the nearest.

The fault is our own `asyncroute`, not the game's. The game empties the list just before the search. With `asyncroute` the search runs first, on the worker, and the game's callback comes after it and empties the filled list (docs/185, part 2). Then there is no door to choose and the Sim turns on the spot with a thought balloon.

`preplancb` repairs this for every search and is off. `preplancbgreet` is on, but only makes its early call where the game bans doors: a home the Sim is not greeted at, a closed venue, a lot with tombs. People at home, greeted guests and visitors of an open venue still lose the list.

## Evidence

- Code: nothing in this order asks for the kind of Sim. An animal lost its list the same way in run multi-29c (docs/12782).
- Old result (docs/185, part 6.5, 25 October 2026, Bridgeport): with `asyncroute` off a visitor walked to the locked home; with it on another one failed where he stood. With `preplancb` on, 93 lists were put back in about a minute. What the visitor then did was not recorded.
- The seven longest logs of 1 and 2 January hold 11 such failures of people of the played family, 10 of them on the worker, and 192 on the worker for their animals. The log lists mostly the played family, so how often it happens to townspeople is not known.
- One of them, phase-20270101-1028: Matty Crewe, a grown Sim of the family, wants to clean up a bowl; the search on the worker meets 2 locked doors and fails. Ten ticks later the next search, for another bowl, fails from the very same spot. That fits, but is no proof: the log prints neither the list nor whether the Sim was sent off after the first search.

So the lost list is certain from the code, its effect was seen for an animal and for one visitor. No log prints the list of a person.

## What changes

The list is emptied before the search on the worker (`PdlKeep`), and the doors the search put into it go back after the callback (`RestoreDoors`, counter 296). The callback still runs once, the options of the search stay as they were, no lock is passed. The cost is emptying and copying a short list, read from the code, not measured.

**Repeats.** The game has no limit of its own on walks to a shut door: an object that failed is only avoided for one game minute, then less and less for thirty. Our `autonomyfailcooldown` does not count a failure at a locked door, because doors open again. So that townspeople do not walk up to the same private door again and again, a Sim the player does not control goes there once per game hour. A second failed walk within that hour, for another interaction, stays as it is today: the Sim turns on the spot. Sims the player controls have no such limit.

The hour starts when the game has found the way to the door (a search that succeeds on the same route, for the same interaction, with `DoRouteFail` switched off by `DoRouteFailForDoor`), not when a search fails. Several callers, such as a visitor on the way to the mailbox, switch `DoRouteFail` off only after the search, so a failed search alone says nothing about a walk. Limits: if the worker turns down the search for the way to the door, the hour does not start and one more walk is possible. If a caller itself switches `DoRouteFail` off and searches again on the same route with success, the hour starts without a walk to a door; this is from reading the code and was not looked for in the callers.
Homes the Sim is not greeted at are not touched by this: `preplancbgreet` keeps the list there already, without a limit.

**Our own fixes that read the list** get the true doors instead of an empty list: `standwaitlocked` (ends a hopeless wait), the clipping engine (a locked door is not taken for a blocked lane), `residentspawnslot` and the log `routecauselog`. `reachcache` (off) only adds to the list and takes its own doors out again.

## Not covered

- Animals: `petdoorreact` (docs/12782).
- Searches after the first one (`Replan`, `PlanFromPoint`, `ReplanFromPoint`) on the worker. In the 40 newest logs 3 such searches failed at a locked door, all `ReplanFromPoint`. Covering them means changing `AsyncKindStart`, in which a saved Sim can be asleep.
- Somebody on a horse or in a car: there the animal or the vehicle has the way.

## Saved games

`PreCb` (two arguments) and `RestoreDoors` changed. Their released bodies are kept once each as `PreCb_v037` and `RestoreDoors_v037`. docs/12782 keeps the other `PreCb` (three arguments) under the same name; both can stand side by side.

## Test

`peopledoorlist-force`. A grown Sim of the family stands at the edge of the home lot. The only door of a room is locked for everybody, and the Sim is told to walk into the room. Off: no door in the list, the Sim does not go there, BROKEN. On: the locked door is in the list, the Sim ends within 3.5 m of it and did not get into the room, FIXED. The reaction itself is not read: the game plays it only on screen; the line prints whether the Sim was on screen and how long it was near the door. The worker may turn a search down; then the game searches itself and the list is as in the plain game. Both arms then ask again, up to four walks, and answer SETUP if it stays so. FIXED needs "kept by the fix True": the doors of this very walk were put back by this fix. One-way doors are not used, because changing the lock ends their direction. The limit for townspeople has no test in the game.

## Run of 2 January 2027, multi-29f

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `peopledoorlist` | No door is in the list, the Sim stays 22 m away | The locked door is in the list, the Sim walks to it, from 17 m to 1 m, and stays near it for about 5 minutes. It does not get in, as it should be |
