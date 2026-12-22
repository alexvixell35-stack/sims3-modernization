# 2801. Front desk menu: one resort data refresh per menu build (`resortmenurefresh`)

2026-12-22. Built from decompiled code, offline checks only, NOT RUN in game. Switch `resortmenurefresh`
(tuning `kResortMenuRefresh`), **default ON** (exact performance fix: same results as EA). Counters 30110-30112.

## Cause [verified, decompiled ResortFrontDesk / ResortManager]
- `ResortFrontDesk.AskToCheckIn.Definition.AddInteractions` (the clerk's menu) and
  `AskToCheckInOffLot.Definition.AddInteractionsHelper` (the desk's menu) start with `resortManager.RefreshResortData()`.
- Both have a "with" twin definition; `AskToCheckInDeskProxy` forwards the desk menu to the clerk's posture
  interactions; `ResortFrontDesk.GetProxyInteractions` (the desk's lot menu) runs the helper twice in a row.
- `ResortData.Refresh` computes `GetCurrentHalfStarRating`, `GetMaxOccupancy` (3 lot scans), `GetExpenses` (an
  IResortScoreObject lot scan with the upkeep and wage getters) and the price; only when one of them changed it also
  runs `GetCurrentOccupancy` and `UpdateAmentityObjectTotal` (every object on the lot).
- So one menu build or hover test on the desk or the clerk refreshes the same resort 2-6 times. Autonomy does not call
  `AddInteractions`: this is the click and hover path only (a click delay on big resorts, no steady cost).

## Fix
`ResortMenuRefresh.cs` swaps three methods:
- the two menu methods above as scope wrappers (a depth count around EA's body);
- `ResortManager.RefreshResortData`: inside that scope, a call for the manager refreshed last on the menu path in
  the same frame (`GameUtils.GetFrameNumber`), the same simulator tick (`Simulator.TicksElapsed`) and the same
  script task (`Simulator.CurrentTask`) returns without refreshing. Outside the scope (load, import, every other
  caller) it is EA's path. A refresh that throws records nothing.

### Why it is exact
- Same frame, tick and task means no yield between the two calls: the same uninterrupted script run.
- In that run only menu code ran between them (other definitions' `AddInteractions` and tests). Nothing there writes
  Refresh's inputs: `mCurrentRating`, the lot's towers, beds and score objects, their quality, shifts and moonlighting
  hours, `mPrice`, the maintenance crew, `Closed`.
- Refresh's own side effect, `UpdateAmentityObjectTotal`, writes only `mAmenityScoreData`, which Refresh does not read.
- Its getters are pure reads (no random draw). So EA's repeat recomputes the values the first call stored, its
  compare finds all equal and it changes nothing.
- One exception, kept on EA's path: a resort with no rooms and no expenses has a NaN price (0/0); NaN never compares
  equal, so EA's repeat always rewrites. The skip requires a non-NaN stored price.
- [inferred] A mod that builds two desk menus in one run and changes the resort in between would see the first
  menu's data on the second; EA's code has no such path.

Household rule: menu data only, nothing about any Sim changes; applies to all Sims.

## Siblings
No other `AddInteractions` in EA's gameplay code calls a refresh or update method (grep over every
`override void AddInteractions` body: only the two front desk sites).

## Counters and repro
- 30110 refreshes saved (on), 30111 would save (runtime switch off), 30112 errors.
- Repro `resortmenurefresh-force` (queue `tools/harness/queues/force-resortmenurefresh-1222.json`, save Baseline-IP-Spring):
  per arm the agent step `resortmenurefresh_force` calls EA's `GetProxyInteractions` 5 times for the selected Sim on a
  resort desk (EA's lazy ResortManager made if the lot has none yet) and checks every menu has the same entries.
  Off: `verdict: BROKEN` (would up). On: `verdict: FIXED` (saved up). Errors 0.

## Unbounded worlds
One remembered key (manager, frame, tick, task); nothing per world or per lot is stored.
