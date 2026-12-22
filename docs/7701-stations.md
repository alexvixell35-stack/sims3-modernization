# 7701. Subway and hover train stations (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StationFixes.cs`, checks in `StationFixesChecks.cs`, the call in
`StationsHook` (RouteFixes.cs). A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes. All
code claims are [verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `subwaydestgone` | `kSubwayDestGone` | on | 66020 / 66021 / 66022 |
| `stationunsub` | `kStationUnsub` | on | 66023 / 66024 / 66025 |
| `subwaycarry` | `kSubwayCarry` | on | 66026 / 66027 / 66028 |
| `subwaywait` | `kSubwayWait` | on | 66029 / 66030 / 66031 |
| `stationcheckfast` | `kStationCheckFast` | on | 66032 / 66033 / 66034 |

66035-66059 are spare.

## Why townies never take the subway

EA's XML sets `kNPCSubwayUseChance` to 0 (the code default is 0.75). It is EA's tuning, not a bug, and is not changed here. Only household
Sims choose the subway on their own.

## subwaydestgone

At boarding, `SubwayPortalComponent.OnPortalStop` looks for the second station in the planned route. When that station has been sold while
the Sim walked to the first one, the lookup gives null and `TimeToDestination(null)` throws. The Sim is already hidden inside. EA handles a
station that goes during the ride (`HasBeenDestroyed`: the Sim comes out where he boarded, and plans again). Now the same happens here: the
lookup answers with the station the Sim is in. That play reaches this is [inferred]: the route may be planned again first.

Sibling: the hover train has the same lookup, but its `OnPortalStop` does not use it.

## stationunsub

`GetStartSlotsForApproachingSim` puts an "approach failed" handler on the Sim. `OnPortalStart` takes it off. When the approach fails, the
handler itself runs, and takes off the exit handler instead of itself. From then on it runs at the end of each later failed walk anywhere in
town, does a footprint query at the station, and can start a walk away from it. Now every handler of that station is taken off before EA's
code runs. The core build has the same fix for the subway (`o4-subway-approach-handler-unsubscribes-itself`); the two can both be on.

## subwaycarry

`CheckAndUpdateRouteForStations` gives up when the Sim has a car. `Sim.GetVehicle` refuses that car when a household Sim has something in
the hands, and hires a taxi. So a parent with a toddler takes a taxi next to a station, only because the family owns a car. Now such a car
does not end the check, and EA's own distance rule decides. Kept: the car of the running interaction, a reserved car, NPCs, and Sims with an
object in the hand (`carrydrive` lets them drive). The ride with a child in the arms is what EA does today for a family without a car.

simler90's core mod replaces the car lookup inside this check with its own. The hook is then never asked: EA's (his) behaviour stays.

## subwaywait

A trip with others waits inside the first station until every traveller has come or has left the list. A follower first finishes what he is
doing, so this can take hours. EA's groups on foot have a limit, `GoHereWithSituation.kMinutesToTimeout` (60), three times as long with a
mummy. After that time NPCs who are not there are taken off the list. Their own trip is not cancelled: they ride later, and one who comes
before the leader has arrived is in the group again. A household Sim is always waited for.

## stationcheckfast

After every successful plan of every Sim, in every world, EA's check looks up the Sim's car first: parking spaces, bike racks, broom stands,
inventory, career cars. The tests that end nearly every call come after it. Order now: NPC chance 0; an end on no lot, or both ends on one
lot; fewer than two stations; stations too far off (EA's own formula). Then EA's check.

The outcome is the same. Two notes: with a chance above 0 (a tuning mod) the lot tests come before EA's random draw; a career car that the
lookup would have built and left behind (docs/984) is not built.

## Not built

- Play for Tips, cancelled during the ride: the pose keeps the other station until the exit ends it, a moment later. No effect found.
- `TravelTo` item tests copy the station list per station: menu time only, a handful of stations.
- 15 minutes in the entrance line, no cancel during a portal ride, mugging: EA's design.

## Repros

`subwaydestgone-force`, `stationunsub-force`, `subwaywait-force`, `stationcheckfast-force` (steps `<switch>_force`, ops setup, trigger, read,
undo), queues `force-<switch>-1222`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. `subwaycarry` has no forced repro
(reason in fix-repro-check).

`stationcheckfast-force` got no reply in run r22-w4 (2026-12-22). The switch was off, and it cannot loop: one pass over the station list, no plan, no
wait. The step planned the walk in the agent's own task, and the test ts3native was too old for the package, so each plan slept up to 1000
frames (docs/2237). The step now plans in a task of its own and is polled (op `over`).
