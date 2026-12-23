# 12130. Sims on duty who never reach their workplace after our route cut (2026-12-23)

Status: built from code and soak logs, NOT RUN in game. Source `mods/ts3fixes/src/RoleCut.cs` (helpers), `RoleCutCore.cs` (pure rule,
self-check `tools/selftest/rolecut`), `RoleCutChecks.cs` (repro and soak reading), called from `UnseenFallback.cs`. No swap of its own. This
is a bug of ours, released in v0.3.6, not EA's.

| Switch | Default | Counters | What it does |
|---|---|---|---|
| `rolecutarrive` | on | 109600-109606 | after a cut plan, an unseen Sim on duty is placed at an arrival place of the workplace's lot, after the walk time |
| `rolecutagain` | on | 109607-109611 | when that was not possible, his next plan to the workplace gets the limit of an NPC the player sees, once per 6 sim-hours |

109612 counts the errors of both.

## Cause

- UnseenFallback (docs/202) cuts the route plan of a Sim the player cannot see after 150 ms. A bartender who stands upstairs in an apartment
  building needs longer for the way to a bar on another lot, so the plan is cut and Tend fails. [measured, soak logs]
- EA's `Bartending.Bartender.SimulateRole` pushes Tend again while he is on another lot (40-52 sim-minutes apart in the logs). That part
  works. The limiter and the native back-off forget the cut after 10 s, so each try starts again at 150 ms and is cut again.
- The recovery after a cut (`UfCutRecover`) needs a hand-off point: on the open ground 8-15 m before the goal on the straight line, or exactly
  the lot's entry point. Without one it returned without a counter or a line. [inferred: the only silent exit that fits the logs]
- A second silent exit: in the medium tier no ghost line can start for a Sim who stands indoors, and a good hand-off point was thrown away.
- Seen in five of the six soak runs read, 1-2 bartenders per run, cut 3 to 7 times each. One of them arrived after three cuts; the others
  stood upstairs until the log ended. The bar has nobody who mixes drinks in that time.

## rolecutarrive

Only for a Sim outside the household with an active role whose goal is on the lot of the role's object (bartender, bouncer, pianist,
merchants, tattoo artist, stylist and so on), when he is on another lot and neither he nor the goal is in view. Tried in this order:

1. The usual hand-off point, when only the ghost line to it was refused.
2. A free spot outdoors within 6 m of the front door.
3. A free spot outdoors within 15 m of the lot entry (mailbox, else the lot's position).
4. A free spot in the room of the workplace, when that room is not hidden and he can leave it on his own rights.

Then the code that was there already: he stands still for the walk time, everything is checked again (a Sim or spot that has come into view
stays as it is), he is placed, and a real plan covers the rest. The switch is read a second time after that wait: when
`rolecutarrive` was turned off meanwhile, he is not placed and the cut plan stands. When nothing is found, one line `rolecutarrive: ... no arrival place`
names the reason per place.

Not tried when no land path is proven, when the plan cannot run off the sim thread, or when the workplace's lot is in view. Those cases go
to `rolecutagain`.

## rolecutagain

A cut plan to the workplace that nothing recovered is remembered. The next plan to the same lot, at least 1.5 s later, runs with
`KdSeenNpcCeilMs` (2 s) instead of 150 ms, once per Sim in 6 sim-hours. It is never without a limit. The memory is cleared at a world load.

**Cost.** A plan that runs the full 2 s holds the route lock for that time, and other Sims' plans wait for it. At most once per Sim on duty
and 6 sim-hours.

**Not proven.** That such a plan succeeds within 2 s. Counters 109610 / 109611 tell.

## Our numbers

6 sim-hours, 1.5 s, 6 m, 15 m and 0.5 m (same level) are ours, not from EA's tuning. 2 s is the existing seen-NPC limit.

## Not this bug

Other bartenders stand at home for 100-150 sim-minutes with Tend running and then turn up at the bar. That is probably the travel hold.

## Repros and soak

`rolecutarrive-force` and `rolecutagain-force`, queue `force-rolecut-1222`, all through `Ts3Fixes.Fixes.RoleCutCheck`. An unseen Sim on duty is
put into an upstairs bedroom of another unseen building and EA's role interaction is started; the search runs and its result is replaced
by a cut. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. The repros do not show how often real plans are cut.

For a soak in the evening: `RoleCutCheck "bars"` once per sim-hour counts bars whose bartender is on duty and on another lot.
