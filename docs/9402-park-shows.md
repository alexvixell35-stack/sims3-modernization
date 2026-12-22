# 9402. Free shows in the park (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ParkShow.cs`, checks in `ParkShowChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `parkshow` | on | 81060 / 81061 / 81062 | a magician, singer or performance artist who is in town gives his free show where he is |

81063-81079 are spare.

## parkshow

- Cause: the free show takes the way of a hired one: a service car from out of town, and after the drive the next step for every worker the service has sent to the lot; nobody sent this one, so there is no next step.
- When: On his day off a performer visits a park with at least five Sims and decides to give a show (EA's own numbers). He vanishes from the park, comes back by car, and stands there until his visit ends. The free shows never happen.
- Fix: a performer whom nobody sent, and who already stands on the community lot, goes straight to EA's own next step: he looks for a place and begins the show. The 9 sim-minutes before it, its length, the watchers and the way home are EA's, and it stays free. A hired performer still comes by car. A DJ in town starts only where there is a turntable, because EA's code for "no turntable" asks a service he is not in on his day off and would fail.

## Overlap

- `performernoshow` (#1154) is about the bill of a hired show that could not start; no method is swapped by both.
- `firecrew` (docs/9400) swaps `ServiceSituation.DoRouteToLot` too, for firefighters only; the hooks stack in either order.
- docs/data/mod-method-diff.csv: simler90's core mod does not replace these methods.

## Looked at and left alone

Read while closing the gaps of the services hunt, nothing to build:

- Grim Reaper as a visitor: wait, arrival (also with a fire and in the sea), hanging out, a second death while he hangs out, and leaving. A load or household switch in the middle was not traced. His unused tuning for the check time makes no visible difference.
- Hired bartender: arrival with and without a way to the door, shift and longer shift, extra bartenders, being fired, pay.
- Hired dancer: arrival, a missing stereo, being asked to stop, leaving. The endless wait for the stereo (leads-services, 9) is a known lead.
- Magician, performance artist and DJ: the loop of tricks and the end of the show. The singer's loop and the tricks themselves were not read.
- Visitors on their day off: arrival, rabbit hole, waiting for a show to end, leaving.
- Not read yet: the later steps of the social worker who takes children, pet adoption and put-up, travel in the middle of a visit for all of these, and build mode with an object placed on a worker.
- Adoption of a child: the parent who called dies before the visit. EA tells every open visit about a Sim who is gone, and this one ends.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
