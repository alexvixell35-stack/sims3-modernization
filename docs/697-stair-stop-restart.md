# 697: Stair stop-and-restart on the walk to the lane start (stairstop)

2026-12-05. Decompiled code + existing logs; built from code, **not yet run in game**. Switches `stairstop` (default off) and
`stairstophh` (default on, acts only with `stairstop`). Counters 7880-7894 (`kCounterSlots` 7900). Check: `StairStopCheck`.
Selftest: `tools/selftest/stairstop`. Sibling rule: `tools/static/stairstop-siblings.semgrep.yml`.

## 1. What the logged "climb included, result Continue" lines are

`stairtimelog` writes one `stairtime:` line per stair, spiral stair or ladder DoPortal. `climb included, result Continue`
means the stair animation never began and DoPortal handed the route back. In the decompiled code [verified]:

- `PortalAnimateThroughAction.DoPortal` walks the Sim to the lane start with `FollowRouteAction.PerformRoute`, after
  setting `SimSteeringAdaptor.DestinationObstructedEnabled = false` (EA: a Sim standing on the lane start must not stop
  this walk). `PerformRoute` answers `Continue` only for `KillType.Kill` / `KillNoStop`; DoPortal then skips
  `OnPortalStart`, and `PortalAction.PerformAction` frees the lane.
- The only callers of `Kill(Kill / KillNoStop)` are the route interrupt actions: `ObstacleEncounteredRouteInterruptAction`
  (inserted by `SimSteeringAdaptor.HandleEventEncounteredObstacles`, which returns early only once `AnimationStarted` is
  set, i.e. never during this walk), `ChangeDestinationRouteInterruptAction` (moving target), `ReplanRouteInterruptAction`
  (DoPortal's own `mbReplan` answer after `PortalAction.ForceReplan`), `DestinationObstructedRouteInterruptAction`
  (turned off here) and plain `RouteInterruptAction` callbacks (toddler fall, tomb traps).
- An interaction cancel, an autonomy re-pick and a mid-route push end the walk through the script adaptor with
  `KillType.Cancel` -> `Terminate`, so they never produce this line. The lane-busy wait (`WaitForLaneAndPlantToIt`) happens
  in `PortalAction.PerformAction` before DoPortal, so it does not produce it either.
- `ObstacleEncounteredRouteInterruptAction.OnEnqueue` sees the PortalAction before it and disallows the cycle-0 replan:
  the Sim stands a wait cycle, the portal action runs again, and if the Sim in the way is still there the new walk is
  killed again at once.

## 2. Classification of the existing logs

All `phase-*/ts3native-full.log` with stairtimelog lines (24 loads, 2026-11-25 to 2026-12-05, mostly stair_force crowd
trials with four household Sims on one flight, plus ordinary NPC traffic): **293** such lines. Heuristic per line (the
line itself names no cause; the new "stopped by" suffix below will): another Sim's stairtime line at the same portal
within a few lines, a repeat of the same Sim at the same spot, a retry, or none. Time lost = the killed walk plus the
retry's approach beyond a 1.4 m/s straight walk (a lower bound: wait cycles between retries are not timed).

| class | lines | time lost (lower bound) | cause per §1 |
|---|---|---|---|
| A: another Sim used the same portal at the same moment (crowd at the lane) | 200 | 645 s | obstacle wait, Sims at the lane start [inferred] |
| B: the same Sim killed again and again at the same spot, approach 0.03-0.2 s, no other user logged | 69 | 18 s (one series alone spanned 44 s of gohere time) | obstacle wait re-raised by a Sim that stays (§1 last point) [inferred] |
| D: no retry at that portal (route dropped or replanned elsewhere) | 19 | 25 s | obstacle wait or change destination [unknown] |
| C: single kill, retried once | 5 | 24 s | obstacle wait or change destination [unknown] |

By scope: household and selected 186, NPC 107. By kind: Stairs 204, Ladder 85, SpiralStairs 4. The forced s2329 load
(s2580 / s2581) had 20 such lines: 17 class A (41 s), 3 class D (4 s). None is a ForceReplan case (that path inserts
its own `ReplanRouteInterruptAction` and the stairkeep forcing did not change the count).

## 3. Existing fixes

- `simpass` / `simpasshh` (docs/686 §8.8) answer the same obstacle event near any portal, but keep EA's wait when a
  blocker stands within 0.6 m of the route's final end, and the household variant is a separate decision. With both off
  (all the runs above) every class A/B line happened.
- `sharelanes`, `lanewaitspot`, `standwaitfix`, `stairflow`, `angleentry`, `stairadj` / `stairobjpass` act on lane locks,
  wait spots, the stand-and-wait cycles, the stop/start animations and the approach plan; none prevents the kill itself.

## 4. Fix: stairstop / stairstophh

In `SpsSteerHook.ObstHook` (ShareLanes.cs), before petrelax and simpass: when the steering adaptor's route action is a
`PortalAnimateThroughAction` of straight stairs, spiral stairs or a ladder whose animation has not started, the obstacles
are only Sims (toddler or older, not the walker's own followers) and the walker or one of them is within
`kClipPortalNear` of a portal lane, the game's own `StartIgnoringObstacles(kSimPassMinutes)` timer is started. The game's
handler then skips those Sims and the walk goes on into the stair animation (clipping at stairs and ladders is allowed).
An object in the way, or a walk not yet near the lane, keeps EA's wait. Off = compare mode (would / exempt counted).

Seen, either way: in `PortalAdaptorHook.DoPortalHook`, a `Continue` at a watched portal is counted by the route action the
game put after the portal action, and the stairtime line gets `result Continue (stopped by obstacle wait (2 Sims,
0 objects; stairstop would pass (off)))`, `change destination`, `replan`, `interrupt <type>` or `no interrupt found`.

Counters: 7880 approach obstacle events, 7881 passed, 7882 would (off), 7883 exempt (household without stairstophh),
7884 kept: object, 7885 kept: not near, 7886 stair stops (Continue), 7887-7891 by obstacle wait / change destination /
replan / other / none, 7892 errors, 7893 household stops, 7894 stops after a pass (must stay 0 with the switch on).

Leads from the sibling rule (not changed here): `PortalRouteThroughAction` (doors, non-preferred lane) has the same shape;
simpass covers doors. Other animate-through portals (pool ladders, elevators, boats) are outside the stair scope.

## 5. Proof plan

Spool job (IslaParadiso, Collins lot, stair_force crowd trials updown / downdown / upup, arms off / on with `stairtimelog`):
off must show `stair stops ... by obstacle wait [1-9]` and `would pass (off) [1-9]`; on must show `passed [1-9]`, fewer
`result Continue (stopped by obstacle wait` lines and `stops after a pass 0`.
