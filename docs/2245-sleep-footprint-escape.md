# 2245: a Sim thrown out of a tent below ground: footprintescape steps out of a sleep's own bed or tent

2026-12-20. Static: decompiled game code and the footprintescape branch (docs/660 §7). Not run in game.

Marks: **[verified]** = read in code; **[inferred]** = our reading, not checked in game.

## 1. Case

A player's Sim, sleeping in a tent placed below ground, was thrown out of it (moved far off) after the sleep. Reading
[inferred]: when the Sim gets up he stands inside the tent's own footprint. EA's planner cannot start a route from a spot
inside a live object's footprint, and its start fallback (PlanPath 0x661b50, docs/11) scans the world grid at ground level,
so below ground it finds only surface points or none: every plan fails NoPath with the tent as blocker, and EA's route-fail
handling ends with the Sim reset somewhere else.

`Tent : BedMultiPart : Bed` [verified], and the sleep interactions (`BedSleep`, `Bed_BeReadToSleep`, ...) are EA's
`ISleeping` [verified]. footprintescape (docs/660 §7) is the fix for a Sim standing in a live object's footprint, but it
refused the running interaction's target, so a Sim whose sleep still runs (or who routes back to his tent to sleep) was
kept.

## 2. Change (inside footprintescape / footprintescapehh, default off)

- `FootprintEscapeCore.KeepTarget`: the target stays never ignored, except a `Bed` (tents included) that is the target of a
  running `ISleeping` interaction. Cribs, Sims, portals (but floor pieces) and objects out of the world stay kept as before.
- The step is unchanged: a short planned route (at most 1.5 m, 8 plans) with only that object ignored, walked by EA's
  DoRoute, then EA plans the route again with nothing ignored. A Sim lying in the bed is parented to it and is never a
  case (`sim.Parent != null`).
- Own level: every candidate spot already had to be within one step (0.25 m) of the Sim's floor height; now the step's
  planned end must be too, so a plan the planner ended on the surface above a basement is refused, not walked.
- Counters (kCounterSlots 12405): [12400] a sleep's own bed or tent let through to the step, [12401] step plans refused because
  their end left the Sim's level; 12402-12404 spare. The footprintescape line adds ", the bed of its sleep".
- Self-check: tools/selftest/footprintescape (50 checks, 5 new).

## 3. Not done / limits

- No game proof: there is no forced recipe yet for a Sim left standing in a tent's footprint below ground (docs/660 §7's
  counter-check was not runnable on the Deck either). The proof needs a natural case: counter 12400 with a step-out line,
  and no reset of that Sim.
- The original branch's other open point stays: the only proven-by-log trap so far is the 1210c Platform case.
